using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v117 (Qualidade: Q5, Q12, LQ3): o cancelar do horário já pago, o pago em várias formas no lugar do Pagamento e o recibo da chegada
/// paga pelo detalhe. Arquivo à parte: a RecepcaoDoDia.razor não cresce (conferir-tamanho).
/// </summary>
public partial class RecepcaoDoDia
{
    private bool PodeEstornar => Usuario.Pode(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.DevolverAoPaciente);

    /// <summary>Q5 (v117): cancela e devolve o pagamento (financeiro) ou pede a devolução (recepção), com o mesmo motivo (como na Agenda).</summary>
    private async Task CancelarEDevolverAsync()
    {
        if (_cancelando is not { RecebimentoId: { } recebimento } a) return;
        if (string.IsNullOrWhiteSpace(_motivo))
        {
            _rCancelar = ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo: ele vai para o cancelamento e para a devolução." });
            return;
        }

        var podeEstornar = PodeEstornar;
        _rCancelar = await Servico.CancelarAsync(a.AgendamentoId, _motivo);
        if (!_rCancelar.Ok) return;
        var estorno = podeEstornar ? await Balcao.EstornarAsync(recebimento, _motivo) : await Balcao.PedirEstornoAsync(recebimento, _motivo);
        if (estorno.Ok) Notificacoes.Sucesso($"Horário de {a.Paciente} cancelado; {(podeEstornar ? "pagamento devolvido" : "devolução pedida ao financeiro")}.");
        else Notificacoes.Erro($"Horário de {a.Paciente} cancelado, mas a devolução não foi feita: {estorno.Mensagem} O valor ficou em Devolver, nas Entradas e saídas.");
        _cancelando = null;
        await CarregarAsync();
    }

    /// <summary>Q5: o horário a cancelar já tem recebimento do balcão: o rodapé oferece "Só cancelar" e "Cancelar e devolver".</summary>
    private bool DevolveAoCancelar => _cancelando is { ValorRecebido: > 0m, RecebimentoId: not null };

    /// <summary>
    /// Q12 (v117): o pago em várias formas ("Pago · PIX + cartão de crédito + dinheiro") não cabe no lugar do Pagamento e, em 390, cobria
    /// o nome. No lugar fica "Pago · 3 formas"; a frase inteira vai no title e no detalhe. Uma forma só: a frase como está.
    /// </summary>
    public static string? PagoNoLugar(string texto)
    {
        var formas = texto.Split(" + ", StringSplitOptions.None).Length;
        return formas > 1 ? $"Pago · {formas} formas" : null;
    }

    /// <summary>v117 (LQ3): o recibo da chegada paga pelo detalhe; some ao trocar de paciente.</summary>
    private (Guid AgendamentoId, Guid RecebimentoId)? _reciboDoDetalhe;

    private Guid? ReciboDoDetalhe(AgendamentoNaTela a) => _reciboDoDetalhe is { } r && r.AgendamentoId == a.AgendamentoId ? r.RecebimentoId : null;
}
