namespace CDML.Dominio.Recursos;

/// <summary>
/// v111 (Chefe, 04/12/2026): as três inovações da recepção, cada uma com o seu interruptor em Configuração › Recursos. Nenhuma
/// tem rota nem item de menu: são peças dentro de telas que já existem (o início de cada perfil, o detalhe do horário e o Agendar).
/// </summary>
public sealed class RecursosDaRecepcaoAgora : IRecursosDaArea
{
    /// <summary>O cartão "Agora" no início de cada perfil: as próximas 3 coisas a fazer, por regra.</summary>
    public const string Agora = "agora-no-inicio";

    /// <summary>A linha do tempo de um agendamento, lida da trilha de auditoria.</summary>
    public const string HistoriaDoHorario = "historia-do-horario";

    /// <summary>A linha de apoio "costuma vir às terças de manhã" no Agendar.</summary>
    public const string MelhorHorario = "melhor-horario-do-paciente";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(Agora, "Agora: as próximas 3 coisas a fazer",
            "Um cartão curto no início de cada perfil com o que pede ação primeiro (confirmar, receber, responder, avisar), por regra fixa, com o botão que resolve.",
            "Recepção", "Recepção › Recepção do dia · Consultório › Meu dia · Início", NovoDesde: "v111"),
        new(HistoriaDoHorario, "História do horário",
            "No detalhe de um agendamento, o que aconteceu com ele, do mais recente ao mais antigo: marcado, confirmado, remarcado, chegou, recebido, falta, atendido, guia.",
            "Recepção", "Recepção › Recepção do dia e Agenda › detalhe do horário", NovoDesde: "v111"),
        new(MelhorHorario, "Melhor horário para este paciente",
            "No Agendar, diz o dia da semana e o turno em que o paciente mais comparece e marca esses horários livres. Só sugere: nenhum horário some.",
            "Recepção", "Recepção › Agendar › Quando", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.Agenda),
    ];
}
