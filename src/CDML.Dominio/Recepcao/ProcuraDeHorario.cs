namespace CDML.Dominio.Recepcao;

/// <summary>Um horário livre achado na procura: de quem, quando.</summary>
public sealed record HorarioAchado(Guid ProfissionalId, DateOnly Data, TimeOnly Inicio, TimeOnly Fim);

/// <summary>
/// A procura de horário livre, num lugar só (a grade da agenda, a procura do "próximo horário" e a lista de espera usam esta
/// regra): o horário começa no passo da duração pedida (PassoDosLivres), cabe inteiro no turno sem tocar a pausa (com a duração PEDIDA,
/// que pode ser a do tipo de atendimento e não a da grade), não está bloqueado, não é feriado, não passou e não toca nenhum
/// agendamento que ocupa a agenda.
/// </summary>
public static class ProcuraDeHorario
{
    /// <summary>Quantas opções a recepção vê.</summary>
    public const int Opcoes = 5;

    /// <summary>Até quantos dias à frente a procura olha.</summary>
    public const int DiasDeProcura = 90;

    /// <summary>
    /// O expediente da clínica quando o profissional não tem grade (dono, 24/11/2026): a clínica ainda não guarda o horário de
    /// funcionamento, então vale 07:00 às 19:00, todos os dias. Só serve para a recepção VER e clicar os horários; nada bloqueia.
    /// </summary>
    public static readonly TimeOnly ExpedienteDe = new(7, 0);

    public static readonly TimeOnly ExpedienteAte = new(19, 0);

    public const int DuracaoSemGrade = 30;

    /// <summary>
    /// v98-2 (dono, 30/11/2026): os livres andam no passo da DURAÇÃO do tipo, na grade da semana e no guia do Agendar juntos. Só as
    /// durações que dividem a hora (15, 20, 30 e 60) viram passo; as outras (45, 50, 90…) andam de 30 em 30, para os horários
    /// ficarem nos números redondos que a recepção fala ao telefone.
    /// </summary>
    public static int PassoDosLivres(int duracaoEmMinutos) => duracaoEmMinutos is 15 or 20 or 30 or 60 ? duracaoEmMinutos : 30;

    /// <summary>
    /// Os horários que se OFERECEM num dia (v98-2: uma regra só para tudo o que oferece horário: a grade, o Agendar, o portal, o
    /// pedido do portal, a Minha agenda, o encaixe): no passo da duração (<see cref="PassoDosLivres"/>), cabendo inteiros no turno
    /// sem tocar a pausa, antes de olhar agendamento e bloqueio. Sem duração, a da grade. Só quem CONTA vagas (a Mesa, o RDO, a
    /// prévia da semana do guia) usa o passo da grade (<see cref="AgendaDoProfissional.Horarios"/>): eles medem capacidade, não
    /// oferecem horário. PassoDosLivresTests guarda isso.
    /// </summary>
    public static IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> Passos(AgendaDoProfissional agenda, DateOnly data, int? duracaoEmMinutos = null)
    {
        ArgumentNullException.ThrowIfNull(agenda);
        if (agenda.TurnoDo(data) is not { } turno) return [];
        var duracao = duracaoEmMinutos ?? agenda.DuracaoEmMinutos;
        return Inicios(turno.Inicio, turno.Fim, PassoDosLivres(duracao), turno.PausaDe, turno.PausaAte)
            .Select(inicio => (Inicio: inicio, Fim: inicio.AddMinutes(duracao)))
            .Where(h => h.Fim > h.Inicio && turno.Cabe(h.Inicio, h.Fim))
            .ToList();
    }

    /// <summary>
    /// Os começos possíveis de <paramref name="de"/> até antes de <paramref name="ate"/>, de <paramref name="passo"/> em passo. Quem
    /// cai na pausa pula para o fim dela, e a contagem recomeça dali (como a grade sempre fez).
    /// </summary>
    public static IEnumerable<TimeOnly> Inicios(TimeOnly de, TimeOnly ate, int passo, TimeOnly? pausaDe = null, TimeOnly? pausaAte = null)
    {
        if (passo <= 0) yield break;
        var h = de;
        while (h < ate)
        {
            if (pausaDe is { } pd && pausaAte is { } pa && h >= pd && h < pa)
            {
                h = pa;
                continue;
            }

            yield return h;
            var proximo = h.AddMinutes(passo);
            if (proximo <= h) yield break;   // passou da meia-noite
            h = proximo;
        }
    }

