namespace CDML.Web.Design;

/// <summary>
/// Uma opção do pop-out de escolha (<c>CampoEscolha</c>): o valor que a tela devolve, o rótulo que a pessoa lê e o que ajuda
/// a decidir sem abrir outra tela. Com <see cref="Motivo"/>, a opção aparece apagada e diz por que não pode ser escolhida.
/// </summary>
/// <param name="Valor">O valor devolvido à tela.</param>
/// <param name="Rotulo">O nome da opção ("Dra. Ana Souza", "09:30", "Pix").</param>
/// <param name="Apoio">A linha de baixo, em cinza ("Clínica geral · 3 horários livres hoje").</param>
/// <param name="Selo">Um selo curto à direita ("Hoje", "30 min").</param>
/// <param name="Grupo">O título do grupo em que a opção aparece ("Manhã", "Tarde"). Opções sem grupo vêm primeiro.</param>
/// <param name="Motivo">Preenchido, a opção fica fora da escolha e a frase diz por quê ("Sem a chave PIX da clínica").</param>
public sealed record OpcaoDeEscolha(string Valor, string Rotulo, string? Apoio = null, string? Selo = null, string? Grupo = null, string? Motivo = null)
{
    public bool Disponivel => Motivo is null;

    /// <summary>A opção simples (<see cref="Opcao"/>) como opção de escolha, para trocar uma <c>CampoSelecao</c> sem refazer a lista.</summary>
    public static OpcaoDeEscolha De(Opcao o) => new(o.Valor, o.Rotulo);
}

/// <summary>A busca do pop-out de escolha: sem acento, sem caixa, no rótulo e no apoio. Fica fora da tela para ter teste.</summary>
public static class BuscaDeEscolha
{
    /// <summary>A partir de quantas opções a busca aparece sozinha (com menos, a lista inteira cabe à vista).</summary>
    public const int BuscaAPartirDe = 8;

    public static IReadOnlyList<OpcaoDeEscolha> Filtrar(IEnumerable<OpcaoDeEscolha> opcoes, string? termo)
    {
        var t = Normalizar(termo);
        var lista = opcoes.ToList();
        if (t.Length == 0) return lista;
        var partes = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return lista.Where(o =>
        {
            var texto = Normalizar($"{o.Rotulo} {o.Apoio} {o.Grupo}");
            return partes.All(p => texto.Contains(p, StringComparison.Ordinal)
                || (Siglas.TryGetValue(p, out var nomes) && nomes.Any(n => texto.Contains(n, StringComparison.Ordinal))));
        }).ToList();
    }

    /// <summary>
    /// v95 (dono: "Nada com DIU" no Agendar): a recepção digita a sigla do dia a dia, e o cadastro pode ter o nome por extenso.
    /// A sigla acha também o nome (sem acento, como o <see cref="Normalizar"/>); o nome com a sigla continua achado por ela.
    /// </summary>
    private static readonly Dictionary<string, string[]> Siglas = new(StringComparer.Ordinal)
    {
        ["usg"] = ["ultrass"],
        ["us"] = ["ultrass"],
        ["ecg"] = ["eletrocardiograma"],
        ["eeg"] = ["eletroencefalograma"],
        ["eco"] = ["ecocardiograma"],
        ["diu"] = ["dispositivo intrauterino"],
        ["rx"] = ["raio x", "raio-x", "radiografia"],
        ["tc"] = ["tomografia"],
        ["rm"] = ["ressonancia"],
        ["mmg"] = ["mamografia"],
        ["pccu"] = ["preventivo", "papanicolau"],
    };

    /// <summary>As opções na ordem em que aparecem: as sem grupo primeiro, depois cada grupo na ordem em que surgiu.</summary>
    public static IReadOnlyList<OpcaoDeEscolha> EmOrdemDeGrupo(IEnumerable<OpcaoDeEscolha> opcoes)
    {
        var lista = opcoes.ToList();
        var grupos = lista.Where(o => o.Grupo is not null).Select(o => o.Grupo!).Distinct().ToList();
        return [.. lista.Where(o => o.Grupo is null), .. grupos.SelectMany(g => lista.Where(o => o.Grupo == g))];
    }

    public static string Normalizar(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var d = s.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
    }
}
