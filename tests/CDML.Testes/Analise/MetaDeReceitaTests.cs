using System.Globalization;
using CDML.Aplicacao.Analise;
using CDML.Dominio.Analise;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>A meta de receita sem banco: período, regra do domínio, cálculo do progresso, aviso e fatias da aba.</summary>
public class MetaDeReceitaTests
{
    private static readonly CalendarioFalso Calendario = new();   // feriados de teste: 02/11, 15/11 e 20/11/2026
    private static readonly Autor Gerente = new(Guid.NewGuid(), "Renata Gerente");
    private static readonly DateTimeOffset Agora = new(2026, 11, 13, 10, 0, 0, TimeSpan.FromHours(-3));

    private static DateOnly D(string s) => DateOnly.Parse(s, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("2026-11-15", "2026-11-09", "2026-11-15")]   // domingo fecha a semana
    [InlineData("2026-11-16", "2026-11-16", "2026-11-22")]   // segunda abre
    [InlineData("2026-11-11", "2026-11-09", "2026-11-15")]
    [InlineData("2026-12-31", "2026-12-28", "2027-01-03")]   // atravessa o ano
    public void Semana_vai_de_segunda_a_domingo(string dia, string inicio, string fim) =>
        PeriodoDaMeta.De(TipoDeMeta.Semanal, D(dia)).Should().Be((D(inicio), D(fim)));

    [Theory]
    [InlineData("2026-11-15", "2026-11-01", "2026-11-30")]
    [InlineData("2028-02-10", "2028-02-01", "2028-02-29")]
    public void Mes_vai_do_dia_1_ao_ultimo(string dia, string inicio, string fim) =>
        PeriodoDaMeta.De(TipoDeMeta.Mensal, D(dia)).Should().Be((D(inicio), D(fim)));

    [Fact]
    public void Periodo_Semana_dos_indicadores_e_a_mesma_semana_da_meta_e_compara_com_a_anterior_ate_o_mesmo_ponto()
    {
        var i = IntervaloDaAnalise.De(PeriodoDaAnalise.Semana, D("2026-11-12"));
        (i.Inicio, i.Fim, i.AnteriorInicio, i.AnteriorFim, i.AnteriorAteOMesmoPonto).Should().Be((D("2026-11-09"), D("2026-11-12"), D("2026-11-02"), D("2026-11-08"), D("2026-11-05")));
    }

    [Fact]
    public void Calculo_do_prototipo_percentual_para_baixo_dias_uteis_contando_hoje_e_ritmo_para_cima()
    {
        // 13/11/2026 (sexta): de 13 a 30/11, sem fins de semana e sem 15 e 20/11, são 11 dias úteis contando hoje.
        var p = CalculoDaMeta.Calcular(132000m, 61800m, D("2026-11-01"), D("2026-11-30"), D("2026-11-13"), Calendario);
        p.Percentual.Should().Be(46, "61.800 / 132.000 = 46,8 %, e o percentual é arredondado para baixo");
        p.Falta.Should().Be(70200m);
        p.DiasUteisQueFaltam.Should().Be(11);
        p.RitmoPorDiaUtil.Should().Be(6381.82m, "70.200 / 11 = 6.381,8181…, arredondado para cima no centavo");
        (p.RitmoPorDiaUtil!.Value * 11).Should().BeGreaterThanOrEqualTo(p.Falta, "seguir o ritmo chega à meta");
        p.Alcancada.Should().BeFalse();
    }

