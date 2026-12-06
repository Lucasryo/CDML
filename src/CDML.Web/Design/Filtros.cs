using Microsoft.AspNetCore.Components;

namespace CDML.Web.Design;

/// <summary>Como o filtro se escolhe: uma lista de opções (uma ou várias) ou uma marca de ligar e desligar ("Só encaixes").</summary>
public enum TipoDeFiltro
{
    Lista = 0,
    Marca = 1,
}

/// <summary>
/// Um filtro da <see cref="BarraDeFiltros"/>: a palavra do endereço (<paramref name="Chave"/>, "profissional"), o rótulo que a
/// pessoa lê, as opções (valor e rótulo) e se aceita vários valores. <paramref name="Principal"/>: fica na linha da barra; os
/// outros moram em "Mais filtros". Uma marca não tem opções: ligada, o valor é <see cref="EstadoDosFiltros.Sim"/>.
/// </summary>
public sealed record DefinicaoDeFiltro(string Chave, string Rotulo, IReadOnlyList<Opcao> Opcoes, bool Varios = true, bool Principal = false,
    TipoDeFiltro Tipo = TipoDeFiltro.Lista)
{
    /// <summary>A marca de ligar e desligar ("Só encaixes"): sem opções, um valor só.</summary>
    public static DefinicaoDeFiltro Marca(string chave, string rotulo, bool principal = false) => new(chave, rotulo, [], false, principal, TipoDeFiltro.Marca);

    /// <summary>O rótulo da opção (o valor, se a opção sumiu da lista: um profissional desativado continua legível no chip).</summary>
    public string RotuloDe(string valor) => Tipo == TipoDeFiltro.Marca ? Rotulo : Opcoes.FirstOrDefault(o => o.Valor == valor)?.Rotulo ?? valor;
}

/// <summary>
/// O que a pessoa escolheu nos filtros de uma tela: a busca de texto e, por filtro, os valores. Imutável (cada mudança é um
/// estado novo) e com o endereço como memória: <see cref="DoEndereco"/> lê "?profissional=a,b#busca=ana" (a busca no fragmento,
/// que não vai ao servidor: <see cref="BuscaNoEndereco"/>) e
/// <see cref="NoEndereco"/> escreve de volta, para o Voltar e o link copiado abrirem a lista do mesmo jeito. Só tradução: o que
/// cada valor quer dizer é do filtro tipado da camada de aplicação.
/// </summary>
public sealed class EstadoDosFiltros
{
    /// <summary>A chave da busca de texto no endereço.</summary>
    public const string ChaveDaBusca = "busca";

    /// <summary>A página da lista no endereço (?pagina=2, da TabelaExtrato): filtrar a tira.</summary>
    public const string ChaveDaPagina = "pagina";

    /// <summary>O valor de uma marca ligada.</summary>
    public const string Sim = "sim";

    private readonly Dictionary<string, IReadOnlyList<string>> _valores;

    public EstadoDosFiltros(string? busca = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? valores = null)
    {
        Busca = string.IsNullOrWhiteSpace(busca) ? string.Empty : busca;
        _valores = (valores ?? new Dictionary<string, IReadOnlyList<string>>())
            .Where(p => p.Value.Count > 0)
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
    }

    public static EstadoDosFiltros Nenhum { get; } = new();

    public string Busca { get; }

    /// <summary>Os filtros com valor (a busca fora).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Valores => _valores;

    /// <summary>Quantos valores estão escolhidos (a busca conta um).</summary>
    public int Quantos => _valores.Sum(p => p.Value.Count) + (Busca.Length > 0 ? 1 : 0);

    public bool Vazio => Quantos == 0;

    public IReadOnlyList<string> De(string chave) => _valores.TryGetValue(chave, out var v) ? v : [];

    public string? Um(string chave) => De(chave) is [var v, ..] ? v : null;

    public bool Ligada(string chave) => Um(chave) == Sim;

    /// <summary>Os valores que são Guid (o resto é ignorado: endereço velho ou digitado à mão não quebra a tela).</summary>
    public IReadOnlyList<Guid> Guids(string chave) => De(chave).Select(v => Guid.TryParse(v, out var g) ? g : (Guid?)null).OfType<Guid>().ToList();

    /// <summary>Os valores que são nomes do enum (sem diferença de maiúscula); o resto é ignorado.</summary>
    public IReadOnlyList<T> Enums<T>(string chave)
        where T : struct, Enum =>
        De(chave).Select(v => Enum.TryParse<T>(v, true, out var e) && Enum.IsDefined(e) ? e : (T?)null).OfType<T>().ToList();

    public T? Enum1<T>(string chave)
        where T : struct, Enum => Enums<T>(chave) is [var e, ..] ? e : null;

    public EstadoDosFiltros ComBusca(string? busca) => new(busca, _valores);

