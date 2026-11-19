using CDML.Web.Design;
using FluentAssertions;

namespace CDML.Testes.Telas;

public class GraficosTests
{
    [Fact]
    public void Linha_coloca_o_primeiro_ponto_na_esquerda_e_o_zero_no_pe_do_desenho()
    {
        var d = Graficos.Linha([0m, 50m, 100m], null, [(0, "01"), (2, "03")], marcador: 2, maximo: 100m);

        d.Linha.Should().StartWith("M8.0,176.0");
        d.Marcador.Should().Be(new PontoDoDesenho(632, 8));
        d.Eixo.Select(e => e.Ancora).Should().Equal("start", "end");
        d.Meta.Should().BeNull();
    }

    [Fact]
    public void Realizado_mais_curto_que_o_previsto_usa_a_escala_do_mes_inteiro()
    {
        var d = Graficos.Linha([10m, 20m], [10m, 20m, 30m, 40m], [], maximo: 40m);

        d.Meta.Should().NotBeNull();
        d.Linha.Should().EndWith("216.0,92.0", "o segundo dia fica a um terço da largura (x=216), não no fim; 20 de 40 fica na metade da altura");
    }

    [Fact]
    public void Linha_com_menos_de_dois_pontos_e_defeito_de_quem_chama()
    {
        var acao = () => Graficos.Linha([1m], null, []);
        acao.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0, 4, 1)]
    [InlineData(9, 12, 3)]
    [InlineData(19, 20, 5)]
    [InlineData(31, 32, 8)]
    [InlineData(47, 80, 20)]
    [InlineData(18_400, 20_000, 5_000)]
    [InlineData(93_000, 100_000, 25_000)]
    public void Escala_do_eixo_tem_topo_redondo_em_quatro_passos_inteiros(int maior, int topo, int passo)
    {
        Graficos.Escala(maior).Should().Be(new EscalaDoGrafico(topo, passo));
    }

    [Theory]
    [InlineData(0, false, "0")]
    [InlineData(1250, false, "1.250")]
    [InlineData(500, true, "R$ 500")]
    [InlineData(12_000, true, "R$ 12 mil")]
    [InlineData(2_500, true, "R$ 2,5 mil")]
    [InlineData(1_200_000, true, "R$ 1,2 mi")]
    public void Valor_curto_do_eixo_abrevia_o_dinheiro(int valor, bool dinheiro, string esperado)
    {
        Graficos.ValorCurto(valor, dinheiro).Should().Be(esperado);
    }

    [Fact]
    public void Barra_guarda_o_periodo_a_serie_e_o_valor_para_a_dica()
    {
        var b = Graficos.Barras([[10m, null], [4m, 2m]], ["a", "b"], 20m, esquerda: 72);

        b.Select(x => (x.Grupo, x.Serie, x.Valor)).Should().Equal((0, 0, 10m), (1, 0, 4m), (1, 1, 2m));
        b[0].X.Should().Be(72, "a primeira barra começa depois do espaço do eixo");
    }
}

