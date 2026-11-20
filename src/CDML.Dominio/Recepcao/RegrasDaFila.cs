using System.Globalization;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// As condições de atendimento prioritário que a recepção MARCA na chegada (Lei 10.048/2000, com a redação da Lei
/// 13.146/2015). A idade (60+ e 80+) não se marca: vem da data de nascimento (Estatuto da Pessoa Idosa, Lei 10.741/2003,
/// com a prioridade especial dos 80+ da Lei 13.466/2017). Nenhuma delas é dado clínico: é o que a lei manda considerar
/// na ordem de atendimento, e a recepção registra o que a pessoa declara ou mostra.
/// </summary>
[Flags]
public enum CondicaoDePrioridade
{
    Nenhuma = 0,
    Gestante = 1,
    Lactante = 2,

    /// <summary>Pessoa acompanhada de criança de colo.</summary>
    CriancaDeColo = 4,

    /// <summary>Pessoa com deficiência (inclusive a pessoa com transtorno do espectro autista, Lei 12.764/2012).</summary>
    PessoaComDeficiencia = 8,

    MobilidadeReduzida = 16,
    Obesidade = 32,
}

/// <summary>O nível da prioridade na ordem sugerida: 80+ antes de todos; depois as outras prioridades legais; depois os demais.</summary>
public enum NivelDePrioridade
{
    Comum = 0,
    Legal = 1,
    Idosa80 = 2,
}

/// <summary>Quem chegou e espera ser chamado, como a ordem sugerida precisa saber.</summary>
public sealed record EsperaNaFila(Guid AgendamentoId, Guid ProfissionalId, DateTimeOffset ChegouEm, TimeOnly Inicio, bool SemHorario, NivelDePrioridade Nivel);

/// <summary>
/// As regras da fila do dia, num lugar só (as telas só desenham): o nível da prioridade legal, a ordem de atendimento
/// sugerida, a espera desde a chegada, o atraso de quem ainda não chegou e o nome que o painel da sala de espera mostra.
/// </summary>
public static class RegrasDaFila
{
    /// <summary>A espera que acende o alerta suave, quando a clínica não configurou outra.</summary>
    public const int LimiteDeEsperaPadrao = 30;

    /// <summary>Quantos minutos depois do horário marcado quem não chegou passa a aparecer como atrasado (padrão).</summary>
    public const int ToleranciaDeAtrasoPadrao = 15;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly HashSet<string> Particulas = new(StringComparer.OrdinalIgnoreCase) { "da", "de", "do", "das", "dos", "e", "d'" };

    /// <summary>
    /// O nível da prioridade: 80 anos ou mais (Lei 13.466/2017) acima de todos; 60 anos ou mais, ou qualquer condição marcada,
    /// prioridade legal; senão, comum. Sem data de nascimento, a idade não conta (a recepção pode completar a ficha).
    /// </summary>
    public static NivelDePrioridade Nivel(DateOnly? nascimento, CondicaoDePrioridade condicoes, DateOnly hoje)
    {
        var idade = nascimento is { } n ? Paciente.Idade(n, hoje) : (int?)null;
        if (idade >= 80)
        {
            return NivelDePrioridade.Idosa80;
        }

        return idade >= 60 || condicoes != CondicaoDePrioridade.Nenhuma ? NivelDePrioridade.Legal : NivelDePrioridade.Comum;
    }

    /// <summary>Os motivos da prioridade, em palavras curtas da recepção (a idade primeiro).</summary>
    public static IReadOnlyList<string> Motivos(DateOnly? nascimento, CondicaoDePrioridade condicoes, DateOnly hoje)
    {
        var lista = new List<string>();
        var idade = nascimento is { } n ? Paciente.Idade(n, hoje) : (int?)null;
        if (idade >= 80)
        {
            lista.Add("80+");
        }
        else if (idade >= 60)
        {
            lista.Add("60+");
        }

        foreach (var c in Todas.Where(c => condicoes.HasFlag(c)))
        {
            lista.Add(Rotulo(c));
        }

        return lista;
    }

    /// <summary>As condições que a recepção pode marcar, na ordem da tela.</summary>
    public static IReadOnlyList<CondicaoDePrioridade> Todas { get; } =
    [
        CondicaoDePrioridade.Gestante, CondicaoDePrioridade.Lactante, CondicaoDePrioridade.CriancaDeColo,
        CondicaoDePrioridade.PessoaComDeficiencia, CondicaoDePrioridade.MobilidadeReduzida, CondicaoDePrioridade.Obesidade,
    ];

    /// <summary>
    /// As condições marcadas na chegada que importam a quem prescreve (C22, Bot Consultório, 19/11): gestante e lactante vão
    /// para o cabeçalho do atendimento, junto das alergias. As outras (criança de colo, mobilidade…) são só da fila.
    /// </summary>
    public static IReadOnlyList<string> ParaQuemPrescreve(CondicaoDePrioridade marcadas) =>
        [.. new[] { CondicaoDePrioridade.Gestante, CondicaoDePrioridade.Lactante }.Where(c => marcadas.HasFlag(c)).Select(Rotulo)];

