using CDML.Aplicacao.Financeiro;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// O "Desfazer" do fim do fluxo: o horário marcado por engano se cancela ali mesmo. B2 (v118, "errei, e agora?"): o horário pago
/// ao agendar também se desfaz, como o cancelar do pago na Recepção (Q5, v117): cancela e devolve o pagamento (quem pode devolver)
/// ou cancela e pede a devolução ao financeiro. Com dinheiro, pergunta antes; sem, é um clique, como sempre foi.
/// </summary>
public partial class FluxoPacienteNovoEAgendar
{
    public const string MotivoDoDesfazer = "Marcado por engano (desfeito no fluxo de agendar)";

    private bool PodeDevolver => Usuario.Pode(PermissoesDoFinanceiro.DevolverAoPaciente);

    /// <summary>Sem pagamento, ou pago com o recibo deste agendamento (o que o desfazer devolve). Pago sem recibo conhecido: não.</summary>
    private bool PodeDesfazer => _concluido && _agendamentoId is not null && (!_recebido || ReciboDoAgendamento is not null);

    private string RotuloDoDesfazer => ReciboDoAgendamento is null ? "Desfazer: cancelar este horário"
        : PodeDevolver ? "Desfazer: cancelar e devolver o pagamento" : "Desfazer: cancelar e pedir a devolução";

    private async Task DesfazerAsync()
    {
        if (_agendamentoId is not { } id) return;
        var recibo = ReciboDoAgendamento;
        var devolve = PodeDevolver;
        if (recibo is not null && !await Dialogos.ConfirmarAsync($"Cancelar o horário de {_paciente} e {(devolve ? "devolver o pagamento" : "pedir a devolução do pagamento")}?",
                devolve ? "O horário se libera e o pagamento é devolvido agora, com o motivo na trilha."
                        : "O horário se libera e o financeiro recebe o pedido de devolução, com o motivo. Até lá, o valor fica em Devolver.",
                devolve ? "Cancelar e devolver" : "Cancelar e pedir a devolução", perigo: true)) return;

        var r = await Agenda.CancelarAsync(id, MotivoDoDesfazer);
        if (!r.Ok) { _erro = r; return; }
        if (recibo is { } recebimento)
        {
            var estorno = devolve ? await Balcao.EstornarAsync(recebimento, MotivoDoDesfazer) : await Balcao.PedirEstornoAsync(recebimento, MotivoDoDesfazer);
            if (estorno.Ok) Notificacoes.Sucesso($"Horário de {_paciente} cancelado; {(devolve ? "pagamento devolvido" : "devolução pedida ao financeiro")}.");
            else Notificacoes.Erro($"Horário de {_paciente} cancelado, mas a devolução não foi feita: {estorno.Mensagem} O valor ficou em Devolver, nas Entradas e saídas.");
        }
        else
        {
            Notificacoes.Sucesso($"Horário de {_paciente} cancelado.");
        }

        await OnAgendado.InvokeAsync();
        await FecharAsync();
    }
}
