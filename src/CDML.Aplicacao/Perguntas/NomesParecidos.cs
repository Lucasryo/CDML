namespace CDML.Aplicacao.Perguntas;

/// <summary>
/// O nome digitado contra a lista curta de nomes (os profissionais): sem acento, sem o tratamento ("Dra."), cada palavra digitada
/// tem de começar uma palavra do nome ou diferir dela em uma letra ("livia" acha "Lívia"; "lvia" e "livya" também). Quem casa
/// com todas as palavras exatas vem sozinho; senão, todos os que casam (a tela pergunta qual).
/// </summary>
public static class NomesParecidos
{
    private static readonly HashSet<string> Tratamentos = new(StringComparer.Ordinal) { "dr", "dra", "doutor", "doutora", "fga", "fgo", "psi", "de", "da", "do", "dos", "das" };

    public static List<T> Achar<T>(IEnumerable<T> itens, Func<T, string> nome, string digitado)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(nome);
        var pedidas = Palavras(digitado);
        if (pedidas.Count == 0) return [];
        var comNota = itens.Select(i => (Item: i, Nota: Nota(Palavras(nome(i)), pedidas))).Where(x => x.Nota > 0).ToList();
        if (comNota.Count == 0) return [];
        var melhor = comNota.Max(x => x.Nota);
        return comNota.Where(x => x.Nota == melhor).Select(x => x.Item).ToList();
    }

    /// <summary>3: todas as palavras iguais; 2: todas começam uma palavra do nome; 1: alguma só casa por uma letra de diferença; 0: não casa.</summary>
    private static int Nota(List<string> doNome, List<string> pedidas)
    {
        var nota = 3;
        foreach (var p in pedidas)
        {
            if (doNome.Contains(p)) continue;
            if (doNome.Any(n => n.StartsWith(p, StringComparison.Ordinal))) nota = Math.Min(nota, 2);
            else if (p.Length >= 4 && doNome.Any(n => UmaLetra(n, p))) nota = 1;
            else return 0;
        }

        return nota;
    }

    private static List<string> Palavras(string texto) =>
        InterpretadorDePerguntas.Limpar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !Tratamentos.Contains(p)).ToList();

    /// <summary>Uma letra trocada, a mais ou a menos.</summary>
    private static bool UmaLetra(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        var (i, j, erros) = (0, 0, 0);
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++erros > 1) return false;
            if (a.Length > b.Length) i++;
            else if (b.Length > a.Length) j++;
            else { i++; j++; }
        }

        return erros + (a.Length - i) + (b.Length - j) <= 1;
    }
}