    public EstadoDosFiltros Com(string chave, IEnumerable<string> valores)
    {
        var novo = new Dictionary<string, IReadOnlyList<string>>(_valores, StringComparer.Ordinal) { [chave] = valores.Distinct(StringComparer.Ordinal).ToList() };
        return new(Busca, novo);
    }

    public EstadoDosFiltros Com(string chave, string? valor) => valor is null or "" ? Sem(chave) : Com(chave, [valor]);

    public EstadoDosFiltros Sem(string chave) => new(Busca, _valores.Where(p => p.Key != chave).ToDictionary(p => p.Key, p => p.Value));

    /// <summary>
    /// Só os filtros que estas definições conhecem (a busca fica): ao trocar de aba ou de visão, o que a nova não mostra sai,
    /// para nenhum filtro valer escondido, sem chip.
    /// </summary>
    public EstadoDosFiltros ApenasDe(IEnumerable<DefinicaoDeFiltro> definicoes)
    {
        ArgumentNullException.ThrowIfNull(definicoes);
        var chaves = definicoes.Select(d => d.Chave).ToHashSet(StringComparer.Ordinal);
        return new(Busca, _valores.Where(p => chaves.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value));
    }

    public EstadoDosFiltros SemValor(string chave, string valor) => Com(chave, De(chave).Where(v => v != valor));

    public EstadoDosFiltros Alternar(string chave, string valor) => De(chave).Contains(valor) ? SemValor(chave, valor) : Com(chave, De(chave).Append(valor));

    /// <summary>
    /// Lê do endereço só as chaves das definições (e a busca): os outros parâmetros (o dia, a aba, a ação) são da tela. Vários
    /// valores vão separados por vírgula; valor fora das opções da lista é ignorado quando a lista é conhecida.
    /// </summary>
    public static EstadoDosFiltros DoEndereco(string uri, IEnumerable<DefinicaoDeFiltro> definicoes, bool comBusca = true)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(definicoes);
        var consulta = Parametros(uri);
        var valores = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var d in definicoes)
        {
            if (!consulta.TryGetValue(d.Chave, out var bruto) || string.IsNullOrWhiteSpace(bruto)) continue;
            var lidos = bruto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => d.Tipo == TipoDeFiltro.Marca ? v == Sim : d.Opcoes.Count == 0 || d.Opcoes.Any(o => o.Valor == v))
                .Distinct(StringComparer.Ordinal).ToList();
            if (!d.Varios && lidos.Count > 1) lidos = [lidos[0]];
            if (lidos.Count > 0) valores[d.Chave] = lidos;
        }

        return new(comBusca ? BuscaNoEndereco.Ler(uri) : null, valores);
    }

    /// <summary>
    /// O endereço com os filtros: as chaves das definições (e a busca) são reescritas; as outras ficam como estavam. Filtro sem
    /// valor sai do endereço.
    /// </summary>
    public string NoEndereco(NavigationManager nav, IEnumerable<DefinicaoDeFiltro> definicoes, bool comBusca = true)
    {
        ArgumentNullException.ThrowIfNull(nav);
        ArgumentNullException.ThrowIfNull(definicoes);
        var parametros = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var d in definicoes) parametros[d.Chave] = De(d.Chave) is { Count: > 0 } v ? string.Join(',', v) : null;
        // Outro filtro é outra visão: a lista volta à página 1, e a página sai do endereço (docs/design-system/listas.md).
        parametros[ChaveDaPagina] = null;
        // A busca vai no fragmento (v114, LGPD); sem a busca nesta barra, o fragmento de agora fica como está.
        return BuscaNoEndereco.NoEndereco(nav, parametros, comBusca ? Busca : BuscaNoEndereco.Ler(nav.Uri));
    }

    private static Dictionary<string, string> Parametros(string uri)
    {
        var resultado = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = uri.IndexOf('?', StringComparison.Ordinal);
        if (i < 0) return resultado;
        var consulta = uri[(i + 1)..];
        var cerquilha = consulta.IndexOf('#', StringComparison.Ordinal);
        if (cerquilha >= 0) consulta = consulta[..cerquilha];
        foreach (var par in consulta.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var igual = par.IndexOf('=', StringComparison.Ordinal);
            var chave = Uri.UnescapeDataString((igual < 0 ? par : par[..igual]).Replace('+', ' '));
            var valor = igual < 0 ? string.Empty : Uri.UnescapeDataString(par[(igual + 1)..].Replace('+', ' '));
            resultado[chave] = valor;
        }

        return resultado;
    }

    public override string ToString() =>
        string.Join("; ", _valores.Select(p => $"{p.Key}={string.Join(',', p.Value)}").Append(Busca.Length > 0 ? $"busca={Busca}" : string.Empty).Where(s => s.Length > 0));
}
