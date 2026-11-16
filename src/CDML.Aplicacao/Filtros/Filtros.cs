using System.Globalization;

namespace CDML.Aplicacao.Filtros;

// O filtro é da consulta, não da tela (decisão em docs/decisoes/filtros.md). Aqui mora o que todo filtro do sistema usa: a
// escolha de vários valores (vazia = todos), o convênio com o "particular", o período com os atalhos ("últimos 7 dias") e a
// busca de texto sem diferença de acento nem de maiúscula. Cada consulta tem o seu filtro tipado (FiltroDaAgenda,
// FiltroDePacientes…) feito destas peças, e devolve a lista já filtrada com a contagem que a tela mostra ("12 de 33").

/// <summary>
/// A lista que a consulta devolve com o filtro aplicado. <paramref name="Encontrados"/>: quantos passam no filtro (pode ser
/// maior que <paramref name="Itens"/> quando a consulta corta no limite ou pagina). <paramref name="Total"/>: quantos há sem
/// filtro nenhum, para a tela dizer "12 de 33".
/// </summary>
public sealed record ListaFiltrada<T>(IReadOnlyList<T> Itens, int Encontrados, int Total)
{
    /// <summary>O filtro escondeu alguma coisa.</summary>
    public bool Filtrou => Encontrados != Total;
}

public static class ListaFiltrada
{
    /// <summary>Filtra em memória o que a consulta já leu (listas do dia, de poucas dezenas): a regra do filtro é a mesma.</summary>
    public static ListaFiltrada<T> De<T>(IReadOnlyCollection<T> todos, Func<T, bool> aceita)
    {
        ArgumentNullException.ThrowIfNull(todos);
        ArgumentNullException.ThrowIfNull(aceita);
        var itens = todos.Where(aceita).ToList();
        return new ListaFiltrada<T>(itens, itens.Count, todos.Count);
    }

    /// <summary>Sem filtro: tudo, e a contagem igual.</summary>
    public static ListaFiltrada<T> Tudo<T>(IReadOnlyList<T> todos)
    {
        ArgumentNullException.ThrowIfNull(todos);
        return new ListaFiltrada<T>(todos, todos.Count, todos.Count);
    }
}

/// <summary>A escolha de vários valores num filtro: nada escolhido aceita tudo.</summary>
public static class Escolha
{
    public static bool Aceita<T>(IReadOnlyCollection<T>? escolhidos, T valor) => escolhidos is null || escolhidos.Count == 0 || escolhidos.Contains(valor);

    /// <summary>Aceita quando ao menos um dos valores do item foi escolhido.</summary>
    public static bool AceitaAlgum<T>(IReadOnlyCollection<T>? escolhidos, IEnumerable<T> valores) =>
        escolhidos is null || escolhidos.Count == 0 || valores.Any(escolhidos.Contains);
}

/// <summary>
/// O convênio num filtro: os convênios escolhidos e, à parte, o particular (convênio nulo). Nada escolhido aceita tudo; só o
/// particular aceita só quem não tem convênio.
/// </summary>
public sealed record EscolhaDeConvenio(IReadOnlyCollection<Guid> Convenios, bool Particular)
{
    public static EscolhaDeConvenio Todos { get; } = new([], false);

    public bool Ativa => Convenios.Count > 0 || Particular;

    public bool Aceita(Guid? convenioId) => !Ativa || (convenioId is null ? Particular : Convenios.Contains(convenioId.Value));
}

/// <summary>
/// Um período de datas, com as duas pontas incluídas; ponta nula não limita. Os atalhos ("7d", "mes"…) viram datas aqui, a
/// partir de hoje na clínica: a tela só escreve a palavra no endereço.
/// </summary>
public sealed record IntervaloDeDatas(DateOnly? De, DateOnly? Ate)
{
    public static IntervaloDeDatas Sempre { get; } = new(null, null);

    public bool Ativo => De is not null || Ate is not null;

    public bool Contem(DateOnly data) => (De is null || data >= De) && (Ate is null || data <= Ate);

    public bool Contem(DateOnly? data) => !Ativo || (data is { } d && Contem(d));

    /// <summary>
    /// Os atalhos de período dos filtros. Para trás: "hoje", "7d" (hoje e os 6 dias antes), "30d", "90d", "mes" (o mês corrente),
    /// "mes-passado", "180d+" (há mais de 180 dias). Para a frente: "amanha", "prox7" (hoje e os 6 dias seguintes), "atrasados"
    /// (até ontem). Um período escrito ("2026-11-01..2026-11-15", uma ponta pode faltar) também vale. Desconhecido: nulo.
    /// </summary>
    public static IntervaloDeDatas? DoAtalho(string? atalho, DateOnly hoje)
    {
        var a = (atalho ?? string.Empty).Trim().ToLowerInvariant();
        var inicioDoMes = new DateOnly(hoje.Year, hoje.Month, 1);
        switch (a)
        {
            case "hoje": return new(hoje, hoje);
            case "amanha": return new(hoje.AddDays(1), hoje.AddDays(1));
            case "7d": return new(hoje.AddDays(-6), hoje);
            case "30d": return new(hoje.AddDays(-29), hoje);
            case "90d": return new(hoje.AddDays(-89), hoje);
            case "mes": return new(inicioDoMes, inicioDoMes.AddMonths(1).AddDays(-1));
            case "mes-passado": return new(inicioDoMes.AddMonths(-1), inicioDoMes.AddDays(-1));
            case "180d+": return new(null, hoje.AddDays(-181));
            case "prox7": return new(hoje, hoje.AddDays(6));
            case "atrasados": return new(null, hoje.AddDays(-1));
        }

        var partes = a.Split("..");
        if (partes.Length != 2)
        {
            return null;
        }

        DateOnly? Ler(string s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var de = Ler(partes[0]);
        var ate = Ler(partes[1]);
        if ((partes[0].Length > 0 && de is null) || (partes[1].Length > 0 && ate is null) || (de is null && ate is null) || (de > ate))
        {
            return null;
        }

        return new(de, ate);
    }
}

/// <summary>A busca de texto dos filtros: parte do texto, sem diferença de maiúscula nem de acento ("joao" acha "João").</summary>
public static class TextoDaBusca
{
    private static readonly CompareInfo Comparacao = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    /// <summary>O termo limpo; nulo quando não há o que buscar.</summary>
    public static string? Termo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>Sem termo, aceita tudo; com termo, aceita se algum dos campos o contém.</summary>
    public static bool Contem(string? termo, params string?[] campos)
    {
        var t = Termo(termo);
        return t is null || campos.Any(c => c is not null && Comparacao.IndexOf(c, t, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }
}
