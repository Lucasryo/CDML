using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// O "Chamar próximo" do Meu dia (dono, 26/11/2026: "precisa SOMENTE do Atender e Chamar próximo"): uma regra só para a tela do
/// médico, a do motor e a da prévia. O próximo é quem já chegou e aguarda, na ordem da fila (prioridade legal e chegada); sem ninguém
/// aguardando, o primeiro marcado de hoje que ainda não chegou, pelo horário (o atrasado primeiro). Quem já foi chamado, está na sala,
/// foi atendido, faltou ou cancelou não entra. Chamar registra a chegada se faltar (regra do dono de 20/11) e nunca espera o
/// pagamento: a recepção recebe o aviso para cobrar.
/// </summary>
public static class RegraDoProximo
{
    /// <summary>O agendamento a chamar agora; nulo quando não há ninguém (a tela diz "Ninguém para chamar").</summary>
    public static Guid? AChamar(FilaDoConsultorio fila, IEnumerable<AgendamentoNaTela> agendaDeHoje)
    {
        ArgumentNullException.ThrowIfNull(fila);
        ArgumentNullException.ThrowIfNull(agendaDeHoje);
        if (fila.Linhas.FirstOrDefault(l => l.DoUsuario && l.Situacao == SituacaoDoAtendimentoClinico.Aguardando) is { } aguardando)
        {
            return aguardando.AgendamentoId;
        }

        var naFila = fila.Linhas.Select(l => l.AgendamentoId).ToHashSet();
        return agendaDeHoje
            .Where(a => !naFila.Contains(a.AgendamentoId) && a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado)
            .OrderBy(a => a.SemHorario).ThenBy(a => a.Inicio)
            .Select(a => (Guid?)a.AgendamentoId)
            .FirstOrDefault();
    }
}
