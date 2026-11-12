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

    [Fact]
    public void Rosca_reparte_a_circunferencia_na_ordem_das_cores_e_ignora_total_zero()
    {
        var f = Graficos.Rosca([30m, 10m]);

        f.Should().HaveCount(2);
        f[0].Cor.Should().Be("var(--graf-1)");
        f[1].Inicio.Should().Be("-376.99");
        Graficos.Rosca([0m]).Should().BeEmpty();
    }
}