    [Fact]
    public void Traco_de_hoje_e_dias_uteis_passados_sobre_os_do_periodo_para_baixo()
    {
        // Novembro de 2026 no calendário de teste: 21 dias de semana menos 02 e 20/11 = 19 dias úteis. Em 13/11 (sexta), já
        // passaram 03–06 e 09–12/11 = 8 (hoje não conta: ainda está acontecendo); 8 / 19 = 42,1 % → 42.
        var p = CalculoDaMeta.Calcular(132000m, 61800m, D("2026-11-01"), D("2026-11-30"), D("2026-11-13"), Calendario);
        (p.DiasUteisDoPeriodo, p.DiasUteisPassados, p.EsperadoAteHoje).Should().Be((19, 8, (int?)42));

        // Primeiro dia útil do mês (03/11, 02 é feriado): nada passou ainda; e o dia antes do período começa do zero.
        CalculoDaMeta.Calcular(1000m, 0m, D("2026-11-01"), D("2026-11-30"), D("2026-11-03"), Calendario).EsperadoAteHoje.Should().Be(0);
        CalculoDaMeta.Calcular(1000m, 0m, D("2026-11-16"), D("2026-11-22"), D("2026-11-12"), Calendario).EsperadoAteHoje.Should().Be(0, "semana futura");

        // Domingo 15/11: a semana de 09 a 15/11 já passou inteira (09–13 = 5 dias úteis).
        var domingo = CalculoDaMeta.Calcular(1000m, 400m, D("2026-11-09"), D("2026-11-15"), D("2026-11-15"), Calendario);
        (domingo.DiasUteisDoPeriodo, domingo.EsperadoAteHoje).Should().Be((5, (int?)100));

        // Período sem nenhum dia útil (sábado a domingo com feriado): não há ritmo a seguir, nem traço.
        CalculoDaMeta.Calcular(1000m, 0m, D("2026-11-14"), D("2026-11-15"), D("2026-11-14"), Calendario).EsperadoAteHoje.Should().BeNull();
    }

    [Theory]
    [InlineData(9960, 10000, 99)]      // 99,6 % não vira 100 %
    [InlineData(10000, 10000, 100)]
    [InlineData(15000, 10000, 150)]
    [InlineData(0, 10000, 0)]
    [InlineData(-50, 10000, 0)]        // estorno maior que a entrada
    public void Percentual_e_inteiro_para_baixo(decimal realizado, decimal meta, int esperado) =>
        CalculoDaMeta.Percentual(realizado, meta).Should().Be(esperado);

    [Fact]
    public void Meta_alcancada_nao_tem_falta_nem_ritmo()
    {
        var p = CalculoDaMeta.Calcular(1000m, 1200m, D("2026-11-09"), D("2026-11-15"), D("2026-11-12"), Calendario);
        (p.Percentual, p.Falta, p.RitmoPorDiaUtil, p.Alcancada).Should().Be((120, 0m, (decimal?)null, true));
    }

    [Fact]
    public void Sem_dia_util_restante_nao_inventa_ritmo_e_periodo_futuro_conta_todos_os_dias()
    {
        // Domingo 15/11 (feriado de teste): a semana de 09 a 15/11 não tem mais dia útil.
        var domingo = CalculoDaMeta.Calcular(1000m, 400m, D("2026-11-09"), D("2026-11-15"), D("2026-11-15"), Calendario);
        (domingo.DiasUteisQueFaltam, domingo.RitmoPorDiaUtil, domingo.Falta).Should().Be((0, (decimal?)null, 600m));

        // Semana de 16 a 22/11 vista no dia 12: 16, 17, 18, 19 (20 é feriado) = 4 dias; 1000 / 4 = 250.
        var futura = CalculoDaMeta.Calcular(1000m, 0m, D("2026-11-16"), D("2026-11-22"), D("2026-11-12"), Calendario);
        (futura.DiasUteisQueFaltam, futura.RitmoPorDiaUtil).Should().Be((4, 250m));

        CalculoDaMeta.Calcular(100m, 0m, D("2026-11-16"), D("2026-11-18"), D("2026-11-12"), Calendario).RitmoPorDiaUtil.Should().Be(33.34m, "100 / 3 = 33,333…, para cima");
    }

