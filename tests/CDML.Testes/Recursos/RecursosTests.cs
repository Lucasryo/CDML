using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recursos;

/// <summary>Feature flags (Configuração › Recursos): a decisão usuário > perfil > ambiente > padrão, sem banco.</summary>
public class DecisaoDoRecursoTests
{
    private static readonly Autor Master = new(Guid.NewGuid(), "Dona Exemplo");
    private static readonly DateTimeOffset Agora = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-3));
    private const string Chave = CatalogoDeRecursos.LeituraDoBoleto;

    [Fact]
    public void Usuario_vence_perfil_que_vence_ambiente_que_vence_o_padrao()
    {
        var perfil = Guid.NewGuid();
        var usuario = Guid.NewGuid();
        var outro = Guid.NewGuid();
        var regras = new List<RegraDeRecurso>();
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Production", perfil, usuario).Should().BeTrue("sem regra, o padrão do catálogo (ligado)");

        regras.Add(RegraDeRecurso.Criar(Chave, EscopoDoRecurso.Ambiente, "Production", false, Master, Agora));
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Production", perfil, usuario).Should().BeFalse("o ambiente desliga");
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Staging", perfil, usuario).Should().BeTrue("a regra é só de Produção");

        regras.Add(RegraDeRecurso.Criar(Chave, EscopoDoRecurso.Perfil, perfil.ToString(), true, Master, Agora));
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Production", perfil, usuario).Should().BeTrue("o perfil vence o ambiente");
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Production", Guid.NewGuid(), outro).Should().BeFalse("outro perfil herda do ambiente");

        regras.Add(RegraDeRecurso.Criar(Chave, EscopoDoRecurso.Usuario, usuario.ToString(), false, Master, Agora));
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Production", perfil, usuario).Should().BeFalse("o usuário vence o perfil");
        DecisaoDoRecurso.EstaLigado(Chave, regras, "Production", perfil, outro).Should().BeTrue("o colega do mesmo perfil continua ligado");
    }

    [Fact]
    public void Recurso_desconhecido_vale_ligado_e_nao_aceita_regra()
    {
        var regras = new List<RegraDeRecurso> { RegraDeRecurso.Criar(Chave, EscopoDoRecurso.Ambiente, "Production", false, Master, Agora) };
        DecisaoDoRecurso.EstaLigado("recurso-que-nao-existe", regras, "Production", null, null).Should().BeTrue("nada some sem querer");
        var criar = () => RegraDeRecurso.Criar("recurso-que-nao-existe", EscopoDoRecurso.Ambiente, "Production", false, Master, Agora);
        criar.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void A_permissao_de_configurar_recursos_e_so_do_Master()
    {
        CDML.Aplicacao.Acesso.ClassificacaoDasPermissoes.SoDoMaster(PermissoesDoAcesso.ConfigurarRecursos).Should().BeTrue("nem perfil nem pessoa recebem");
    }
}

