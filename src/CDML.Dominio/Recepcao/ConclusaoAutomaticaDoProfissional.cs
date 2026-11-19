using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// A conclusão automática do profissional (desligada por padrão): o atendimento que passou <see cref="HorasDepois"/> horas do
/// horário sem ser finalizado vira AVISO para o profissional e a recepção. Ligada, conclui sozinho só quem teve CHEGADA; sem
/// chegada, nunca conclui: continua aviso. Um por profissional (mesmo id da agenda).
/// </summary>
public sealed class ConclusaoAutomaticaDoProfissional
{
    public const int HorasPadrao = 10;
    public const int HorasMinimas = 1;
    public const int HorasMaximas = 72;

    private ConclusaoAutomaticaDoProfissional()
    {
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public bool Ligada { get; private set; }

    public int HorasDepois { get; private set; } = HorasPadrao;

    public DateTimeOffset AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    public static ConclusaoAutomaticaDoProfissional Nova(Guid profissionalId) => new() { Id = profissionalId };

    public void Definir(bool ligada, int horasDepois, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (horasDepois is < HorasMinimas or > HorasMaximas)
        {
            throw new RegraVioladaException($"As horas depois do horário vão de {HorasMinimas} a {HorasMaximas}.", "horas");
        }

        Ligada = ligada;
        HorasDepois = horasDepois;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    /// <summary>O agendamento passou do prazo sem ser finalizado? (Cancelado, falta e atendido nunca.)</summary>
    public static bool Passou(Agendamento a, int horasDepois, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Situacao is SituacaoDoAgendamento.Atendido or SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou)
        {
            return false;
        }

        var horario = new DateTimeOffset(a.Data.ToDateTime(a.Inicio), agora.Offset);
        return agora >= horario.AddHours(horasDepois);
    }

    /// <summary>Teve chegada (está na clínica ou em atendimento): só esse pode ser concluído sozinho.</summary>
    public static bool TeveChegada(Agendamento a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.ChegouEm is not null && a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento;
    }
}
