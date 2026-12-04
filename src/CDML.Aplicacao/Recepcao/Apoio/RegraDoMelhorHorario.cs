namespace CDML.Aplicacao.Recepcao.Apoio;

/// <summary>O turno do horário: manhã (antes das 12:00) ou tarde, como os livres do Agendar se agrupam.</summary>
public enum TurnoDoDia
{
    Manha = 1,
    Tarde = 2,
}

/// <summary>Um horário passado do paciente: veio (foi atendido) ou faltou.</summary>
public sealed record HorarioPassado(DateOnly Data, TimeOnly Inicio, bool Veio);

/// <summary>Um dia da semana e um turno, com quantas vezes o paciente veio e faltou neles.</summary>
public sealed record DiaETurno(DayOfWeek Dia, TurnoDoDia Turno, int Vindas, int Faltas)
{
    public int Vezes => Vindas + Faltas;
}

/// <summary>
/// O dia e o turno em que o paciente mais comparece e, se houver, aquele em que mais falta. <paramref name="Frase"/> é a linha de
/// apoio; <paramref name="PorQue"/> diz de onde veio (o histórico dele na clínica). Só sugere: nada aqui tira horário da lista.
/// </summary>
public sealed record PreferenciaDeHorario(DiaETurno Melhor, DiaETurno? Pior, int Vindas, int Faltas, string Frase, string PorQue)
{
    /// <summary>O horário cai no dia da semana e no turno em que ele mais comparece.</summary>
    public bool Prefere(DateOnly dia, TimeOnly hora) => dia.DayOfWeek == Melhor.Dia && RegraDoMelhorHorario.Turno(hora) == Melhor.Turno;
}

/// <summary>
/// v111: a preferência de dia e turno do paciente, só pelo histórico dele (comparecimentos e faltas por dia da semana e turno).
/// Regra fixa e explicável, sem pontuação: com menos de <see cref="MinimoDeVindas"/> vindas no mesmo dia e turno, não diz nada.
/// Serve para OFERECER um horário; nunca para esconder, negar ou bloquear (LGPD, art. 20).
/// </summary>
public static class RegraDoMelhorHorario
{
    /// <summary>Quantas vindas no mesmo dia da semana e turno para dizer "costuma vir".</summary>
    public const int MinimoDeVindas = 3;

    /// <summary>Quantas faltas no mesmo dia da semana e turno para citar (e pelo menos metade das vezes).</summary>
    public const int MinimoDeFaltas = 2;

    private static readonly TimeOnly Meiodia = new(12, 0);

    public static TurnoDoDia Turno(TimeOnly hora) => hora < Meiodia ? TurnoDoDia.Manha : TurnoDoDia.Tarde;

    public static PreferenciaDeHorario? Calcular(IEnumerable<HorarioPassado> historico)
    {
        ArgumentNullException.ThrowIfNull(historico);
        var celulas = historico.GroupBy(h => (h.Data.DayOfWeek, Turno: Turno(h.Inicio)))
            .Select(g => new DiaETurno(g.Key.DayOfWeek, g.Key.Turno, g.Count(h => h.Veio), g.Count(h => !h.Veio)))
            .ToList();
        // Mais vindas primeiro; no empate, quem faltou menos; depois a ordem da semana (segunda a domingo) e a manhã, para a frase não mudar à toa.
        var melhor = celulas.Where(c => c.Vindas >= MinimoDeVindas && c.Vindas > c.Faltas)
            .OrderByDescending(c => c.Vindas).ThenBy(c => c.Faltas).ThenBy(c => NaSemana(c.Dia)).ThenBy(c => c.Turno).FirstOrDefault();
        if (melhor is null) return null;
        var pior = celulas.Where(c => c != melhor && c.Faltas >= MinimoDeFaltas && c.Faltas * 2 >= c.Vezes)
            .OrderByDescending(c => c.Faltas).ThenBy(c => c.Vindas).ThenBy(c => NaSemana(c.Dia)).ThenBy(c => c.Turno).FirstOrDefault();
        var vindas = celulas.Sum(c => c.Vindas);
        var faltas = celulas.Sum(c => c.Faltas);
        var frase = $"Costuma vir {QuandoVem(melhor.Dia)} {NoTurno(melhor.Turno)} (veio {melhor.Vindas} de {melhor.Vezes} vezes)"
            + (pior is null ? "." : $"; {QuandoFalta(pior.Dia)} {NoTurno(pior.Turno)} faltou {pior.Faltas} de {pior.Vezes}.");
        var porQue = $"Pelo histórico deste paciente na clínica: {(vindas == 1 ? "1 comparecimento" : $"{vindas} comparecimentos")} e {(faltas == 1 ? "1 falta" : $"{faltas} faltas")}. "
            + "É só uma sugestão: todos os horários livres continuam na lista.";
        return new PreferenciaDeHorario(melhor, pior, vindas, faltas, frase, porQue);
    }

    private static int NaSemana(DayOfWeek d) => d == DayOfWeek.Sunday ? 7 : (int)d;

    private static string NoTurno(TurnoDoDia t) => t == TurnoDoDia.Manha ? "de manhã" : "à tarde";

    private static string QuandoVem(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "às segundas", DayOfWeek.Tuesday => "às terças", DayOfWeek.Wednesday => "às quartas", DayOfWeek.Thursday => "às quintas",
        DayOfWeek.Friday => "às sextas", DayOfWeek.Saturday => "aos sábados", _ => "aos domingos",
    };

    private static string QuandoFalta(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "nas segundas", DayOfWeek.Tuesday => "nas terças", DayOfWeek.Wednesday => "nas quartas", DayOfWeek.Thursday => "nas quintas",
        DayOfWeek.Friday => "nas sextas", DayOfWeek.Saturday => "nos sábados", _ => "nos domingos",
    };
}
