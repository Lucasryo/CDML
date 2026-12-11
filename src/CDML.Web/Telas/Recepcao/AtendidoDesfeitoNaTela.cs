using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v118 (A3, caça "errei, e agora?" da Qualidade): o "Marcar atendido" na pessoa errada se desfaz no mesmo dia, pela recepção, como a
/// falta (v110). As frases e a condição num lugar só; a regra é do motor (ServicoDoAtendimento.DesfazerAtendidoNoDiaAsync).
/// </summary>
public static class AtendidoDesfeitoNaTela
{
    public const string Acao = "Desfazer o atendido";

    /// <summary>A linha de hoje em "Atendido", para quem registra a chegada, enquanto a guia não foi ao faturamento.</summary>
    public static bool Pode(AgendamentoNaTela a, DateOnly hoje, bool registraChegada)
    {
        ArgumentNullException.ThrowIfNull(a);
        return registraChegada && a.Situacao == SituacaoDoAgendamento.Atendido && a.Data == hoje && a.Guia != GuiaDoAtendimento.Enviada;
    }

    public static string Pergunta(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return $"Desfazer o atendido de {a.Paciente}?";
    }

    /// <summary>Diz para onde o paciente volta e o que fica (a tela diz a verdade).</summary>
    public static string Explicacao(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var volta = a.ChegouEm is null ? "volta a marcado" : "volta para a sala de espera";
        return $"O paciente {volta}. A conta e o recebimento ficam como estão. Se o profissional já finalizou a evolução, não se desfaz.";
    }

    /// <summary>A mudança na linha na hora do clique.</summary>
    public static MudancaNaLinha NaLinha(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(a.ChegouEm is not null ? SituacaoDoAgendamento.Chegou : a.ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado);
    }
}
