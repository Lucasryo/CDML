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

    private IEnumerable<(string Chave, string Rotulo, Action Abrir, string? Motivo)> AcoesDaTroca(AgendamentoNaTela a)
    {
        if (a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou) yield break;
        if (Usuario.Pode(P.Agendar)) yield return ("trocar-atendimento", "Trocar atendimento", () => AbrirTroca(a, false), null);
        if (Usuario.Pode(P.Agendar) && TrocaDeFormaNaTela.Cabe(a)) yield return (TrocaDeFormaNaTela.Chave, TrocaDeFormaNaTela.Acao, () => AbrirForma(a), null);
        if (a.Particular) yield return ("ajustar-valor", "Ajustar valor", () => AbrirTroca(a, true), Usuario.Pode(P.AjustarValorDoAtendimento) ? null : TrocaDoAtendimento.SoOGerenteMudaOValor);
        if (PacoteNaLinha.Cabe(a, Usuario)) yield return (PacoteNaLinha.Chave(a), PacoteNaLinha.Rotulo(a), () => AbrirPacote(a), null);
    }

    // v117 (Chefe, LQ2): o "Não usar o pacote" também no pop-out do horário (a mesma regra da linha da Recepção do dia).
    private AgendamentoNaTela? _pacoteDoAtendimento;

    private void AbrirPacote(AgendamentoNaTela a)
    {
        _aberto = null;
        _pacoteDoAtendimento = a;
    }

    // v114 (dono, 05/12/2026): "Trocar particular ou convênio" em qualquer situação viva (o pop-out TrocarFormaDoAtendimento).
    private AgendamentoNaTela? _trocandoForma;

    private void AbrirForma(AgendamentoNaTela a)
    {
        _aberto = null;
        _trocandoForma = a;
    }

    private void AbrirTroca(AgendamentoNaTela a, bool soValor)
    {
        _aberto = null;
        (_trocando, _trocandoSoValor) = (a.AgendamentoId, soValor);
    }
}