    /// <summary>
    /// A duração dos horários de quem não tem grade: o passo mais comum dos agendamentos dele (entre 10 e 120 minutos), ou 30.
    /// O importado da Amplimed, por exemplo, marcava de 15 em 15.
    /// </summary>
    public static int DuracaoSemAgenda(IEnumerable<Agendamento> doProfissional)
    {
        ArgumentNullException.ThrowIfNull(doProfissional);
        var comum = doProfissional.Where(a => !a.SemHorario && a.DuracaoEmMinutos is >= 10 and <= 120)
            .GroupBy(a => a.DuracaoEmMinutos).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (int?)g.Key).FirstOrDefault();
        return comum ?? DuracaoSemGrade;
    }

    /// <summary>
    /// Os horários livres de quem NÃO tem grade (dono, 24/11/2026: todo horário do dia aparece e se clica): do começo ao fim do
    /// expediente, no passo da duração, sem tocar agendamento que ocupa, bloqueio nem feriado, e sem o que já passou. A recepção
    /// marca como encaixe (sem grade, a agenda não tem turno para conferir).
    /// </summary>
    public static IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> LivresSemGrade(Guid profissionalId, DateOnly data, int duracaoEmMinutos,
        IEnumerable<Agendamento> doProfissional, IEnumerable<BloqueioDaAgenda> bloqueios, string? feriado, DateTime agoraNaClinica,
        TimeOnly? de = null, TimeOnly? ate = null)
    {
        ArgumentNullException.ThrowIfNull(doProfissional);
        ArgumentNullException.ThrowIfNull(bloqueios);
        if (feriado is not null || duracaoEmMinutos <= 0)
        {
            return [];
        }

        var inicioDoDia = de ?? ExpedienteDe;
        var fimDoDia = ate ?? ExpedienteAte;
        var limite = agoraNaClinica.AddSeconds(-agoraNaClinica.Second);
        var ocupados = doProfissional.Where(a => a.Ocupa && a.Data == data).ToList();
        var bs = bloqueios.ToList();
        var lista = new List<(TimeOnly, TimeOnly)>();
        foreach (var inicio in Inicios(inicioDoDia, fimDoDia, PassoDosLivres(duracaoEmMinutos)))
        {
            var fim = inicio.AddMinutes(duracaoEmMinutos);
            if (fim <= inicio || fim > fimDoDia)
            {
                break;
            }

            if (data.ToDateTime(inicio) < limite || bs.Any(b => b.Cobre(profissionalId, data, inicio, fim)) || ocupados.Any(a => a.Inicio < fim && a.Fim > inicio))
            {
                continue;
            }

            lista.Add((inicio, fim));
        }

        return lista;
    }

    /// <summary>Os horários livres de um profissional num dia, para a duração pedida (nula: a da grade).</summary>
    public static IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> Livres(AgendaDoProfissional? agenda, DateOnly data, int? duracaoEmMinutos,
        IEnumerable<Agendamento> doProfissional, IEnumerable<BloqueioDaAgenda> bloqueios, string? feriado, DateTime agoraNaClinica)
    {
        ArgumentNullException.ThrowIfNull(doProfissional);
        ArgumentNullException.ThrowIfNull(bloqueios);
        if (agenda is null || feriado is not null)
        {
            return [];
        }

        var limite = agoraNaClinica.AddSeconds(-agoraNaClinica.Second);
        var ocupados = doProfissional.Where(a => a.Ocupa && a.Data == data).ToList();
        var bs = bloqueios.ToList();
        var lista = new List<(TimeOnly, TimeOnly)>();
        foreach (var (inicio, fim) in Passos(agenda, data, duracaoEmMinutos))
        {
            if (data.ToDateTime(inicio) < limite || bs.Any(b => b.Cobre(agenda.Id, data, inicio, fim)) || ocupados.Any(a => a.Inicio < fim && a.Fim > inicio))
            {
                continue;
            }

            lista.Add((inicio, fim));
        }

        return lista;
    }

    /// <summary>
    /// Os primeiros horários livres entre as agendas, do mais cedo ao mais tarde (no mesmo horário, na ordem das agendas), a
    /// partir de <paramref name="aPartirDe"/> e por <paramref name="dias"/> dias.
    /// </summary>
    /// <param name="duracao">A duração pedida para cada agenda (a do tipo de atendimento, ou a da grade).</param>
    /// <param name="periodo">Só os que começam nestes períodos (Qualquer: todos).</param>
    public static IReadOnlyList<HorarioAchado> Proximos(IReadOnlyList<AgendaDoProfissional> agendas, Func<AgendaDoProfissional, int> duracao, DateOnly aPartirDe, int dias,
        Func<DateOnly, string?> feriado, IEnumerable<Agendamento> agendamentos, IEnumerable<BloqueioDaAgenda> bloqueios, DateTime agoraNaClinica,
        PeriodoDoDia periodo = PeriodoDoDia.Qualquer, int quantos = Opcoes)
    {
        ArgumentNullException.ThrowIfNull(agendas);
        ArgumentNullException.ThrowIfNull(duracao);
        ArgumentNullException.ThrowIfNull(feriado);
        var porProfissional = (agendamentos ?? []).ToLookup(a => a.ProfissionalId);
        var bs = (bloqueios ?? []).ToList();
        var achados = new List<HorarioAchado>();
        for (var d = aPartirDe; d < aPartirDe.AddDays(dias) && achados.Count < quantos; d = d.AddDays(1))
        {
            var nome = feriado(d);
            var doDia = new List<HorarioAchado>();
            foreach (var agenda in agendas)
            {
                var dia = d;
                doDia.AddRange(Livres(agenda, d, duracao(agenda), porProfissional[agenda.Id].Where(a => a.Data == dia), bs, nome, agoraNaClinica)
                    .Where(h => periodo == PeriodoDoDia.Qualquer || (periodo & RegrasDaListaDeEspera.PeriodoDe(h.Inicio)) != 0)
                    .Select(h => new HorarioAchado(agenda.Id, dia, h.Inicio, h.Fim)));
            }

            achados.AddRange(doDia.OrderBy(h => h.Inicio).Take(quantos - achados.Count));
        }

        return achados;
    }
}
