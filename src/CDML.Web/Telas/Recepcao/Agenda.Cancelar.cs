using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v118 (M1, B2): reativar o horário cancelado hoje por engano, e o cancelar com devolução. Arquivo à parte: a Agenda.razor é grande
/// e não cresce (conferir-tamanho; revisão da Qualidade).
/// </summary>
public partial class Agenda
{
    private async Task ReativarComPerguntaAsync(AgendamentoNaTela a)
    {
        if (await Dialogos.ConfirmarAsync(ReativarNaTela.Pergunta(a), ReativarNaTela.Explicacao(a), ReativarNaTela.Acao)) await ReativarAsync(a);
    }

    /// <summary>v118 (M1, B2): o Desfazer do aviso do cancelar reativa o horário (o motor confere se ainda está livre).</summary>
    private async Task ReativarAsync(AgendamentoNaTela a)
    {
        var r = await Servico.ReativarNoDiaAsync(a.AgendamentoId);
        if (r.Ok) Notificacoes.Sucesso($"{r.Mensagem} {a.Paciente}.");
        else Notificacoes.Erro(r.FraseSemCampo);
        await RecarregarAsync();
    }

    /// <summary>Cancela o horário e devolve o pagamento (financeiro) ou pede o estorno (recepção), com o mesmo motivo.</summary>
    private async Task CancelarEEstornarAsync()
    {
        if (_cancelando is not { RecebimentoId: { } recebimento } a) return;
        if (string.IsNullOrWhiteSpace(_motivo))
        {
            _rCancelar = ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo: ele vai para o cancelamento e para a devolução." });
            return;
        }

        var balcao = (IBalcaoNaTela?)Servicos.GetService(typeof(IBalcaoNaTela));   // antes do await (CI ac37419d)
        _rCancelar = await Servico.CancelarAsync(a.AgendamentoId, _motivo);
        if (!_rCancelar.Ok) return;
        var estorno = balcao is null ? null : PodeEstornar ? await balcao.EstornarAsync(recebimento, _motivo) : await balcao.PedirEstornoAsync(recebimento, _motivo);
        if (estorno is { Ok: true }) Notificacoes.Sucesso($"Horário de {a.Paciente} cancelado; {(PodeEstornar ? "pagamento devolvido" : "devolução pedida ao financeiro")}.");
        else Notificacoes.Erro($"Horário de {a.Paciente} cancelado, mas a devolução não foi feita: {estorno?.Mensagem ?? "tente pelo Caixa"}");
        _cancelando = null;
        await RecarregarAsync();
        await MostrarVagaAbertaAsync(new VagaPedida(a.ProfissionalId, a.Data, a.Inicio));
    }
}
