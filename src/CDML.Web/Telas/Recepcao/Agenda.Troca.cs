using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v100 (cliente, 01/12/2026): "Trocar atendimento" e "Ajustar valor" no pop-out do horário na Agenda. Abrir fecha o pop-out
/// (um por vez); gravada, a grade é relida. Arquivo à parte: a Agenda.razor não cresce (conferir-tamanho).
/// </summary>
public partial class Agenda
{
    private Guid? _trocando;
    private bool _trocandoSoValor;

    private IEnumerable<(string Chave, string Rotulo, bool SoValor)> AcoesDaTroca(AgendamentoNaTela a)
    {
        if (a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou) yield break;
        if (Usuario.Pode(P.Agendar)) yield return ("trocar-atendimento", "Trocar atendimento", false);
        if (a.Particular && Usuario.Pode(P.AjustarValorDoAtendimento)) yield return ("ajustar-valor", "Ajustar valor", true);
    }

    private void AbrirTroca(AgendamentoNaTela a, bool soValor)
    {
        _aberto = null;
        (_trocando, _trocandoSoValor) = (a.AgendamentoId, soValor);
    }
}
