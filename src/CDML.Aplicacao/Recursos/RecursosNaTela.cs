using System.Globalization;
using System.Text;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recursos;

/// <summary>
/// v111 (dono, 03/12/2026: "melhorar o feature flag"): o que a tela Configuração › Recursos diz, num lugar só e sem tela para
/// testar: a busca (nome, descrição e onde fica; sem acento, sem maiúscula) e o aviso de desligar (quantas pessoas usam agora e
/// o que desliga junto). Sempre o nome do recurso, nunca a chave.
/// </summary>
public static class RecursosNaTela
{
    public static IReadOnlyList<RecursoNaLista> Buscar(IReadOnlyList<RecursoNaLista> recursos, string? texto)
    {
        ArgumentNullException.ThrowIfNull(recursos);
        var palavras = Simples(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palavras.Length == 0) return recursos;
        return recursos.Where(r =>
        {
            var onde = Simples($"{r.Nome} {r.Descricao} {r.Onde} {r.Area}");
            return palavras.All(p => onde.Contains(p, StringComparison.Ordinal));
        }).ToList();
    }

    /// <summary>O nome do recurso de que este depende (nulo: não depende de nenhum).</summary>
    public static string? DependeDe(string chave) =>
        CatalogoDeRecursos.Achar(chave)?.DependeDe is { } pai ? CatalogoDeRecursos.Achar(pai)?.Nome : null;

    /// <summary>Os nomes dos recursos que desligam junto com este.</summary>
    public static IReadOnlyList<string> DesligamJunto(string chave) => CatalogoDeRecursos.DependentesDe(chave).Select(d => d.Nome).ToList();

    /// <summary>O texto da confirmação de desligar: quem usa agora, o que vai junto e que dá para voltar.</summary>
    public static string AvisoDeDesligar(RecursoNaLista recurso)
    {
        ArgumentNullException.ThrowIfNull(recurso);
        var frases = new List<string>();
        if (recurso.LigadoPara > 0)
        {
            frases.Add(recurso.LigadoPara == 1 ? "1 pessoa usa agora." : $"{recurso.LigadoPara.ToString(CultureInfo.GetCultureInfo("pt-BR"))} pessoas usam agora.");
        }

        var junto = DesligamJunto(recurso.Chave);
        if (junto.Count > 0) frases.Add($"Desliga junto: {string.Join(", ", junto)}.");
        frases.Add("Some do menu e da tela na hora, para quem esta regra alcança. Dá para ligar de novo aqui.");
        return string.Join(" ", frases);
    }

    private static string Simples(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString().Normalize(NormalizationForm.FormC).Trim();
    }
}
