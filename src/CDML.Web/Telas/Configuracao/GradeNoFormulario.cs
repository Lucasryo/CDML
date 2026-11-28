using System.Globalization;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Configuracao;

/// <summary>Um dia da grade como a pessoa digita (hora em texto "HH:mm"); quem confere é o motor.</summary>
public sealed class TurnoNoFormulario(DayOfWeek dia)
{
    public DayOfWeek Dia { get; } = dia;
    public bool Atende { get; set; }
    public string? Inicio { get; set; } = "08:00";
    public string? Fim { get; set; } = "18:00";
    public string? PausaDe { get; set; }
    public string? PausaAte { get; set; }
}

/// <summary>
/// A grade semanal do profissional como a tela a edita (rodada v88): a MESMA peça no guia "Novo profissional", na aba Agenda do
/// editar e na Agenda › Grade do profissional (sem código duplicado). Atalhos de preenchimento e a prévia da semana ao vivo.
/// </summary>
public sealed class GradeNoFormulario
{
    public string? Duracao { get; set; } = "30";
    public string? Procedimento { get; set; }
    public List<TurnoNoFormulario> Turnos { get; } = [.. RegrasDoProfissionalCompleto.DiasDaSemana.Select(d => new TurnoNoFormulario(d))];

    /// <summary>
    /// A grade que existe; sem ela, com <paramref name="comecaDeSegASex"/>, de segunda a sexta, 8h às 18h, almoço ao meio-dia (o
    /// começo de sempre da Agenda); sem, nenhum dia marcado (o guia oferece os atalhos).
    /// </summary>
    public static GradeNoFormulario De(AgendaInformada? agenda, bool comecaDeSegASex = false, int? duracaoSugerida = null)
    {
        var g = new GradeNoFormulario();
        if (agenda is not null)
        {
            g.Copiar(agenda);
            g.Procedimento = agenda.ProcedimentoDaConsulta;
            return g;
        }

        if (duracaoSugerida is { } d) g.Duracao = d.ToString(CultureInfo.InvariantCulture);
        foreach (var t in g.Turnos)
        {
            t.Atende = comecaDeSegASex && t.Dia is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            (t.PausaDe, t.PausaAte) = ("12:00", "13:00");
        }

        return g;
    }

    /// <summary>Atalho: estes turnos valem, os outros dias deixam de atender (os horários deles ficam, para voltar a marcar).</summary>
    public void Usar(IReadOnlyList<TurnoInformado> turnos)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        foreach (var t in Turnos)
        {
            var novo = turnos.FirstOrDefault(x => x.Dia == t.Dia);
            t.Atende = novo is not null;
            if (novo is null) continue;
            t.Inicio = Hora(novo.Inicio);
            t.Fim = Hora(novo.Fim);
            t.PausaDe = novo.PausaDe is { } de ? Hora(de) : null;
            t.PausaAte = novo.PausaAte is { } ate ? Hora(ate) : null;
        }
    }

    /// <summary>"Copiar de outro profissional": a duração e os dias dele (o código TUSS é de cada um e não se copia).</summary>
    public void Copiar(AgendaInformada agenda)
    {
        ArgumentNullException.ThrowIfNull(agenda);
        Duracao = agenda.DuracaoEmMinutos.ToString(CultureInfo.InvariantCulture);
        Usar(agenda.Turnos);
    }

    public bool AlgumDia => Turnos.Any(t => t.Atende);

    /// <summary>A grade para o motor, ou os erros de digitação (hora em branco, duração que não é número), com o nome do campo.</summary>
    public (AgendaInformada? Agenda, IReadOnlyDictionary<string, string>? Erros) Ler()
    {
        var turnos = new List<TurnoInformado>();
        foreach (var t in Turnos.Where(t => t.Atende))
        {
            if (Formato.LerHora(t.Inicio) is not { } ini || Formato.LerHora(t.Fim) is not { } fim)
                return (null, new Dictionary<string, string> { ["Turnos"] = $"{CDML.Dominio.Recepcao.TurnoDaAgenda.NomeDoDia(t.Dia)}: informe o início e o fim." });
            turnos.Add(new TurnoInformado(t.Dia, ini, fim, Formato.LerHora(t.PausaDe), Formato.LerHora(t.PausaAte)));
        }

        if (!int.TryParse(Duracao, NumberStyles.None, CultureInfo.InvariantCulture, out var duracao))
            return (null, new Dictionary<string, string> { ["Duracao"] = "Informe a duração em minutos (por exemplo, 30)." });
        return (new AgendaInformada(duracao, turnos, string.IsNullOrWhiteSpace(Procedimento) ? null : Procedimento.Trim()), null);
    }

    /// <summary>A prévia da semana ao vivo (a mesma conta da agenda); com digitação incompleta, a frase do que falta.</summary>
    public PreviaDaSemana Previa()
    {
        var (agenda, erros) = Ler();
        return agenda is null ? new PreviaDaSemana([], 0, erros?.Values.FirstOrDefault()) : RegrasDoProfissionalCompleto.Previa(agenda.DuracaoEmMinutos, agenda.Turnos);
    }

    private static string Hora(TimeOnly h) => h.ToString("HH:mm", CultureInfo.InvariantCulture);
}
