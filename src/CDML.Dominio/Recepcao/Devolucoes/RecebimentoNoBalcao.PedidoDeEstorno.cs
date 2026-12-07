namespace CDML.Dominio.Recepcao;

/// <summary>v117: o pedido de devolução da recepção atendido por quem pode devolver (fora do Balcao.cs, que não cresce).</summary>
public sealed partial class RecebimentoNoBalcao
{
    /// <summary>
    /// v117 (Q2): quem pode devolver atendeu o pedido da recepção devolvendo PARTE do comprovante: o pedido acaba (a linha deixa de
    /// dizer "Devolução pedida"). Quem pediu, quando e o motivo vão para a trilha de quem chama, antes. Sem pedido aberto: nada muda.
    /// </summary>
    public void AtenderPedidoDeEstorno()
    {
        if (!EstornoPedido) return;
        EstornoPedidoEm = null;
        EstornoPedidoPorNome = null;
        MotivoDoPedidoDeEstorno = null;
    }
}
