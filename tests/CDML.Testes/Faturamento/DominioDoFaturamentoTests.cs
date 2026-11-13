using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

public class DominioDoFaturamentoTests
{
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana Faturamento");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private static ConvenioDeFaturamento Convenio(ExigenciaDeAutorizacao exige = ExigenciaDeAutorizacao.Nunca, params string[] procedimentos) =>
        ConvenioDeFaturamento.Criar(Guid.NewGuid(), "123456", 30, 30, exige, procedimentos, Guid.NewGuid(), Agora);

    private static Guia Guia(TipoDeGuia tipo, ConvenioDeFaturamento convenio, params (string Codigo, int Qtd)[] itens) =>
        Dominio.Faturamento.Guia.Criar(1, new DadosDaGuia(tipo, convenio.Id, Guid.NewGuid(), "Paciente Teste", "0001234500", new DateOnly(2027, 1, 31),
            new DateOnly(2026, 11, 5), Medica, null, null, itens.Select(i => (i.Codigo, (string?)null, i.Qtd)).ToList(), null,
            tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null), Ana, Agora);

    [Fact]
    public void Registro_ans_e_autorizacao_por_procedimento_sao_dado_do_convenio()
    {
        var invalido = () => ConvenioDeFaturamento.Criar(Guid.NewGuid(), "12345", 30, 30, ExigenciaDeAutorizacao.Nunca, null, Guid.NewGuid(), Agora);
        invalido.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("registroAns");
        var semLista = () => Convenio(ExigenciaDeAutorizacao.SoNosProcedimentos);
        semLista.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("procedimentos");
        var c = Convenio(ExigenciaDeAutorizacao.SoNosProcedimentos, "4030.4361");
        c.ExigeAutorizacaoPara("40304361").Should().BeTrue();
        c.ExigeAutorizacaoPara("10101012").Should().BeFalse();
        Convenio(ExigenciaDeAutorizacao.Sempre).ExigeAutorizacaoPara("10101012").Should().BeTrue();
    }

