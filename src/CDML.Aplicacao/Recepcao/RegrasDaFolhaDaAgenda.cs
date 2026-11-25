using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Da grade da agenda para as linhas da agenda impressa (dono, 25/11/2026): uma linha por horário marcado (hora, paciente,
/// atendimento, convênio ou "Particular", situação e telefone), uma linha discreta "livre" por horário livre (para a recepção
/// anotar o encaixe à mão) e uma linha por trecho fechado, tudo pela hora. Os cancelados ficam fora (não ocupam o horário).
/// Nada de dado clínico: a grade não traz evolução nem CID, e a observação do agendamento não vai ao papel.
/// </summary>
public static class RegrasDaFolhaDaAgenda
{
    /// <summary>No dia de todos: entra quem atende no dia (turno aberto) ou tem horário marcado.</summary>
    public static bool EntraNoDiaDeTodos(ColunaDaGrade coluna)
    {
        ArgumentNullException.ThrowIfNull(coluna);
        return coluna.Blocos.Count > 0 || (coluna.TurnoInicio is not null && coluna.BloqueioDoDia is null);
    }

    public static DiaDaFolha Dia(ColunaDaGrade coluna, bool comPagamento)
    {
        ArgumentNullException.ThrowIfNull(coluna);
        var linhas = new List<LinhaDaFolha>();
        linhas.AddRange(coluna.Blocos.Select(b => new LinhaDaFolha(b.Agendamento.Inicio, b.Agendamento.Fim, TipoDeLinhaDaFolha.Horario, b.Agendamento.Paciente,
            b.Tipo, b.Agendamento.Convenio ?? "Particular", Situacao(b.Agendamento, comPagamento), b.Agendamento.Telefone, b.Agendamento.Encaixe)));
        linhas.AddRange(coluna.Livres.Select(l => new LinhaDaFolha(l.Inicio, l.Fim, TipoDeLinhaDaFolha.Livre)));
        linhas.AddRange(coluna.Fechados.Select(f => new LinhaDaFolha(f.Inicio, f.Fim, TipoDeLinhaDaFolha.Fechado, Motivo: f.Motivo)));
        var ordenadas = linhas.OrderBy(l => l.Inicio).ThenBy(l => l.Tipo).ThenBy(l => l.Paciente, StringComparer.CurrentCulture).ToList();
        return new DiaDaFolha(coluna.Data, coluna.BloqueioDoDia, ordenadas);
    }

    /// <summary>
    /// A situação no papel: "A confirmar", "Confirmado", "Chegou", "Em atendimento", "Atendido" ou "Faltou"; no particular, com
    /// <paramref name="comPagamento"/>, mais "pago", "pacote" ou "a receber".
    /// </summary>
    public static string Situacao(AgendamentoNaTela agendamento, bool comPagamento)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        var situacao = agendamento.Situacao switch
        {
            SituacaoDoAgendamento.Confirmado => "Confirmado",
            SituacaoDoAgendamento.Chegou => "Chegou",
            SituacaoDoAgendamento.EmAtendimento => "Em atendimento",
            SituacaoDoAgendamento.Atendido => "Atendido",
            SituacaoDoAgendamento.Faltou => "Faltou",
            SituacaoDoAgendamento.Cancelado => "Cancelado",
            _ => "A confirmar",
        };
        if (!comPagamento || !agendamento.Particular || agendamento.Situacao is SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado)
        {
            return situacao;
        }

        var pagamento = agendamento.Pago ? "pago" : agendamento.Pacote is not null ? "pacote" : "a receber";
        return $"{situacao} · {pagamento}";
    }
}
