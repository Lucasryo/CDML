using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>As regras das duas filas do faturamento (autorizações e glosas), sem banco. Hoje: 12/11/2026; atendimento: 05/11/2026.</summary>
public class FilasDoFaturamentoTests
{
    private const string Exame = "40304361";
    private const string Consulta = "10101012";
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana Faturamento");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Atendimento = new(2026, 11, 5);
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private static ConvenioDeFaturamento Convenio(int? prazoDeRecurso = null)
    {
        var c = ConvenioDeFaturamento.Criar(Guid.NewGuid(), "123456", 30, 30, ExigenciaDeAutorizacao.SoNosProcedimentos, [Exame], Guid.NewGuid(), Agora);
        c.DefinirTiss(null, prazoDeRecurso, null);
        return c;
    }

    private static Guia Guia(ConvenioDeFaturamento convenio, string codigo = Exame, string? senha = null, DateOnly? data = null, DateOnly? validade = null, long numero = 1)
    {
        var g = Dominio.Faturamento.Guia.Criar(numero, new DadosDaGuia(codigo == Consulta ? TipoDeGuia.Consulta : TipoDeGuia.SpSadt, convenio.Id, Guid.NewGuid(), "Paciente Teste", "0001234500",
            new DateOnly(2027, 1, 31), Atendimento, Medica, senha, validade, [(codigo, "Procedimento de teste", 1)], null,
            codigo == Consulta ? TipoDeConsulta.Primeira : null, codigo == Consulta ? null : TipoDeAtendimento.Exame, data), Ana, Agora);
        g.AplicarPrecos(_ => (100m, "Procedimento de teste", "22"));
        return g;
    }

    [Fact]
    public void Fila_de_autorizacoes_so_tem_guia_nao_baixada_que_o_convenio_exige_e_classifica_pela_conferencia()
    {
        var c = Convenio();
        FilaDeAutorizacoes.Linha(Guia(c, Consulta), c, "Convênio Fictício", Hoje).Should().BeNull("o convênio não exige autorização para a consulta");

        var semSenha = FilaDeAutorizacoes.Linha(Guia(c), c, "Convênio Fictício", Hoje)!;
        semSenha.Should().Match<LinhaDeAutorizacao>(l => l.Situacao == SituacaoDaAutorizacao.SemSenha && l.Senha == null && l.DiasParaVencer == null && l.Procedimento == "Procedimento de teste");
        semSenha.Pendencia.Should().Be(Conferencia.Detalhadas(Guia(c), c, Hoje).First(p => p.Codigo == CodigosDePendencia.AutorizacaoAusente).Texto, "a frase é a da conferência, não uma segunda regra");
        semSenha.CodigosQueExigem.Should().Equal(Exame);

        FilaDeAutorizacoes.Linha(Guia(c, senha: "S1", validade: Hoje.AddDays(20)), c, "x", Hoje)!
            .Should().Match<LinhaDeAutorizacao>(l => l.Situacao == SituacaoDaAutorizacao.SemSenha && l.Senha == "S1", "senha sem a data da autorização ainda impede a guia");
        FilaDeAutorizacoes.Linha(Guia(c, senha: "S1", data: Atendimento.AddDays(-9), validade: Atendimento.AddDays(-1)), c, "x", Hoje)!
            .Should().Match<LinhaDeAutorizacao>(l => l.Situacao == SituacaoDaAutorizacao.Vencida && l.Pendencia!.StartsWith("a senha da autorização venceu em 04/11/2026"));
        FilaDeAutorizacoes.Linha(Guia(c, senha: "S1", data: Atendimento, validade: Atendimento.AddDays(2)), c, "x", Hoje)!
            .Should().Match<LinhaDeAutorizacao>(l => l.Situacao == SituacaoDaAutorizacao.EmDia && l.DiasParaVencer == -5 && l.Pendencia == null, "valia no dia do atendimento: a conferência aceita");
        FilaDeAutorizacoes.Linha(Guia(c, senha: "S1", data: Atendimento, validade: null), c, "x", Hoje)!.Situacao.Should().Be(SituacaoDaAutorizacao.EmDia, "sem validade informada não há o que vencer");

        var baixada = Guia(c, senha: "S1", data: Atendimento, validade: Hoje.AddDays(1));
        baixada.MarcarPronta([]);
        FilaDeAutorizacoes.Linha(baixada, c, "x", Hoje)!.Situacao.Should().Be(SituacaoDaAutorizacao.Vencendo, "pronta ainda está na fila");
        baixada.Baixar("P-1", Hoje, Ana);
        FilaDeAutorizacoes.Linha(baixada, c, "x", Hoje).Should().BeNull("guia baixada saiu da fila");
    }

