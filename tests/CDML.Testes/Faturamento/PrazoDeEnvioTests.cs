using CDML.Dominio.Faturamento;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>A regra do prazo de envio: atendimento + prazo do convênio; vencendo nos últimos 3 dias (o mesmo da lista de guias); só rascunho e pronta contam.</summary>
public class PrazoDeEnvioTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [Theory]
    [InlineData(10, SituacaoDoPrazoDeEnvio.NoPrazo)]
    [InlineData(4, SituacaoDoPrazoDeEnvio.NoPrazo)]
    [InlineData(3, SituacaoDoPrazoDeEnvio.Vencendo)]
    [InlineData(0, SituacaoDoPrazoDeEnvio.Vencendo)]
    [InlineData(-1, SituacaoDoPrazoDeEnvio.Vencido)]
    public void Situacao_pelos_dias_que_faltam(int diasParaOPrazo, SituacaoDoPrazoDeEnvio esperada) =>
        RegraDoPrazoDeEnvio.Situacao(Hoje.AddDays(diasParaOPrazo), Hoje).Should().Be(esperada);

    [Fact]
    public void Prazo_e_o_atendimento_mais_o_prazo_do_convenio_e_so_conta_o_que_nao_foi_baixado()
    {
        RegraDoPrazoDeEnvio.Prazo(new DateOnly(2026, 10, 1), 60).Should().Be(new DateOnly(2026, 11, 30));
        RegraDoPrazoDeEnvio.Conta(SituacaoDaGuia.Pronta).Should().BeTrue();
        RegraDoPrazoDeEnvio.Conta(SituacaoDaGuia.Rascunho).Should().BeTrue();
        RegraDoPrazoDeEnvio.Conta(SituacaoDaGuia.Baixada).Should().BeFalse("baixada no portal: o convênio já recebeu");
    }
}
