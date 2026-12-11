using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v118 (M1 e B2, "errei, e agora?"): o horário cancelado por engano, pago ou não, se reativa no mesmo dia pela recepção. O aviso do
/// cancelar traz "Desfazer" (sem pergunta: é logo após o clique); depois, a linha cancelada hoje tem "Reativar o horário", com a
/// pergunta. A regra é do motor (ServicoDoAtendimento.ReativarNoDiaAsync: horário livre, dia que não passou, conta de volta).
/// </summary>
public static class ReativarNaTela
{
    public const string Acao = "Reativar o horário";

    /// <summary>Cancelado hoje, de um dia que não passou, com horário (o sem horário não volta), para quem agenda.</summary>
    public static bool Pode(AgendamentoNaTela a, DateTimeOffset agora, bool agenda)
    {
        ArgumentNullException.ThrowIfNull(a);
        var hoje = DateOnly.FromDateTime(agora.DateTime);
        return agenda && a.Situacao == SituacaoDoAgendamento.Cancelado && !a.SemHorario && a.Data >= hoje
            && a.CanceladoEm is { } em && DateOnly.FromDateTime(em.ToOffset(agora.Offset).DateTime) == hoje;
    }

    public static string Pergunta(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return $"Reativar o horário de {a.Paciente}?";
    }

    /// <summary>Diz o que volta e quando não volta (a tela diz a verdade).</summary>
    public static string Explicacao(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return $"O horário de {a.Data:dd/MM} às {a.Inicio:HH\\:mm} volta a marcado, com a conta de antes. Se alguém já ocupou o horário, nada muda.";
    }
}

public partial class RecepcaoDoDia
{
    private async Task ReativarAsync(AgendamentoNaTela a, bool perguntar)
    {
        if (perguntar && !await Dialogos.ConfirmarAsync(ReativarNaTela.Pergunta(a), ReativarNaTela.Explicacao(a), ReativarNaTela.Acao)) return;
        await AgirAsync(a, () => Servico.ReativarNoDiaAsync(a.AgendamentoId), null, null);
    }
}