    [Theory]
    [InlineData(0, SituacaoDaAutorizacao.Vencendo)]
    [InlineData(7, SituacaoDaAutorizacao.Vencendo)]
    [InlineData(8, SituacaoDaAutorizacao.EmDia)]
    public void Senha_vencendo_e_a_que_vence_de_hoje_ate_sete_dias(int dias, SituacaoDaAutorizacao esperada)
    {
        FilaDeAutorizacoes.DiasDeSenhaVencendo.Should().Be(7);
        var c = Convenio();
        FilaDeAutorizacoes.Linha(Guia(c, senha: "S1", data: Atendimento, validade: Hoje.AddDays(dias)), c, "x", Hoje)!
            .Should().Match<LinhaDeAutorizacao>(l => l.Situacao == esperada && l.DiasParaVencer == dias);
    }

    [Fact]
    public void Fila_de_autorizacoes_vem_da_que_mais_pede_acao_a_que_esta_em_dia_com_as_quatro_contagens()
    {
        var c = Convenio();
        var fila = FilaDeAutorizacoes.Montar(new[]
        {
            Guia(c, senha: "S4", data: Atendimento, validade: Hoje.AddDays(30), numero: 4),
            Guia(c, senha: "S3", data: Atendimento, validade: Hoje.AddDays(5), numero: 3),
            Guia(c, senha: "S2", data: Atendimento.AddDays(-9), validade: Atendimento.AddDays(-1), numero: 2),
            Guia(c, numero: 1),
            Guia(c, senha: "S5", data: Atendimento, validade: Hoje.AddDays(2), numero: 5),
        }.Select(g => FilaDeAutorizacoes.Linha(g, c, "x", Hoje)!));
        fila.Itens.Select(l => l.Numero).Should().Equal(1, 2, 5, 3, 4);
        fila.Resumo.Should().Be(new ResumoDasAutorizacoes(1, 1, 2, 1));
        fila.Resumo.PedemAcao.Should().Be(4, "o contador do menu: sem senha, vencidas e vencendo");
    }

    [Fact]
    public void Informar_autorizacao_grava_as_tres_e_recusa_o_que_deixaria_a_guia_sem_autorizacao_valida()
    {
        var c = Convenio();
        var g = Guia(c, senha: "VELHA", data: Atendimento.AddDays(-9), validade: Atendimento.AddDays(-1));
        var semSenha = () => g.InformarAutorizacao(" ", Atendimento, null);
        semSenha.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("senhaDaAutorizacao");
        var semData = () => g.InformarAutorizacao("NOVA", null, null);
        semData.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dataDaAutorizacao");
        var validadeAntesDaData = () => g.InformarAutorizacao("NOVA", Atendimento.AddDays(3), Atendimento.AddDays(2));
        validadeAntesDaData.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("validadeDaSenha");
        var vencida = () => g.InformarAutorizacao("NOVA", Atendimento.AddDays(-9), Atendimento.AddDays(-1));
        vencida.Should().Throw<RegraVioladaException>().WithMessage("A senha venceu em 04/11/2026, antes do atendimento (05/11/2026)*").Which.Campo.Should().Be("validadeDaSenha");
        var longa = () => g.InformarAutorizacao(new string('9', 21), Atendimento, null);
        longa.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("senhaDaAutorizacao");
        (g.SenhaDaAutorizacao, g.ValidadeDaSenha).Should().Be(("VELHA", Atendimento.AddDays(-1)), "recusa não muda a guia");

        g.InformarAutorizacao(" NOVA ", Atendimento.AddDays(-2), null);
        (g.SenhaDaAutorizacao, g.DataDaAutorizacao, g.ValidadeDaSenha).Should().Be(("NOVA", Atendimento.AddDays(-2), null), "validade em branco apaga a validade antiga (a vencida)");
        Conferencia.Detalhadas(g, c, Hoje).Should().NotContain(p => p.Acao == AcoesDePendencia.InformarAutorizacao);
        g.Situacao.Should().Be(SituacaoDaGuia.Rascunho);

        g.MarcarPronta([]);
        g.InformarAutorizacao("OUTRA", Atendimento, Atendimento.AddDays(30));
        g.Situacao.Should().Be(SituacaoDaGuia.Pronta, "informar a senha não tira a guia de pronta");
        g.Baixar("P-1", Hoje, Ana);
        var baixada = () => g.InformarAutorizacao("X", Atendimento, null);
        baixada.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("situacao");
        Dominio.Faturamento.Guia.SenhaVenceAntesDoAtendimento(Atendimento, Atendimento).Should().BeFalse("vencer no dia do atendimento ainda vale");
    }

    private static Guia Glosada(ConvenioDeFaturamento convenio, DateOnly retorno, decimal pago = 60m, long numero = 1)
    {
        var g = Guia(convenio, Consulta, numero: numero);
        g.MarcarPronta([]);
        g.Baixar($"P-{numero}", Atendimento.AddDays(1), Ana);
        g.RegistrarRetorno(pago, "Cobrança em duplicidade", retorno);
        return g;
    }

