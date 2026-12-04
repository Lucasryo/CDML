using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111 (dono, 04/12/2026): o fim do profissional duplicado, no banco de verdade. O caso que pediu: o cadastro novo, criado junto
/// com o login, ficou ao lado do antigo, e o médico entrou sem os pacientes dele. Hoje é quinta, 12/11/2026. Dados fictícios.
/// </summary>
public class JuntarProfissionaisNoBancoTests
{
    private static readonly DateOnly Quinta = new(2026, 11, 12);

    private static readonly string[] DoMaster =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.Gerenciar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Agendar,
        PermissoesDaRecepcao.CadastrarPaciente, PermissoesDoParticular.ConfigurarTabelaDoParticular,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Antigo, Guid Novo, Guid UsuarioDoNovo, Guid Paciente);

    /// <summary>O antigo (com a grade, dois horários marcados, preço e repasse dele) e o novo, parecido, criado com o login.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Quinta);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        a.Usuario.Entrar("Master Exemplo", DoMaster, Guid.NewGuid());
        var perfil = new Perfil("Consultório", false, PerfilDePartida.Profissional, []);
        var banco = a.Banco();
        banco.Add(perfil);
        await banco.SaveChangesAsync();

        var antigo = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Heitor Lima Exemplo", "CRM", "52 900301", "RJ", "225125", null))).Valor;
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(antigo, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, antigo, "Consulta do Dr. Heitor", 300m, new DateOnly(2026, 1, 1))))
            .Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(antigo, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1),
            OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Juntar", null, new DateOnly(1981, 4, 2),
            RecepcaoNoBancoTests.Cpf("518237461"), SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        foreach (var hora in new[] { 9, 10 })
        {
            var m = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, antigo, Quinta.AddDays(1), new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
            m.Sucesso.Should().BeTrue(m.Mensagem);
        }

        // O engano de verdade: a Master cria "Heitor Exemplo" de novo, com o login, e diz que é outra pessoa.
        var r = await a.Servico<IServicoDoProfissionalCompleto>().SalvarAsync(new DadosDoProfissionalCompleto(null,
            new DadosDoProfissional("Heitor Exemplo", "CRM", "900399", "RJ", "225125", null), null,
            new AcessoInformado(ComoDarAcesso.CriarAgora, "heitor@exemplo.com.br", perfil.Id), NaoEOMesmoQue: [antigo]));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var usuario = await a.Banco().Set<Usuario>().AsNoTracking().SingleAsync(u => u.Email == "heitor@exemplo.com.br");
        return new Cenario(a, antigo, r.Valor!.ProfissionalId, usuario.Id, paciente);
    }

    [FatoComBanco]
    public async Task O_guia_acha_o_parecido_recusa_o_mesmo_registro_e_so_segue_com_e_outra_pessoa_na_trilha()
    {
        var a = await AmbienteComBanco.CriarAsync(Quinta);
        await using var _a = a;
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        a.Usuario.Entrar("Master Exemplo", DoMaster, Guid.NewGuid());
        var antigo = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Lia Maria Prado Exemplo", "CRM", "52 900401", "RJ", "225125", null))).Valor;
        var duplicados = a.Servico<IProfissionaisDuplicados>();

        // Pelo nome, sem os nomes do meio e sem acento; pelo número, sem o prefixo da UF.
        var peloNome = await duplicados.ParecidosAsync("lia prado exemplo", null, null, null);
        peloNome.Should().ContainSingle().Which.Should().Match<ProfissionalParecido>(p => p.ProfissionalId == antigo && !p.MesmoRegistro && p.Registro == "CRM 52 900401/RJ" && p.Agendamentos == 0);
        (await duplicados.ParecidosAsync("Outro Nome Qualquer", "CRM", "900401", "RJ")).Should().ContainSingle().Which.MesmoRegistro.Should().BeTrue();
        (await duplicados.ParecidosAsync("Outro Nome Qualquer", "CRM", "900402", "RJ")).Should().BeEmpty();
        (await duplicados.ParecidosAsync("Lia", null, null, null)).Should().BeEmpty("um nome só não basta para procurar");

        // O mesmo conselho, número e UF (só os números, sem o prefixo): o motor recusa, por qualquer caminho.
        var mesmo = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Outro Nome Qualquer", "CRM", "900401", "RJ", "225125", null));
        mesmo.Sucesso.Should().BeFalse();
        mesmo.Mensagem.Should().Contain("Já existe profissional com CRM 52 900401/RJ").And.Contain("Dra. Lia Maria Prado Exemplo");
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Outro Nome Qualquer", "CRM", "900401", "SP", "225125", null)))
            .Sucesso.Should().BeTrue("em outra UF é outro registro");

        // O parecido pelo nome: o guia recusa até a pessoa dizer que é outra; aí grava, marca os dois e deixa na trilha.
        var completo = a.Servico<IServicoDoProfissionalCompleto>();
        var novo = new DadosDoProfissional("Lia Prado Exemplo", "CRM", "900477", "RJ", "225125", null);
        var recusado = await completo.SalvarAsync(new DadosDoProfissionalCompleto(null, novo));
        recusado.Sucesso.Should().BeFalse();
        recusado.Campo.Should().Be("quem/nome");
        recusado.Mensagem.Should().Contain("Já existe um cadastro parecido: Dra. Lia Maria Prado Exemplo");
        (await a.Banco().Set<ProfissionalDaClinica>().CountAsync(p => p.NumeroNoConselho == "900477")).Should().Be(0, "nada pela metade");

        var gravado = await completo.SalvarAsync(new DadosDoProfissionalCompleto(null, novo, NaoEOMesmoQue: [antigo]));
        gravado.Sucesso.Should().BeTrue(gravado.Mensagem);
        var id = gravado.Valor!.ProfissionalId;
        (await a.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == id)).EDiferenteDe(antigo).Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "profissional.outra-pessoa")).Resumo.Should().Contain("é outra pessoa");
        (await duplicados.PossiveisDuplicadosAsync()).Should().NotContain(x => x.ProfissionalId == id || x.ParecidoComId == id, "quem disse que é outra pessoa não é avisado de novo");

        // Editar o nome de um cadastro antigo não trava por causa do registro que ele já tinha.
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().AlterarProfissionalAsync(antigo, new DadosDoProfissional("Dra. Lia Prado Exemplo", "CRM", "52 900401", "RJ", "225125", null)))
            .Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Juntar_passa_agenda_preco_repasse_e_login_para_o_que_fica_e_o_outro_fica_desativado_com_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var duplicados = a.Servico<IProfissionaisDuplicados>();

        // "É outra pessoa" foi dito no cadastro: sem aviso. A Master se arrepende? Não há como: então o teste limpa a marca pela regra
        // (o par deixa de ser diferente só juntando). Aqui o aviso é conferido num par novo, sem a marca.
        (await duplicados.PossiveisDuplicadosAsync()).Should().BeEmpty();

        // Fica o NOVO (o que tem o login); sai o antigo, com o histórico: tudo passa para o novo.
        var previsao = await duplicados.PreverAsync(c.Novo, c.Antigo);
        previsao.Sucesso.Should().BeTrue(previsao.Mensagem);
        var p = previsao.Valor!;
        p.Impedimento.Should().BeNull();
        p.Passam.Should().Contain(("agendamentos", 2)).And.Contain(("preços do particular", 1)).And.Contain(("regras de repasse", 1));
        p.FicaRegistro.Should().Be("CRM 900399/RJ");
        p.Avisos.Should().ContainSingle(x => x.Contains("Os registros são diferentes"));

        (await duplicados.JuntarAsync(c.Novo, c.Antigo, " ")).Campo.Should().Be("motivo");
        (await a.Banco().Set<Agendamento>().CountAsync(x => x.ProfissionalId == c.Antigo)).Should().Be(2, "sem o motivo, nada muda");

        var r = await duplicados.JuntarAsync(c.Novo, c.Antigo, "Cadastrado de novo junto com o login");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var banco = a.Banco();
        (await banco.Set<Agendamento>().CountAsync(x => x.ProfissionalId == c.Novo)).Should().Be(2);
        (await banco.Set<Agendamento>().CountAsync(x => x.ProfissionalId == c.Antigo)).Should().Be(0);
        (await banco.Set<PrecoDoParticular>().CountAsync(x => x.ProfissionalId == c.Novo)).Should().Be(1);
        (await banco.Set<RegraDeRepasse>().CountAsync(x => x.ProfissionalId == c.Novo)).Should().Be(1);
        var agendaDoNovo = await banco.Set<AgendaDoProfissional>().AsNoTracking().SingleAsync(x => x.Id == c.Novo);
        agendaDoNovo.UsuarioId.Should().Be(c.UsuarioDoNovo, "o login do que fica continua dele");
        agendaDoNovo.Turnos.Should().HaveCount(5, "a grade do que sai passa para o que fica, que não tinha");
        var antigo = await banco.Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(x => x.Id == c.Antigo);
        antigo.Ativo.Should().BeFalse();
        antigo.JuntadoEmId.Should().Be(c.Novo);
        var trilha = await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(x => x.Acao.StartsWith("profissional.juntado")).ToListAsync();
        trilha.Should().HaveCount(2);
        trilha.Single(x => x.Acao == "profissional.juntado").Should().Match<RegistroDeAuditoria>(x => x.EntidadeId == c.Novo && x.Motivo == "Cadastrado de novo junto com o login"
            && x.Resumo.Contains("2 agendamentos") && x.Resumo.Contains("a grade da agenda"));

        // A Minha agenda do médico agora traz os pacientes: os horários são do cadastro ligado ao login dele.
        (await banco.Set<Agendamento>().CountAsync(x => x.ProfissionalId == agendaDoNovo.Id && x.PacienteId == c.Paciente)).Should().Be(2);

        // Duas vezes não: o que saiu já foi juntado; e ele não volta a aparecer como parecido nem trava o registro.
        (await duplicados.JuntarAsync(c.Novo, c.Antigo, "De novo")).Mensagem.Should().Contain("já foi juntado");
        var reativar = await a.Servico<IServicoDeCadastrosDoFaturamento>().DefinirProfissionalAtivoAsync(c.Antigo, true);
        (reativar.Sucesso, reativar.Mensagem).Should().Be((false, "Este cadastro foi juntado em outro e não volta a ficar ativo: use o cadastro que ficou."), "reativar o juntado recriaria o duplicado");
        (await duplicados.ParecidosAsync("Heitor Lima Exemplo", null, null, null)).Select(x => x.ProfissionalId).Should().Equal(c.Novo);
    }

    /// <summary>
    /// Integração da v111: a avaliação da consulta (portal) e os atalhos de texto (escrita) também passam. O atalho que o cadastro
    /// que fica já tem vence: o repetido do que sai fica com ele, e a chave única (profissional + atalho) não quebra.
    /// </summary>
    [FatoComBanco]
    public async Task Juntar_passa_as_avaliacoes_e_os_atalhos_e_o_atalho_repetido_do_que_fica_vence()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agora = new DateTimeOffset(2026, 11, 13, 15, 0, 0, TimeSpan.FromHours(-3));
        var banco = a.Banco();
        var consulta = await banco.Set<Agendamento>().OrderBy(x => x.Inicio).FirstAsync(x => x.ProfissionalId == c.Antigo);
        banco.Entry(consulta).Property(x => x.Situacao).CurrentValue = SituacaoDoAgendamento.Atendido;
        banco.Add(CDML.Dominio.Portal.AvaliacaoDaConsulta.Responder(consulta, 9, "Atendimento atencioso", consulta.Data, agora));
        banco.AddRange(
            CDML.Dominio.Consultorio.AtalhoDeTexto.Criar(c.Antigo, ";normal", "Exame normal (do cadastro que sai).", agora),
            CDML.Dominio.Consultorio.AtalhoDeTexto.Criar(c.Antigo, ";retorno", "Retorno em 30 dias.", agora),
            CDML.Dominio.Consultorio.AtalhoDeTexto.Criar(c.Novo, ";normal", "Exame normal (do cadastro que fica).", agora));
        await banco.SaveChangesAsync();

        var duplicados = a.Servico<IProfissionaisDuplicados>();
        (await duplicados.PreverAsync(c.Novo, c.Antigo)).Valor!.Passam.Should().Contain(("avaliações da consulta", 1));
        var r = await duplicados.JuntarAsync(c.Novo, c.Antigo, "Cadastrado de novo junto com o login");
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var depois = a.Banco();
        (await depois.Set<CDML.Dominio.Portal.AvaliacaoDaConsulta>().AsNoTracking().SingleAsync()).ProfissionalId.Should().Be(c.Novo, "a avaliação é do cadastro que fica");
        var atalhos = await depois.Set<CDML.Dominio.Consultorio.AtalhoDeTexto>().AsNoTracking().ToListAsync();
        atalhos.Where(x => x.ProfissionalId == c.Novo).Select(x => (x.Atalho, x.Texto)).Should().BeEquivalentTo(
            [(";normal", "Exame normal (do cadastro que fica)."), (";retorno", "Retorno em 30 dias.")], "o atalho do que fica vence; o que ele não tinha passa");
        atalhos.Where(x => x.ProfissionalId == c.Antigo).Select(x => x.Atalho).Should().Equal([";normal"], "o repetido fica no cadastro desativado: nada se apaga");
        (await depois.Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "profissional.juntado")).Resumo.Should().Contain("1 avaliações da consulta").And.Contain("1 atalhos de texto");
    }

    [FatoComBanco]
    public async Task Juntar_no_antigo_leva_o_login_do_novo_e_so_o_Master_junta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var duplicados = a.Servico<IProfissionaisDuplicados>();

        // Sem administrar acessos (a gerente): vê o aviso, não junta.
        a.Usuario.Entrar("Gerente Exemplo", [.. UsuarioFalso.TodasAsPermissoes], Guid.NewGuid());
        (await duplicados.PreverAsync(c.Antigo, c.Novo)).Sucesso.Should().BeFalse();
        var semPermissao = await duplicados.JuntarAsync(c.Antigo, c.Novo, "Mesma pessoa");
        semPermissao.Sucesso.Should().BeFalse();
        semPermissao.Mensagem.Should().Contain("Master");
        (await a.Banco().Set<ProfissionalDaClinica>().CountAsync(x => x.JuntadoEmId != null)).Should().Be(0);

        a.Usuario.Entrar("Master Exemplo", DoMaster, Guid.NewGuid());
        var previsao = (await duplicados.PreverAsync(c.Antigo, c.Novo)).Valor!;
        previsao.Passam.Should().Contain(x => x.OQue.StartsWith("acesso ao sistema (heitor@exemplo.com.br)"));
        (await duplicados.JuntarAsync(c.Antigo, c.Novo, "Cadastrado de novo junto com o login")).Sucesso.Should().BeTrue();

        var banco = a.Banco();
        (await banco.Set<AgendaDoProfissional>().AsNoTracking().SingleAsync(x => x.Id == c.Antigo)).UsuarioId.Should().Be(c.UsuarioDoNovo, "o login passa para o cadastro que tem os pacientes");
        (await banco.Set<AgendaDoProfissional>().AsNoTracking().SingleAsync(x => x.Id == c.Novo)).UsuarioId.Should().BeNull();
        (await banco.Set<Agendamento>().CountAsync(x => x.ProfissionalId == c.Antigo)).Should().Be(2);
        var novo = await banco.Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(x => x.Id == c.Novo);
        novo.Ativo.Should().BeFalse();
        novo.JuntadoEmId.Should().Be(c.Antigo);
        (await a.Servico<IServicoDoProfissionalCompleto>().FaltasAsync())[c.Antigo].Should().Be(FaltaNoProfissional.Nada, "o antigo já tinha preço e repasse; agora tem o acesso");
    }

    [FatoComBanco]
    public async Task A_Equipe_avisa_o_par_parecido_e_pessoas_diferentes_tira_o_aviso()
    {
        var a = await AmbienteComBanco.CriarAsync(Quinta);
        await using var _a = a;
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        a.Usuario.Entrar("Master Exemplo", DoMaster, Guid.NewGuid());
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var um = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Rita Alves Exemplo", "CRM", "900501", "RJ", "225125", null))).Valor;
        var dois = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Rita Maria Alves Exemplo", "CRM", "900502", "RJ", "225125", null))).Valor;
        (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dr. Caio Nunes Exemplo", "CRM", "900503", "RJ", "225125", null))).Sucesso.Should().BeTrue();
        var duplicados = a.Servico<IProfissionaisDuplicados>();

        var pares = await duplicados.PossiveisDuplicadosAsync();
        pares.Select(x => (x.ProfissionalId, x.ParecidoComId)).Should().BeEquivalentTo([(um, dois), (dois, um)]);

        // Registros diferentes: não impede (um pode estar digitado errado), mas o Master é avisado antes de confirmar.
        var previsao = (await duplicados.PreverAsync(um, dois)).Valor!;
        previsao.Impedimento.Should().BeNull();
        previsao.Avisos.Should().ContainSingle(x => x.Contains("Os registros são diferentes (CRM 900501/RJ e CRM 900502/RJ)"));

        (await duplicados.SaoPessoasDiferentesAsync(um, dois)).Sucesso.Should().BeTrue();
        (await duplicados.PossiveisDuplicadosAsync()).Should().BeEmpty();
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "profissional.outra-pessoa")).Resumo.Should().Contain("pessoas diferentes");
    }
}