/// <summary>O serviço dos recursos num PostgreSQL de verdade (dados fictícios): vale na hora, trilha, herdar e só o Master.</summary>
public class RecursosNoBancoTests
{
    [FatoComBanco]
    public async Task Mudar_vale_na_hora_entra_na_trilha_e_so_o_Master_muda()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 20));
        var banco = a.Banco();
        var recepcao = new Perfil("Recepção", false, PerfilDePartida.Recepcao, []);
        banco.Add(recepcao);
        var joana = new Usuario("Joana Exemplo", "joana@clinica.exemplo", recepcao.Id, "hash", a.Relogio.Agora, a.Relogio.Agora);
        var bia = new Usuario("Bia Exemplo", "bia@clinica.exemplo", recepcao.Id, "hash", a.Relogio.Agora, a.Relogio.Agora);
        banco.AddRange(joana, bia);
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.ConfigurarRecursos]);
        const string chave = CatalogoDeRecursos.BuscaDePacientesNoComando;
        var recursos = a.Servico<IServicoDeRecursos>();
        var admin = a.Servico<IAdministracaoDeRecursos>();

        (await recursos.EstaLigadoParaAsync(chave, joana.Id)).Should().BeTrue("padrão: ligado");
        (await recursos.EstaLigadoParaAsync("recurso-que-nao-existe", joana.Id)).Should().BeTrue();

        // O perfil Recepção desligado vale na hora (o retrato em memória é descartado na mudança).
        (await admin.MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Perfil, recepcao.Id.ToString(), false, "Teste com a recepção"))).Sucesso.Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(chave, joana.Id)).Should().BeFalse();
        (await recursos.EstaLigadoParaAsync(chave, bia.Id)).Should().BeFalse();

        // A Joana ligada vence o perfil; voltar a herdar tira a regra dela.
        (await admin.MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Usuario, joana.Id.ToString(), true, null))).Sucesso.Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(chave, joana.Id)).Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(chave, bia.Id)).Should().BeFalse();
        (await admin.MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Usuario, joana.Id.ToString(), null, "Fim do teste"))).Sucesso.Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(chave, joana.Id)).Should().BeFalse("voltou a herdar do perfil");

        // Repetir o mesmo estado não grava nada.
        (await admin.MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Perfil, recepcao.Id.ToString(), false, null))).Sucesso.Should().BeFalse();

        var detalhe = (await admin.DetalheAsync(chave))!;
        detalhe.Trilha.Select(t => (t.AlvoNome, t.De, t.Para, t.Motivo)).Should().Equal(
            ("Joana Exemplo", true, null, "Fim do teste"),
            ("Joana Exemplo", null, true, null),
            ("Perfil Recepção", null, false, "Teste com a recepção"));
        detalhe.Trilha.Should().OnlyContain(t => t.Por == "Renata Gestora");
        detalhe.Perfis.Single(p => p.Nome == "Recepção").Ligado.Should().BeFalse();
        detalhe.Ambientes.Single(e => e.Atual).Nome.Should().Be("Produção");
        (await admin.ListarAsync()).Single(r => r.Chave == chave).Excecoes.Should().Be(1, "o perfil Recepção difere do ambiente");
        // Dono (21/11): tudo nasce ligado. O WhatsApp do CRM também; sem a chave da API no servidor, os envios ficam simulados.
        // v89: a exceção é Orçamentos, que saiu do menu e nasce desligado.
        CatalogoDeRecursos.Todos.Where(r => r.Chave != CatalogoDeRecursos.Orcamentos && r.NovoDesde is null).Should().OnlyContain(r => r.LigadoPorPadrao);
        CatalogoDeRecursos.Achar(CatalogoDeRecursos.Orcamentos)!.LigadoPorPadrao.Should().BeFalse();

        // Auditoria no mesmo salvamento de cada mudança (quem, de/para): três mudanças gravadas, três registros.
        var auditoria = a.Banco().Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().Where(r => r.Acao == "recurso.mudou").ToList();
        auditoria.Should().HaveCount(3);
        auditoria.Should().Contain(r => r.Resumo.Contains("Perfil Recepção: herda → desligado", StringComparison.Ordinal) && r.Motivo == "Teste com a recepção");

        // O cache: lido agora, guarda; a mudança o descarta (o próximo pedido relê o banco).
        var cache = a.Servico<CacheDosRecursos>();
        (await recursos.DesligadosAsync()).Should().BeEquivalentTo([CatalogoDeRecursos.Orcamentos, RecursosDoDesign.EscolherPorOndeVai, RecursosDaTeleconsulta.Teleconsulta, RecursosDoAssistente.AssistenteDaConsulta],
            "a Renata não é do perfil Recepção e tudo nasce ligado (dono, 21/11), menos Orçamentos (v89), o piloto \"Escolher por onde vai\" (v114), a Teleconsulta e o assistente da consulta (v115: só com a decisão da direção)");
        (await admin.MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Ambiente, "Production", false, null))).Sucesso.Should().BeTrue();
        (await recursos.DesligadosAsync()).Should().Contain(chave, "a mudança vale na hora, sem esperar os 30 s do cache");

        // Quem não é Master não muda nem lê.
        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDoFinanceiro.Ver]);
        var recusa = await admin.MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Ambiente, "Production", false, null));
        recusa.Sucesso.Should().BeFalse();
        recusa.Mensagem.Should().Be(ServicoDeRecursos.FraseSoDoMaster);
        var ler = () => admin.ListarAsync();
        await ler.Should().ThrowAsync<Exception>();
    }
}
