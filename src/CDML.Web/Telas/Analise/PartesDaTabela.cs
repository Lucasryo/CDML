using CDML.Aplicacao.Analise.Relatorios;

namespace CDML.Web.Telas.Analise;

/// <summary>
/// Tabela larga do RDO com "Dia: …" e "Acumulado: …" lado a lado (a produção por profissional, 9 colunas) vira duas tabelas, Dia e
/// Acumulado, cada uma com a 1ª coluna e as suas (Chefe, 26/11/2026: o nome quebrava em 3 linhas na folha e a tabela rolava de lado
/// em 1024). Só tradução de tela: as mesmas células, na mesma ordem. Tabela de outro formato passa inteira.
/// </summary>
public static class PartesDaTabela
{
    private const string Dia = "Dia: ", Acumulado = "Acumulado: ";

    public static IReadOnlyList<TabelaDoRelatorio> Dividir(TabelaDoRelatorio tabela)
    {
        ArgumentNullException.ThrowIfNull(tabela);
        if (tabela.Colunas.Count < 3) return [tabela];
        var resto = Enumerable.Range(1, tabela.Colunas.Count - 1).ToList();
        var doDia = resto.Where(i => tabela.Colunas[i].Rotulo.StartsWith(Dia, StringComparison.Ordinal)).ToList();
        var doAcumulado = resto.Where(i => tabela.Colunas[i].Rotulo.StartsWith(Acumulado, StringComparison.Ordinal)).ToList();
        if (doDia.Count == 0 || doAcumulado.Count == 0 || doDia.Count + doAcumulado.Count != resto.Count) return [tabela];
        return [Parte(tabela, "Dia", Dia, doDia), Parte(tabela, "Acumulado", Acumulado, doAcumulado)];
    }

    private static TabelaDoRelatorio Parte(TabelaDoRelatorio t, string nome, string prefixo, List<int> indices)
    {
        var colunas = new List<int> { 0 };
        colunas.AddRange(indices);
        IReadOnlyList<object?> Cortar(IReadOnlyList<object?> linha) => colunas.Select(i => linha[i]).ToList();
        var titulo = $"{t.Titulo} · {nome}";
        var rotulos = colunas.Select(i => i == 0 ? t.Colunas[0] : t.Colunas[i] with { Rotulo = Maiuscula(t.Colunas[i].Rotulo[prefixo.Length..]) }).ToList();
        return new TabelaDoRelatorio(titulo, rotulos, t.Linhas.Select(Cortar).ToList(), t.Total is { } tot ? Cortar(tot) : null, t.Vazio);
    }

    private static string Maiuscula(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Design.Formato.PtBr) + s[1..];
}