    [Fact]
    public void Preco_novo_fecha_o_anterior_e_vigencia_decide_o_valor()
    {
        var antigo = PrecoDeProcedimento.Criar(Guid.NewGuid(), "40304361", "Exame", 80m, new DateOnly(2026, 1, 1), Ana, Agora);
        antigo.EncerrarAntesDe(new DateOnly(2026, 11, 10), Ana, Agora);
        antigo.VigenteAte.Should().Be(new DateOnly(2026, 11, 9));
        antigo.VigenteEm(new DateOnly(2026, 11, 9)).Should().BeTrue();
        antigo.VigenteEm(new DateOnly(2026, 11, 10)).Should().BeFalse();
        var antes = () => antigo.EncerrarAntesDe(new DateOnly(2026, 1, 1), Ana, Agora);
        antes.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Ciclo_da_guia_rascunho_pronta_baixada_e_retorno_com_glosa_vai_para_recurso()
    {
        var c = Convenio();
        var g = Guia(TipoDeGuia.SpSadt, c, ("40304361", 2));
        g.AplicarPrecos(_ => (80m, "Exame", "22"));
        Conferencia.Pendencias(g, c, new DateOnly(2026, 11, 12)).Should().BeEmpty();
        var baixarRascunho = () => g.Baixar("PORTAL-1", new DateOnly(2026, 11, 12), Ana);
        baixarRascunho.Should().Throw<RegraVioladaException>().WithMessage("*não está pronta*");

        g.MarcarPronta([]);
        g.Baixar(" PORTAL-1 ", new DateOnly(2026, 11, 12), Ana);
        g.Situacao.Should().Be(SituacaoDaGuia.Baixada);
        g.NumeroNoPortal.Should().Be("PORTAL-1");
        g.ValorBaixado.Should().Be(160m);
        var editar = () => g.Editar(new DadosDaGuia(TipoDeGuia.SpSadt, c.Id, g.PacienteId, "x", null, null, g.DataDoAtendimento, Medica, null, null, [("1", null, 1)], null));
        editar.Should().Throw<RegraVioladaException>();

        var semMotivo = () => g.RegistrarRetorno(100m, null, new DateOnly(2026, 12, 10));
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivoDaGlosa");
        g.RegistrarRetorno(100m, "Quantidade acima do autorizado", new DateOnly(2026, 12, 10));
        g.Situacao.Should().Be(SituacaoDaGuia.EmRecurso);
        g.ValorGlosado.Should().Be(60m);
        g.DarComoPerda("Recurso negado", new Autor(Guid.NewGuid(), "Gestora Teste"));
        g.Situacao.Should().Be(SituacaoDaGuia.Perda);
    }

    [Fact]
    public void Conferencia_explica_o_que_falta()
    {
        var c = Convenio(ExigenciaDeAutorizacao.SoNosProcedimentos, "40304361");
        var g = Dominio.Faturamento.Guia.Criar(1, new DadosDaGuia(TipoDeGuia.Consulta, c.Id, Guid.NewGuid(), "Paciente Teste", "0001", new DateOnly(2026, 10, 31),
            new DateOnly(2026, 11, 5), Medica with { Cbo = "" }, null, null, [("10101012", null, 1), ("40304361", null, 1)], null), Ana, Agora);
        g.AplicarPrecos(codigo => codigo == "10101012" ? (150m, "Consulta", "22") : null);

        var pendencias = Conferencia.Pendencias(g, c, new DateOnly(2026, 11, 12));

        pendencias.Should().Contain("a carteirinha venceu em 31/10/2026, antes do atendimento: confira a carteirinha nova");
        pendencias.Should().Contain("o convênio exige autorização para 40304361: informe a senha da autorização (está no portal)");
        pendencias.Should().Contain("informe a data da autorização (está no portal)");
        pendencias.Should().Contain("diga o tipo da consulta (primeira consulta ou retorno)");
        pendencias.Should().Contain("sem preço na tabela do convênio em 05/11/2026: 40304361");
        pendencias.Should().Contain(p => p.StartsWith("guia de consulta tem um procedimento só", StringComparison.Ordinal));
        pendencias.Should().Contain("complete o profissional: nome, conselho, número, UF e CBO");
        var marcar = () => g.MarcarPronta(pendencias);
        marcar.Should().Throw<RegraVioladaException>().WithMessage("Falta resolver: *");
    }

    [Fact]
    public void Conferencia_confere_as_tabelas_do_tiss()
    {
        var c = Convenio();
        var g = Dominio.Faturamento.Guia.Criar(1, new DadosDaGuia(TipoDeGuia.SpSadt, c.Id, Guid.NewGuid(), "Paciente Teste", "0001", null, new DateOnly(2026, 11, 5),
            new ProfissionalDaGuia("Dra. Exemplo", "CRX", "123", "XX", "22512"), null, null, [("40304361", null, 1)], null, TipoDeAtendimento: TipoDeAtendimento.Consulta), Ana, Agora);
        g.AplicarPrecos(_ => (80m, "Exame", "22"));

        var pendencias = Conferencia.Pendencias(g, c, new DateOnly(2026, 11, 12));

        pendencias.Should().Contain(p => p.StartsWith("conselho \"CRX\" não está na tabela do TISS", StringComparison.Ordinal));
        pendencias.Should().Contain(p => p.StartsWith("UF do conselho \"XX\" inválida", StringComparison.Ordinal));
        pendencias.Should().Contain("o CBO do profissional tem 6 números");
        pendencias.Should().Contain("atendimento do tipo consulta pede o tipo da consulta (primeira consulta ou retorno)");
        TabelasTiss.Conselhos["crm"].Should().Be("06");
        TabelasTiss.Ufs["SP"].Should().Be("35");
        var longo = () => g.Baixar(new string('9', 21), new DateOnly(2026, 11, 12), Ana);
        longo.Should().Throw<RegraVioladaException>();
        var precoAlto = () => PrecoDeProcedimento.Criar(c.Id, "40304361", "Exame", 100_000_000m, new DateOnly(2026, 1, 1), Ana, Agora);
        precoAlto.Should().Throw<RegraVioladaException>().WithMessage("*TISS*");
        var versao = () => c.DefinirTiss("4.3", null, null);
        versao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("versaoTiss");
        c.DefinirTiss(null, 30, "CLINICA001");
        (c.VersaoTiss, c.PrazoDeRecursoEmDias, c.CodigoDaClinicaNaOperadora).Should().Be(("4.03.00", 30, "CLINICA001"));
    }
}
