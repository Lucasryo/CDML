using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v100 (cliente, 01/12/2026): "Trocar atendimento" e "Ajustar valor" no rodapé do detalhe do paciente. Nunca pop-out sobre
/// pop-out: abrir a troca fecha o detalhe; gravada, a fila é relida. Arquivo à parte: a RecepcaoDoDia.razor não cresce.
/// </summary>
public partial class RecepcaoDoDia
{
    private Guid? _trocando;
    private bool _trocandoSoValor;

    private IEnumerable<AcaoDoPainel> AcoesDaTroca(AgendamentoNaTela a)
    {
        if (a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou) yield break;
        if (Usuario.Pode(P.Agendar)) yield return new("trocar-atendimento", "Trocar atendimento", "texto", Cb(() => AbrirTrocaAsync(a, soValor: false)));
        if (a.Particular && Usuario.Pode(P.AjustarValorDoAtendimento)) yield return new("ajustar-valor", "Ajustar valor", "texto", Cb(() => AbrirTrocaAsync(a, soValor: true)));
    }

    private async Task AbrirTrocaAsync(AgendamentoNaTela a, bool soValor)
    {
        await SelecionarAsync(null);
        (_trocando, _trocandoSoValor) = (a.AgendamentoId, soValor);
    }

    private Task TrocaFeitaAsync() => CarregarAsync();
}