    public static string Rotulo(CondicaoDePrioridade c) => c switch
    {
        CondicaoDePrioridade.Gestante => "Gestante",
        CondicaoDePrioridade.Lactante => "Lactante",
        CondicaoDePrioridade.CriancaDeColo => "Criança de colo",
        CondicaoDePrioridade.PessoaComDeficiencia => "Pessoa com deficiência",
        CondicaoDePrioridade.MobilidadeReduzida => "Mobilidade reduzida",
        CondicaoDePrioridade.Obesidade => "Obesidade",
        _ => "Sem prioridade",
    };

    /// <summary>
    /// As condições que valem para sempre e o sistema já preenche na próxima chegada (as outras — gestante, lactante, criança de
    /// colo — passam, e a recepção marca de novo).
    /// </summary>
    public const CondicaoDePrioridade Permanentes = CondicaoDePrioridade.PessoaComDeficiencia;

    /// <summary>
    /// A ordem de atendimento sugerida para quem chegou e espera ser chamado, POR PROFISSIONAL (cada um chama os seus):
    /// primeiro quem já está na vez (o horário marcado já começou, ou é atendimento sem horário, por ordem de chegada); entre
    /// eles, 80+ antes, depois as prioridades legais, depois os demais; no mesmo nível, quem chegou primeiro. Quem chegou
    /// adiantado espera o próprio horário (a prioridade não passa a frente de quem está marcado antes e já está na vez).
    /// Devolve cada agendamento com a posição na fila do seu profissional (1 = o próximo).
    /// </summary>
    public static IReadOnlyList<(Guid AgendamentoId, int Posicao)> OrdemSugerida(IEnumerable<EsperaNaFila> esperando, TimeOnly agora)
    {
        ArgumentNullException.ThrowIfNull(esperando);
        return esperando
            .GroupBy(e => e.ProfissionalId)
            .SelectMany(g => g
                .OrderBy(e => e.SemHorario || e.Inicio <= agora ? 0 : 1)
                .ThenByDescending(e => e.Nivel)
                .ThenBy(e => e.ChegouEm)
                .ThenBy(e => e.Inicio)
                .Select((e, i) => (e.AgendamentoId, i + 1)))
            .ToList();
    }

    /// <summary>Há quanto tempo a pessoa espera desde que chegou (nunca negativo).</summary>
    public static TimeSpan Espera(DateTimeOffset chegouEm, DateTimeOffset agora) => agora > chegouEm ? agora - chegouEm : TimeSpan.Zero;

    /// <summary>Se a espera passou do limite da clínica (o alerta suave da fila).</summary>
    public static bool PassouDoLimite(DateTimeOffset chegouEm, DateTimeOffset agora, int limiteEmMinutos) =>
        limiteEmMinutos > 0 && Espera(chegouEm, agora).TotalMinutes >= limiteEmMinutos;

    /// <summary>
    /// Os minutos de atraso de quem ainda não chegou (agendado ou confirmado, no dia, com horário marcado): nulo enquanto não
    /// passou da tolerância. Atendimento sem horário nunca está atrasado.
    /// </summary>
    public static int? MinutosDeAtraso(DateOnly data, TimeOnly inicio, bool aberto, bool semHorario, DateTime agoraNaClinica, int toleranciaEmMinutos)
    {
        if (!aberto || semHorario || data != DateOnly.FromDateTime(agoraNaClinica))
        {
            return null;
        }

        var minutos = (int)(agoraNaClinica - data.ToDateTime(inicio)).TotalMinutes;
        return minutos > Math.Max(0, toleranciaEmMinutos) ? minutos : null;
    }

    /// <summary>
    /// O nome que o painel da sala de espera mostra (LGPD: o mínimo para a pessoa se reconhecer): o primeiro nome e a inicial
    /// do último sobrenome — "Helena P." —, a partir do nome para chamar (o social, quando há). Nunca o nome completo.
    /// </summary>
    public static string NomeNoPainel(string nomeParaChamar)
    {
        var partes = (nomeParaChamar ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length == 0)
        {
            return "Paciente";
        }

        var primeiro = Capitular(partes[0]);
        var sobrenome = partes.Skip(1).Where(p => !Particulas.Contains(p)).LastOrDefault();
        return sobrenome is null ? primeiro : $"{primeiro} {char.ToUpper(sobrenome[0], PtBr)}.";
    }

    private static string Capitular(string palavra) =>
        palavra.Length == 0 ? palavra : char.ToUpper(palavra[0], PtBr) + palavra[1..].ToLower(PtBr);
}
