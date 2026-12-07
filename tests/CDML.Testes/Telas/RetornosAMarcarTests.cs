using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// B33: "Retornos a marcar" de Recados e pendências conta o direito de retorno do cadastro que ainda falta marcar: nem o
/// marcado, nem o dispensado. O pedido de retorno do profissional saiu em 07/12/2026 (dono): o serviço não o lê mais.
/// </summary>
public class RetornosAMarcarTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static RetornoNaTela Retorno(EstadoDoRetorno estado) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", null, OrigemDoRetorno.DireitoDeRetorno, null, "Dra. Exemplo", null, Hoje, Hoje, Hoje.AddDays(30), estado,
            null, 0, null, null, estado == EstadoDoRetorno.Marcado ? Hoje.AddDays(20) : null, Hoje.AddDays(20));

    [Fact]
    public void So_o_retorno_que_falta_marcar_entra_na_conta()
    {
        var aMarcar = Retorno(EstadoDoRetorno.NoPrazo);
        var vencido = Retorno(EstadoDoRetorno.Vencido);
        var lista = new[] { aMarcar, vencido, Retorno(EstadoDoRetorno.Marcado), Retorno(EstadoDoRetorno.Dispensado) };

        RotulosDasPendencias.AMarcar(lista).Should().BeEquivalentTo([aMarcar, vencido]);
    }
}
