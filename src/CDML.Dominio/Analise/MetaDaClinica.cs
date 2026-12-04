using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Analise;

/// <summary>
/// Os valores de uma meta do mês. Tudo é opcional: a gerência informa só o que acompanha. Ocupação e faltas em % (0 a 100, uma
/// casa); ticket e receita em reais. A receita aqui é só do profissional: a da clínica é a meta de receita do mês
/// (<see cref="MetaDeReceita"/>), que já existe e tem histórico.
/// </summary>
public sealed record ValoresDaMeta(decimal? OcupacaoMinima, decimal? FaltaMaxima, decimal? TicketMedio, decimal? Receita)
{
    public bool Vazia => OcupacaoMinima is null && FaltaMaxima is null && TicketMedio is null && Receita is null;
}

/// <summary>
/// v111: as metas simples do mês, da clínica (<see cref="AlvoId"/> vazio) ou de um profissional: ocupação mínima da agenda, taxa
/// de falta máxima, ticket médio e, no profissional, a receita produzida. Uma linha por mês e alvo (o índice único segura o duplo
/// clique). O mês sem meta própria segue a última informada antes dele: a gerência não redigita todo mês.
/// </summary>
public sealed class MetaDaClinica
{
    public const decimal ValorMaximo = 99_999_999.99m;

    private MetaDaClinica()
    {
        DefinidaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O primeiro dia do mês da meta.</summary>
    public DateOnly Mes { get; private set; }

    /// <summary>O profissional da meta; <see cref="Guid.Empty"/> é a clínica inteira (nunca nulo: o índice único precisa do valor).</summary>
    public Guid AlvoId { get; private set; }

    public decimal? OcupacaoMinima { get; private set; }

    public decimal? FaltaMaxima { get; private set; }

    public decimal? TicketMedio { get; private set; }

    public decimal? Receita { get; private set; }

    public DateTimeOffset DefinidaEm { get; private set; }

    public Guid? DefinidaPorId { get; private set; }

    public string DefinidaPorNome { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string? AlteradaPorNome { get; private set; }

    public bool DaClinica => AlvoId == Guid.Empty;

    public ValoresDaMeta Valores => new(OcupacaoMinima, FaltaMaxima, TicketMedio, Receita);

    public static DateOnly MesDe(DateOnly dia) => new(dia.Year, dia.Month, 1);

    public static MetaDaClinica Definir(DateOnly dia, Guid? profissionalId, ValoresDaMeta valores, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var meta = new MetaDaClinica
        {
            Id = Guid.NewGuid(),
            Mes = MesDe(dia),
            AlvoId = profissionalId ?? Guid.Empty,
            DefinidaEm = agora,
            DefinidaPorId = autor.Id,
            DefinidaPorNome = autor.Nome,
        };
        meta.Por(valores);
        return meta;
    }

    public void Alterar(ValoresDaMeta valores, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Por(valores);
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    private void Por(ValoresDaMeta v)
    {
        ArgumentNullException.ThrowIfNull(v);
        Percentual(v.OcupacaoMinima, "ocupacao", "A ocupação");
        Percentual(v.FaltaMaxima, "falta", "A taxa de falta");
        Reais(v.TicketMedio, "ticket", "O ticket médio");
        Reais(v.Receita, "receita", "A receita");
        if (DaClinica && v.Receita is not null)
        {
            throw new RegraVioladaException("A receita da clínica é a meta de receita do mês, em Indicadores › Receita e meta.", "receita");
        }

        OcupacaoMinima = Arredondar(v.OcupacaoMinima, 1);
        FaltaMaxima = Arredondar(v.FaltaMaxima, 1);
        TicketMedio = Arredondar(v.TicketMedio, 2);
        Receita = Arredondar(v.Receita, 2);
    }

    private static decimal? Arredondar(decimal? valor, int casas) => valor is { } x ? Math.Round(x, casas, MidpointRounding.AwayFromZero) : null;

    private static void Percentual(decimal? valor, string campo, string nome)
    {
        if (valor is { } x && (x <= 0m || x > 100m))
        {
            throw new RegraVioladaException($"{nome} vai de 1 a 100%. Deixe em branco para não acompanhar.", campo);
        }
    }

    private static void Reais(decimal? valor, string campo, string nome)
    {
        if (valor is { } x && (x <= 0m || x > ValorMaximo))
        {
            throw new RegraVioladaException($"{nome} é um valor maior que zero. Deixe em branco para não acompanhar.", campo);
        }
    }
}
