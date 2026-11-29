using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Implantacao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v95.1 (Chefe, 29/11/2026): a conversão da partida da v95 criou tipo repetido ("Consulta de pediatria" ao lado da "Consulta Pediatria"),
/// tipo sem preço e nome em caixa errada ("Consulta de pEDIATRA"). Aqui: a regra de semelhança dos nomes, a conversão corrigida e o
/// comando "arrumar-tipos-da-partida", cada um com a prova do contrário. Só dados fictícios; PostgreSQL de verdade nos de banco.
/// </summary>
public class TiposDaPartidaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static readonly Autor Teste = new(null, "Teste fictício");

    private static readonly string[] Gestora =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDasEspecialidades.Configurar,
        PermissoesDoFaturamento.Configurar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
        PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    [Theory]
    [InlineData("Consulta de PEDIATRA FICTÍCIA", "Consulta Pediatria Fictícia")]
    [InlineData("Consulta de ortopedista fictícia", "consulta ORTOPEDIA ficticia")]
    [InlineData("consulta com clinico geral", "Consulta de Clínica Geral")]
    [InlineData("Consulta da urologista", "Consulta de urologia")]
    [InlineData("Consulta  de   Cardiologia.", "consulta cardiologia")]
    public void Nomes_semelhantes_sao_o_mesmo_tipo(string a, string b) => NomeDoTipo.Semelhantes(a, b).Should().BeTrue($"{NomeDoTipo.Chave(a)} = {NomeDoTipo.Chave(b)}");

    [Theory]
    [InlineData("Consulta de psicologia infantil", "Consulta Psicologia")]
    [InlineData("Consulta de neuropediatria", "Consulta Pediatria")]
    [InlineData("Consulta de nutrição com bioimpedância", "Consulta Nutricionista")]
    [InlineData("ANGIOLOGISTA", "Consulta de angiologia")]
    [InlineData("", "")]
    public void Nomes_diferentes_nao_juntam(string a, string b) => NomeDoTipo.Semelhantes(a, b).Should().BeFalse($"{NomeDoTipo.Chave(a)} ≠ {NomeDoTipo.Chave(b)}");

    [Theory]
    [InlineData("Consulta de pEDIATRA", "Consulta de Pediatra")]
    [InlineData("consulta DE clínica GERAL", "Consulta de Clínica Geral")]
    [InlineData("Consulta de nutrição com bioimpedância", "Consulta de Nutrição com Bioimpedância")]
    [InlineData("De ponta a ponta", "De Ponta a Ponta")]
    public void O_nome_sai_em_caixa_de_titulo(string nome, string titulo) => NomeDoTipo.Titulo(nome).Should().Be(titulo);

    [Fact]
    public void Assunto_tira_so_a_natureza()
    {
        NomeDoTipo.Assunto("Consulta de angiologia").Should().Be(NomeDoTipo.Assunto("ANGIOLOGISTA")).And.NotBeEmpty();
        NomeDoTipo.Assunto("Retorno").Should().BeEmpty();
    }

    [Fact]
    public async Task O_comando_sem_previa_nem_confirmacao_certa_nao_roda()
    {
        var configuracao = new ConfigurationBuilder().Build();
        var erro = new StringWriter();
        (await ComandosDaArrumacaoDosTipos.ArrumarAsync(configuracao, [], TextWriter.Null, erro)).Should().Be(2);
        (await ComandosDaArrumacaoDosTipos.ArrumarAsync(configuracao, ["--confirmar", "sim"], TextWriter.Null, erro)).Should().Be(2);
        (await ComandosDaArrumacaoDosTipos.ArrumarAsync(configuracao, ["--previa", "--confirmar", "TIPOS"], TextWriter.Null, erro)).Should().Be(2);
        erro.ToString().Should().Contain("--confirmar TIPOS");
    }

    private static async Task<(AmbienteComBanco A, Guid Cartao)> AmbienteAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Renata Gestora", Gestora);
        var categoria = await a.CategoriaAsync("1.01");
        var cartao = await a.Servico<IServicoDeConvenios>().CriarComCadastroAsync("Cartão Fictício Brisa", null,
            new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
        cartao.Sucesso.Should().BeTrue(cartao.Mensagem);
        return (a, cartao.Valor);
    }

    private static Task<PrecoDoParticular?> PrecoAsync(AmbienteComBanco a, Guid tipo, Guid? convenio = null) =>
        a.Banco().Set<PrecoDoParticular>().ToListAsync().ContinueWith(t =>
            ContaDoAgendamento.PrecoPeloCatalogoAsync(a.Servico<IDadosDoFinanceiro>(), t.Result, TipoDeAgendamento.Consulta, null, Guid.NewGuid(), Hoje, tipo, convenio)).Unwrap();

    [FatoComBanco]
    public async Task A_conversao_usa_o_tipo_de_nome_semelhante_escreve_em_caixa_de_titulo_e_nao_cria_tipo_sem_preco()
    {
        var (a, cartao) = await AmbienteAsync();
        await using var _ = a;
        var agora = a.Relogio.Agora;
        var de = Hoje.AddDays(-60);
        var b = a.Banco();
        // Antes da v95: a consulta de ortopedia já existia SEM especialidade; o preço estava na especialidade "ORTOPEDISTA FICTÍCIA".
        var ortopedia = TipoDeAtendimentoDaAgenda.Criar("Consulta Ortopedia Fictícia", TipoDeAgendamento.Consulta, 30, null, null, null, Teste, agora);
        var exame = TipoDeAtendimentoDaAgenda.Criar("GERIATRA FICTÍCIA", TipoDeAgendamento.Exame, 30, null, null, null, Teste, agora);
        b.AddRange(ortopedia, exame);
        b.Add(EspecialidadeDaClinica.Criar("ORTOPEDISTA FICTÍCIA", null, 1, Teste, agora));
        b.Add(EspecialidadeDaClinica.Criar("Hebiatria Fictícia", null, 2, Teste, agora));
        b.Add(EspecialidadeDaClinica.Criar("GERIATRIA FICTÍCIA", null, 3, Teste, agora));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta ortopedia", 211m, de, Teste, agora, "ORTOPEDISTA FICTÍCIA"));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta ortopedia (cartão)", 177m, de, Teste, agora, "ORTOPEDISTA FICTÍCIA", null, cartao));
        b.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta geriatria", 233m, de, Teste, agora, "GERIATRIA FICTÍCIA"));
        await b.SaveChangesAsync();

        (await ServicosSemEspecialidade.RodarAsync(a.Servico<IDadosDoFinanceiro>(), agora)).Should().Be(2, "a Consulta de Geriatria Fictícia e o Retorno de todos");
        var tipos = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().ToListAsync();
        tipos.Where(t => t.Natureza == TipoDeAgendamento.Consulta).Select(t => t.Nome).Should().BeEquivalentTo(
            ["Consulta Ortopedia Fictícia", "Consulta de Geriatria Fictícia"], "a ortopedia usa o tipo que já existia (nome semelhante); geriatria sai em caixa de título");
        tipos.Should().NotContain(t => t.Nome.Contains("Hebiatria"), "especialidade sem preço não ganha tipo");
        tipos.Should().NotContain(t => t.Nome.Contains("oRTOPEDISTA") || t.Nome.Contains("gERIATRIA"), "nunca a caixa quebrada");
        tipos.Single(t => t.Nome == "GERIATRA FICTÍCIA").Natureza.Should().Be(TipoDeAgendamento.Exame, "o exame de nome parecido é outra natureza: não serve à consulta");

        // O preço antigo foi para o tipo que já existia, no particular e no cartão.
        (await PrecoAsync(a, ortopedia.Id))!.Valor.Should().Be(211m);
        (await PrecoAsync(a, ortopedia.Id, cartao))!.Valor.Should().Be(177m);
        (await PrecoAsync(a, tipos.Single(t => t.Nome == "Consulta de Geriatria Fictícia").Id))!.Valor.Should().Be(233m);
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.TipoDeAtendimentoId == exame.Id)).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Arrumar_junta_o_repetido_desativa_o_sem_preco_renomeia_o_resto_pula_o_que_tem_agendamento_e_uma_vez_so()
    {
        var (a, cartao) = await AmbienteAsync();
        await using var _ = a;
        var agora = a.Relogio.Agora;
        var de = Hoje.AddDays(-1);
        var sistema = ServicosSemEspecialidade.Sistema;
        TipoDeAtendimentoDaAgenda Tipo(string nome, Autor autor, TipoDeAgendamento natureza = TipoDeAgendamento.Consulta) =>
            TipoDeAtendimentoDaAgenda.Criar(nome, natureza, 30, null, null, null, autor, agora);
        PrecoDoParticular Preco(TipoDeAtendimentoDaAgenda t, decimal valor, Guid? convenio = null) =>
            PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, t.Nome, valor, de, Teste, agora, null, t.Id, convenio);

        // O retrato da produção, com nomes fictícios.
        var antigo = Tipo("Consulta Ortopedia Fictícia", Teste);
        var repetido = Tipo("Consulta de oRTOPEDISTA FICTÍCIA", sistema);
        var repetidoSemPreco = Tipo("Consulta de ortopedia fictícia", sistema);
        var semPreco = Tipo("Consulta de hEBIATRIA FICTÍCIA", sistema);
        var renomear = Tipo("Consulta de geriatria fictícia", sistema);
        var exameParecido = Tipo("GERIATRA FICTÍCIA", Teste, TipoDeAgendamento.Exame);
        var comAgendamento = Tipo("Consulta de mastologia fictícia", sistema);
        var daClinica = Tipo("Consulta de cARDIOLOGIA FICTÍCIA", Teste); // prova negativa: não é da partida, não se toca
        var b = a.Banco();
        b.AddRange(antigo, repetido, repetidoSemPreco, semPreco, renomear, exameParecido, comAgendamento, daClinica);
        b.AddRange(Preco(antigo, 150m), Preco(repetido, 211m), Preco(repetido, 177m, cartao), Preco(renomear, 233m), Preco(renomear, 190m, cartao), Preco(comAgendamento, 260m));
        await b.SaveChangesAsync();
        var agendamento = await MarcarAsync(a, comAgendamento.Id);

        var dados = a.Servico<IDadosDoFinanceiro>();
        var previa = await ArrumacaoDosTiposDaPartida.PreverAsync(dados, Hoje);
        previa.Linhas.Should().Equal(
            "Consulta de geriatria fictícia: renomeia para Consulta de Geriatria Fictícia (parece GERIATRA FICTÍCIA, que é exame: outra natureza, não junta)",
            "Consulta de hEBIATRIA FICTÍCIA: desativa (sem preço nenhum)",
            "Consulta de mastologia fictícia: pula, tem 1 agendamento(s) (nada muda neste tipo; veja com a clínica)",
            "Consulta de oRTOPEDISTA FICTÍCIA: junta em Consulta Ortopedia Fictícia",
            "  preço Particular R$ 211,00: mantém o de Consulta Ortopedia Fictícia (R$ 150,00); este fica no histórico do tipo desativado",
            "  preço Cartão Fictício Brisa R$ 177,00: passa para Consulta Ortopedia Fictícia",
            "Consulta de ortopedia fictícia: junta em Consulta Ortopedia Fictícia");
        (previa.Juntados, previa.Desativados, previa.Renomeados, previa.PrecosPassados, previa.PrecosMantidos, previa.Pulados).Should().Be((2, 1, 1, 1, 1, 1));
        previa.Frase(previa: true).Should().StartWith("Vai juntar 2 tipo(s)");

        // A prévia não grava nada.
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().CountAsync(t => !t.Ativo)).Should().Be(0);
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.TipoDeAtendimentoId == antigo.Id)).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == ArrumacaoDosTiposDaPartida.Acao)).Should().Be(0);

        var feito = await ArrumacaoDosTiposDaPartida.AplicarAsync(dados, agora);
        feito.Linhas.Should().Equal(previa.Linhas, "aplica exatamente o que a prévia mostrou");

        var tipos = await a.Banco().Set<TipoDeAtendimentoDaAgenda>().ToDictionaryAsync(t => t.Id);
        (tipos[repetido.Id].Ativo, tipos[repetidoSemPreco.Id].Ativo, tipos[semPreco.Id].Ativo).Should().Be((false, false, false));
        (tipos[antigo.Id].Ativo, tipos[antigo.Id].Nome).Should().Be((true, "Consulta Ortopedia Fictícia"));
        (tipos[renomear.Id].Ativo, tipos[renomear.Id].Nome).Should().Be((true, "Consulta de Geriatria Fictícia"));
        (tipos[exameParecido.Id].Ativo, tipos[exameParecido.Id].Natureza).Should().Be((true, TipoDeAgendamento.Exame));
        (tipos[comAgendamento.Id].Ativo, tipos[comAgendamento.Id].Nome).Should().Be((true, "Consulta de mastologia fictícia"), "tipo com agendamento é pulado");
        (tipos[daClinica.Id].Ativo, tipos[daClinica.Id].Nome).Should().Be((true, "Consulta de cARDIOLOGIA FICTÍCIA"), "só mexe no que a partida criou");
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == agendamento)).TipoDeAtendimentoId.Should().Be(comAgendamento.Id);

        // O antigo mantém o preço dele no particular e ganhou o do cartão, que não tinha. Nada se apagou.
        (await PrecoAsync(a, antigo.Id))!.Valor.Should().Be(150m);
        (await PrecoAsync(a, antigo.Id, cartao))!.Valor.Should().Be(177m);
        (await a.Banco().Set<PrecoDoParticular>().SingleAsync(p => p.Valor == 211m)).TipoDeAtendimentoId.Should().Be(repetido.Id, "fica no histórico do tipo desativado");
        (await a.Banco().Set<PrecoDoParticular>().CountAsync()).Should().Be(6);
        (await PrecoAsync(a, renomear.Id, cartao))!.Valor.Should().Be(190m, "renomear leva o preço junto");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == ArrumacaoDosTiposDaPartida.Acao)).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "agenda.tipo-desativado")).Should().Be(3);

        // Uma vez só: a segunda prévia não tem o que fazer (só repete os avisos) e aplicar de novo não grava trilha.
        var deNovo = await ArrumacaoDosTiposDaPartida.PreverAsync(dados, Hoje);
        deNovo.NadaAFazer.Should().BeTrue(string.Join('\n', deNovo.Linhas));
        deNovo.Linhas.Should().Equal(
            "Consulta de Geriatria Fictícia: fica (parece GERIATRA FICTÍCIA, que é exame: outra natureza, não junta)",
            "Consulta de mastologia fictícia: pula, tem 1 agendamento(s) (nada muda neste tipo; veja com a clínica)");
        (await ArrumacaoDosTiposDaPartida.AplicarAsync(dados, agora)).NadaAFazer.Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == ArrumacaoDosTiposDaPartida.Acao)).Should().Be(1);
    }

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid tipo)
    {
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Arrumação", "CRM", "654411", "SP", "225125"))).Valor;
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Arrumação", null, new DateOnly(1979, 4, 5),
            RecepcaoNoBancoTests.Cpf("518237481"), SexoDoPaciente.Feminino, "(11) 90000-0021", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje.AddDays(6), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null,
            TipoDeAtendimentoId: tipo));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return marcado.Valor!.AgendamentoId;
    }
}