    [Fact]
    public void Definir_guarda_quem_quando_e_a_primeira_linha_do_historico()
    {
        var (meta, h) = MetaDeReceita.Definir(TipoDeMeta.Mensal, D("2026-11-13"), 132000m, Gerente, Agora, D("2026-11-13"));
        (meta.Tipo, meta.Inicio, meta.Fim, meta.Valor, meta.DefinidaPorNome, meta.DefinidaPorId, meta.DefinidaEm).Should()
            .Be((TipoDeMeta.Mensal, D("2026-11-01"), D("2026-11-30"), 132000m, "Renata Gerente", Gerente.Id, Agora));
        (h.MetaId, h.ValorAnterior, h.ValorNovo, h.Motivo, h.PorNome).Should().Be((meta.Id, (decimal?)null, 132000m, (string?)null, "Renata Gerente"));
    }

    [Theory]
    [InlineData(0, "valor")]
    [InlineData(-10, "valor")]
    [InlineData(100.005, "valor")]
    [InlineData(100000000, "valor")]
    public void Valor_invalido_e_recusado_junto_do_campo(decimal valor, string campo)
    {
        var acao = () => MetaDeReceita.Definir(TipoDeMeta.Semanal, D("2026-11-13"), valor, Gerente, Agora, D("2026-11-13"));
        acao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    [Fact]
    public void Periodo_encerrado_nao_recebe_nem_muda_meta()
    {
        var definir = () => MetaDeReceita.Definir(TipoDeMeta.Semanal, D("2026-11-05"), 1000m, Gerente, Agora, D("2026-11-13"));
        definir.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("periodo");

        var (meta, _) = MetaDeReceita.Definir(TipoDeMeta.Semanal, D("2026-11-05"), 1000m, Gerente, Agora, D("2026-11-05"));
        var alterar = () => meta.Alterar(1200m, "Ajuste", Gerente, Agora, D("2026-11-13"));
        alterar.Should().Throw<RegraVioladaException>().Which.Message.Should().Contain("já terminou");
        meta.Valor.Should().Be(1000m);
    }

    [Fact]
    public void Alterar_pede_motivo_recusa_o_mesmo_valor_e_guarda_de_quanto_para_quanto()
    {
        var (meta, _) = MetaDeReceita.Definir(TipoDeMeta.Mensal, D("2026-11-13"), 132000m, Gerente, Agora, D("2026-11-13"));
        var semMotivo = () => meta.Alterar(120000m, "  ", Gerente, Agora, D("2026-11-13"));
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        var igual = () => meta.Alterar(132000m, "Nada", Gerente, Agora, D("2026-11-13"));
        igual.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
        var longo = () => meta.Alterar(120000m, new string('x', 301), Gerente, Agora, D("2026-11-13"));
        longo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        meta.Valor.Should().Be(132000m, "nenhuma recusa mexe no valor");

        var outra = new Autor(Guid.NewGuid(), "Outra Gerente");
        var h = meta.Alterar(120000m, "  Agenda reduzida pelo feriado ", outra, Agora.AddDays(1), D("2026-11-14"));
        (h.ValorAnterior, h.ValorNovo, h.Motivo, h.PorNome, h.PorId).Should().Be(((decimal?)132000m, 120000m, "Agenda reduzida pelo feriado", "Outra Gerente", outra.Id));
        (meta.Valor, meta.AlteradaPorNome, meta.AlteradaEm, meta.DefinidaPorNome).Should().Be((120000m, "Outra Gerente", Agora.AddDays(1), "Renata Gerente"));
    }

    [Theory]
    [InlineData(false, false, false, new[] { TipoDeMeta.Mensal })]
    [InlineData(false, false, true, new[] { TipoDeMeta.Mensal, TipoDeMeta.Semanal })]
    [InlineData(true, false, false, new TipoDeMeta[0])]                     // nunca usou semanal: não avisa da semana
    [InlineData(true, false, true, new[] { TipoDeMeta.Semanal })]
    [InlineData(true, true, true, new TipoDeMeta[0])]
    public void Aviso_de_meta_que_falta(bool temMes, bool temSemana, bool jaUsouSemanal, TipoDeMeta[] esperado)
    {
        var faltam = RegraDoAvisoDeMeta.Avaliar(D("2026-11-12"), temMes, temSemana, jaUsouSemanal);
        faltam.Select(f => f.Tipo).Should().Equal(esperado);
        foreach (var f in faltam)
        {
            (f.Inicio, f.Fim).Should().Be(f.Tipo == TipoDeMeta.Semanal ? (D("2026-11-09"), D("2026-11-15")) : (D("2026-11-01"), D("2026-11-30")));
        }
    }

    [Fact]
    public void Frases_do_aviso()
    {
        var mes = new MetaQueFalta(TipoDeMeta.Mensal, D("2026-11-01"), D("2026-11-30"));
        var semana = new MetaQueFalta(TipoDeMeta.Semanal, D("2026-11-09"), D("2026-11-15"));
        (RegraDoAvisoDeMeta.Titulo(mes), RegraDoAvisoDeMeta.Apoio(mes)).Should().Be(("Novembro sem meta de receita", "Meta mensal, de 01/11 a 30/11"));
        (RegraDoAvisoDeMeta.Titulo(semana), RegraDoAvisoDeMeta.Apoio(semana)).Should().Be(("Semana sem meta de receita", "Meta semanal, de 09/11 a 15/11"));
    }

    [Fact]
    public void Fatias_do_mes_sao_as_semanas_inteiras_que_tocam_o_mes_e_futuro_nao_tem_percentual()
    {
        var hoje = D("2026-11-12");
        var pedacos = FatiasDaMeta.Pedacos(PeriodoDaAnalise.Mes, hoje);
        pedacos.Select(p => p.Inicio).Should().Equal(D("2026-10-26"), D("2026-11-02"), D("2026-11-09"), D("2026-11-16"), D("2026-11-23"), D("2026-11-30"));
        pedacos.Should().AllSatisfy(p => p.Tipo.Should().Be(TipoDeMeta.Semanal));
        FatiasDaMeta.Pedacos(PeriodoDaAnalise.Semana, hoje).Should().Equal(pedacos);

        var receita = new Dictionary<DateOnly, decimal> { [D("2026-11-03")] = 500m, [D("2026-11-10")] = 990m, [D("2026-11-12")] = 10m, [D("2026-10-27")] = 70m };
        var metas = new Dictionary<(TipoDeMeta, DateOnly), decimal> { [(TipoDeMeta.Semanal, D("2026-11-09"))] = 1000m, [(TipoDeMeta.Semanal, D("2026-11-16"))] = 1000m };
        var f = FatiasDaMeta.Montar(PeriodoDaAnalise.Mes, hoje, receita, metas);
        f[0].Should().Be(new FatiaDaMeta(TipoDeMeta.Semanal, D("2026-10-26"), D("2026-11-01"), 70m, null, null, false, false));
        f[2].Should().Be(new FatiaDaMeta(TipoDeMeta.Semanal, D("2026-11-09"), D("2026-11-15"), 1000m, 1000m, 100, false, true));
        f[3].Should().Be(new FatiaDaMeta(TipoDeMeta.Semanal, D("2026-11-16"), D("2026-11-22"), 0m, 1000m, null, true, false));

        // Com o calendário, só a semana corrente com meta tem o traço de hoje: 09 a 11/11 já passaram, de 09 a 13/11 (5 dias úteis) = 60 %.
        var comTraco = FatiasDaMeta.Montar(PeriodoDaAnalise.Mes, hoje, receita, metas, Calendario);
        comTraco.Select(x => x.EsperadoAteHoje).Should().Equal(null, null, 60, null, null, null);
    }

    [Fact]
    public void Fatias_do_trimestre_e_do_ano_sao_os_meses()
    {
        FatiasDaMeta.Pedacos(PeriodoDaAnalise.Trimestre, D("2026-11-12")).Select(p => (p.Tipo, p.Inicio, p.Fim)).Should()
            .Equal((TipoDeMeta.Mensal, D("2026-10-01"), D("2026-10-31")), (TipoDeMeta.Mensal, D("2026-11-01"), D("2026-11-30")), (TipoDeMeta.Mensal, D("2026-12-01"), D("2026-12-31")));
        FatiasDaMeta.Pedacos(PeriodoDaAnalise.Ano, D("2026-11-12")).Should().HaveCount(12);
    }
}
