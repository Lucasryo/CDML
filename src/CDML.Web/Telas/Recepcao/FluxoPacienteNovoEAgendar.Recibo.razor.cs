namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// U1 (teste de uso de 01/12/2026): depois do "Pago agora", o fim do fluxo imprime o RECIBO do pagamento (formas, valor, quem
/// recebeu), não o comprovante do agendamento. O recibo fica preso ao agendamento em que foi feito: ao recomeçar o fluxo, outro
/// agendamento não herda o recibo do anterior. Sem recebimento ("A receber no dia"), segue o comprovante do agendamento.
/// </summary>
public partial class FluxoPacienteNovoEAgendar
{
    private (Guid Agendamento, Guid Recebimento)? _recibo;

    /// <summary>O recibo do pagamento feito neste agendamento, se houve.</summary>
    private Guid? ReciboDoAgendamento => _recibo is { } r && r.Agendamento == _agendamentoId ? r.Recebimento : null;

    private string RotuloDoComprovante => ReciboDoAgendamento is null ? "Imprimir o comprovante" : "Imprimir o recibo";

    /// <summary>O ReceberNoBalcao embutido avisa o recebimento feito antes do OnRecebido.</summary>
    private void GuardarRecibo(Guid recebimentoId) => _recibo = _agendamentoId is { } a ? (a, recebimentoId) : null;

    private void AbrirComprovante()
    {
        if (ReciboDoAgendamento is { } recibo)
        {
            Nav.NavigateTo($"recepcao/comprovante/{recibo}");
        }
        else if (_agendamentoId is { } id)
        {
            Nav.NavigateTo($"recepcao/agendamento/{id}/comprovante");
        }
    }
}
