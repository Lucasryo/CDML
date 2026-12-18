using CDML.Aplicacao.Analise.Gestao;
using CDML.Web.Telas.Analise.Gestao;
using FluentAssertions;

namespace CDML.Testes.Telas.Gestao;

/// <summary>O período das telas da gestão (v122) e como os números delas aparecem.</summary>
public class PeriodoDaGestaoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [Fact]
    public void Cada_escolha_da_o_seu_intervalo()
    {
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.Hoje, Hoje).Should().Be((Hoje, Hoje));
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.Mes, Hoje).Should().Be((new DateOnly(2026, 11, 1), Hoje), "o resto do mês ainda não aconteceu");
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.MesAnterior, Hoje).Should().Be((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.MesAnterior, new DateOnly(2026, 3, 30)).Should().Be((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)));
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.Escolher, Hoje, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 9))
            .Should().Be((new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 9)));
    }

    [Fact]
    public void Escolher_sem_data_com_fim_antes_ou_longo_demais_fica_sem_intervalo_e_com_a_frase()
    {
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.Escolher, Hoje, new DateOnly(2026, 11, 3)).Should().BeNull();
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.Escolher, Hoje, Hoje, Hoje.AddDays(-1)).Should().BeNull();
        PeriodoDaGestao.ErroDoIntervalo(Hoje, Hoje.AddDays(-1)).Should().Be("O fim vem antes do início: troque as datas.");
        var longo = Hoje.AddDays(RegrasDaGestao.MaximoDeDias);
        PeriodoDaGestao.Intervalo(PeriodoDaGestao.Escolher, Hoje, Hoje, longo).Should().BeNull();
        PeriodoDaGestao.ErroDoIntervalo(Hoje, longo).Should().Be($"Escolha até {RegrasDaGestao.MaximoDeDias} dias.");
        PeriodoDaGestao.ErroDoIntervalo(Hoje, longo.AddDays(-1)).Should().BeNull("o máximo exato vale");
        PeriodoDaGestao.ErroDoIntervalo(null, Hoje).Should().BeNull("falta data não é erro: o campo fica marcado");
        PeriodoDaGestao.Intervalo("outra", Hoje).Should().BeNull();
    }

    [Fact]
    public void O_rotulo_diz_hoje_o_mes_ate_o_dia_o_mes_inteiro_ou_as_datas()
    {
        PeriodoDaGestao.Rotulo(Hoje, Hoje, Hoje).Should().Be("Hoje, 12/11/2026");
        PeriodoDaGestao.Rotulo(new DateOnly(2026, 11, 1), Hoje, Hoje).Should().EndWith(", até 12/11/2026");
        PeriodoDaGestao.Rotulo(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), Hoje).Should().NotContain("até").And.NotContain("/");
        PeriodoDaGestao.Rotulo(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 9), Hoje).Should().Be("03/11/2026 a 09/11/2026");
        PeriodoDaGestao.Rotulo(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 3), Hoje).Should().Be("03/11/2026");
    }

    [Fact]
    public void Porcentagem_e_variacao_em_pt_br_com_o_sinal_de_menos()
    {
        NumeroDaGestao.Percentual(41.7m).Should().Be("41,7%");
        NumeroDaGestao.Percentual(null).Should().Be("–", "sem base não há porcentagem");
        NumeroDaGestao.Variacao(12.5m).Should().Be("+12,5%");
        NumeroDaGestao.Variacao(-3m).Should().Be("−3,0%");
        NumeroDaGestao.Variacao(0m).Should().Be("+0,0%");
    }

    [Theory]
    [InlineData(5, true, "bom")]
    [InlineData(5, false, "ruim")]
    [InlineData(-5, true, "ruim")]
    [InlineData(-5, false, "bom")]
    [InlineData(0, true, "neutra")]
    public void A_variacao_e_boa_ou_ruim_conforme_a_conta(int valor, bool subirEBom, string tipo) =>
        NumeroDaGestao.TipoDaVariacao(valor, subirEBom).Should().Be(tipo);

    [Theory]
    [InlineData("Dra. Exemplo Cora Lima", "Exemplo")]
    [InlineData("Bento Fictício", "Bento")]
    [InlineData("Segunda-feira", "Segunda")]
    [InlineData("Maximilianoexemplo Souza", "Maximilia…")]
    public void O_rotulo_do_grafico_e_curto_para_caber_no_celular(string nome, string rotulo) =>
        NumeroDaGestao.RotuloDoGrafico(nome).Should().Be(rotulo);
}
