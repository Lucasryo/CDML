using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// B33: "Retornos a marcar" é o mesmo número no cartão de Recados e pendências e na aba Retornos da Recepção do dia. Conta só o
/// pedido de retorno que ainda falta marcar: nem o marcado, nem o dispensado, nem o direito de retorno (a janela sem cobrança).
/// </summary>
public class RetornosAMarcarTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static RetornoNaTela Retorno(OrigemDoRetorno origem, EstadoDoRetorno estado) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", null, origem, null, "Dra. Exemplo", "Dra. Exemplo", Hoje, Hoje, Hoje.AddDays(30), estado,
            null, 0, null, null, estado == EstadoDoRetorno.Marcado ? Hoje.AddDays(20) : null, Hoje.AddDays(20));

    [Fact]
    public void So_o_pedido_que_falta_marcar_entra_na_conta()
    {
        var aMarcar = Retorno(OrigemDoRetorno.PedidoDoProfissional, EstadoDoRetorno.NoPrazo);
        var vencido = Retorno(OrigemDoRetorno.PedidoDoProfissional, EstadoDoRetorno.Vencido);
        var lista = new[]
        {
            aMarcar, vencido,
            Retorno(OrigemDoRetorno.PedidoDoProfissional, EstadoDoRetorno.Marcado),
            Retorno(OrigemDoRetorno.PedidoDoProfissional, EstadoDoRetorno.Dispensado),
            Retorno(OrigemDoRetorno.DireitoDeRetorno, EstadoDoRetorno.NoPrazo),
        };

        RotulosDasPendencias.PedidosAMarcar(lista).Should().BeEquivalentTo([aMarcar, vencido]);
    }
}
