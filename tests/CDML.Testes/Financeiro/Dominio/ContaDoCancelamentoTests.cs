using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>A conta do cancelamento do pacote (dono, 25/11/2026): devolve o pago além do usado; o usado além do pago continua devido.</summary>
public class ContaDoCancelamentoTests
{
    [Theory]
    [InlineData(1000, 10, 4, 1000, 400, 600, 0)]   // pago inteiro: 6 não usadas × 100
    [InlineData(1000, 10, 0, 1000, 0, 1000, 0)]    // nada usado: devolve tudo
    [InlineData(1000, 10, 10, 1000, 1000, 0, 0)]   // tudo usado: nada a devolver
    [InlineData(1000, 10, 4, 250, 400, 0, 150)]    // pago em parte: o usado além do pago fica devido
    [InlineData(1000, 3, 1, 1000, 333.34, 666.66, 0)] // centavos: a primeira sessão leva o centavo que sobra (Dinheiro.Dividir)
    public void Devolve_o_pago_alem_do_usado(decimal preco, int sessoes, int usadas, decimal pago, decimal usado, decimal devolver, decimal devido)
    {
        var c = new ContaDoCancelamento(preco, sessoes, usadas, pago);
        (c.Usado, c.ADevolver, c.AindaDevido).Should().Be((usado, devolver, devido));
    }

    [Fact]
    public void Devolver_menos_que_a_conta_pede_motivo_e_mais_que_a_conta_e_recusado()
    {
        var c = new ContaDoCancelamento(1000m, 10, 4, 1000m);
        c.ConferirDevolucao(600m, null).Should().BeNull("a conta inteira não pede motivo");
        c.ConferirDevolucao(540m, "  Multa de 10%  ").Should().Be("Multa de 10%");
        FluentActions.Invoking(() => c.ConferirDevolucao(540m, null)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivoDoAjuste");
        FluentActions.Invoking(() => c.ConferirDevolucao(600.01m, null)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
        FluentActions.Invoking(() => c.ConferirDevolucao(-1m, "x")).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
        FluentActions.Invoking(() => c.ConferirDevolucao(10.001m, "Multa")).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
    }

    [Fact]
    public void O_valor_do_robo_do_cancelamento_por_extenso() => Extenso.Reais(630m).Should().Be("seiscentos e trinta reais");
}