    [Fact]
    public void Prazo_do_recurso_e_o_retorno_mais_o_prazo_do_convenio_e_sem_prazo_cadastrado_fica_sem_prazo()
    {
        FilaDeGlosas.Prazo(new DateOnly(2026, 10, 20), 30).Should().Be(new DateOnly(2026, 11, 19));
        FilaDeGlosas.Prazo(new DateOnly(2026, 10, 20), null).Should().BeNull("nunca um palpite");
        FilaDeGlosas.Prazo(null, 30).Should().BeNull();

        var comPrazo = Convenio(30);
        var semPrazo = Convenio();
        FilaDeGlosas.Linha(Guia(comPrazo, Consulta), comPrazo, "x", Hoje).Should().BeNull("guia sem glosa não entra");
        var l = FilaDeGlosas.Linha(Glosada(comPrazo, new DateOnly(2026, 10, 20)), comPrazo, "Convênio Fictício", Hoje)!;
        l.Should().Match<LinhaDeGlosa>(x => x.ValorBaixado == 100m && x.ValorPago == 60m && x.ValorGlosado == 40m && x.Motivo == "Cobrança em duplicidade"
            && x.PrazoDoRecurso == new DateOnly(2026, 11, 19) && x.DiasParaOPrazo == 7 && !x.PedeAcao && x.EmRecurso && !x.PrazoVencido);
        FilaDeGlosas.Linha(Glosada(semPrazo, new DateOnly(2026, 9, 1)), semPrazo, "x", Hoje)!
            .Should().Match<LinhaDeGlosa>(x => x.PrazoDoRecurso == null && x.DiasParaOPrazo == null && !x.PedeAcao && !x.PrazoVencido, "sem prazo cadastrado não vence nem pede ação por prazo");
    }

    [Theory]
    [InlineData(6, false, false)]
    [InlineData(5, true, false)]
    [InlineData(0, true, false)]
    [InlineData(-1, true, true)]
    public void Prazo_vencendo_e_o_que_vence_em_ate_cinco_dias_e_o_vencido_tambem_pede_acao(int dias, bool pedeAcao, bool vencido)
    {
        FilaDeGlosas.DiasDePrazoVencendo.Should().Be(5);
        var c = Convenio(30);
        FilaDeGlosas.Linha(Glosada(c, Hoje.AddDays(dias - 30)), c, "x", Hoje)!
            .Should().Match<LinhaDeGlosa>(x => x.DiasParaOPrazo == dias && x.PedeAcao == pedeAcao && x.PrazoVencido == vencido);
    }

    [Fact]
    public void Glosas_vem_pelo_prazo_com_as_perdas_no_fim_e_os_numeros_do_topo_somam_das_guias()
    {
        var a = Convenio(30);
        var b = Convenio();
        var perdida = Glosada(a, new DateOnly(2026, 11, 3), 0m, 5);
        perdida.DarComoPerda("Recurso negado", new Autor(Guid.NewGuid(), "Gestora Teste"));
        var antiga = Glosada(a, new DateOnly(2025, 12, 1), 90m, 6);
        antiga.DarComoPerda("Sem documento", new Autor(Guid.NewGuid(), "Gestora Teste"));
        var fila = FilaDeGlosas.Montar(new[]
        {
            FilaDeGlosas.Linha(Glosada(a, new DateOnly(2026, 11, 10), 70m, 3), a, "A", Hoje)!,               // faltam 28
            FilaDeGlosas.Linha(Glosada(b, new DateOnly(2026, 11, 2), 55.5m, 4), b, "B", Hoje)!,              // sem prazo
            FilaDeGlosas.Linha(Glosada(a, new DateOnly(2026, 10, 15), 60m, 1), a, "A", Hoje)!,               // vence em 2
            FilaDeGlosas.Linha(Glosada(a, new DateOnly(2026, 10, 1), 80m, 2), a, "A", Hoje)!,                // venceu há 12
            FilaDeGlosas.Linha(perdida, a, "A", Hoje, new DateOnly(2026, 11, 11))!,
            FilaDeGlosas.Linha(antiga, a, "A", Hoje, new DateOnly(2025, 12, 20))!,
        }, Hoje);

        fila.Itens.Select(l => l.Numero).Should().Equal(2, 1, 3, 4, 5, 6);
        fila.Itens[4].Should().Match<LinhaDeGlosa>(l => !l.EmRecurso && !l.PedeAcao && l.DiasParaOPrazo == null && l.PerdaEm == new DateOnly(2026, 11, 11) && l.MotivoDaPerda == "Recurso negado" && l.PerdaAprovadaPor == "Gestora Teste");
        fila.Resumo.Should().Be(new ResumoDasGlosas(
            GlosadoNoMes: 30m + 44.5m + 100m, GuiasGlosadasNoMes: 3,
            EmRecurso: 30m + 44.5m + 40m + 20m, GuiasEmRecurso: 4, ConveniosEmRecurso: 2,
            PrazoVencendo: 1, PrazoVencido: 1, SemPrazo: 1,
            PerdasNoAno: 100m, GuiasPerdidasNoAno: 1, Perdas: 2));
        fila.Resumo.PedemAcao.Should().Be(2, "o contador do menu: em recurso com prazo vencendo ou vencido");
    }
}
