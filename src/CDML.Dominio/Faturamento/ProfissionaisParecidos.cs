using System.Globalization;
using System.Text;

namespace CDML.Dominio.Faturamento;

/// <summary>O quanto dois cadastros de profissional se parecem.</summary>
public enum SemelhancaDeProfissional
{
    Nenhuma = 0,

    /// <summary>O nome ou o número no conselho batem: pode ser a mesma pessoa cadastrada duas vezes.</summary>
    Parecido = 1,

    /// <summary>O mesmo conselho, o mesmo número e a mesma UF: é a mesma pessoa.</summary>
    MesmoRegistro = 2,
}

/// <summary>
/// v111 (dono, 04/12/2026): a regra que diz se dois cadastros de profissional são, provavelmente, a mesma pessoa. O caso que a
/// pediu: o cadastro novo, criado junto com o login, ficou ao lado do antigo importado, e o médico entrou sem os pacientes dele.
/// Um lugar só: o guia, o serviço que recusa o registro repetido e o aviso da Equipe usam esta regra.
/// </summary>
public static class ProfissionaisParecidos
{
    private static readonly HashSet<string> Titulos = new(StringComparer.Ordinal)
    {
        "dr", "dra", "doutor", "doutora", "prof", "profa", "psic", "fga", "fgo", "enf", "tec", "ft", "nutr", "sr", "sra",
    };

    private static readonly HashSet<string> Ligacoes = new(StringComparer.Ordinal) { "de", "da", "do", "das", "dos", "e" };

    /// <summary>As palavras do nome, sem acento, sem caixa, sem título ("Dra.") e sem "de/da/do".</summary>
    public static IReadOnlyList<string> PalavrasDoNome(string? nome)
    {
        var decomposto = (nome ?? string.Empty).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !Titulos.Contains(p) && !Ligacoes.Contains(p)).ToList();
    }

    /// <summary>
    /// O mesmo nome, com e sem os nomes do meio: o primeiro nome igual e todas as palavras do nome mais curto dentro do mais longo
    /// ("Ana Souza" e "Ana Maria de Souza"). Um nome só de uma palavra não basta para parecer.
    /// </summary>
    public static bool NomesParecidos(string? a, string? b)
    {
        var pa = PalavrasDoNome(a);
        var pb = PalavrasDoNome(b);
        if (pa.Count < 2 || pb.Count < 2 || pa[0] != pb[0])
        {
            return false;
        }

        var (curto, longo) = pa.Count <= pb.Count ? (pa, pb) : (pb, pa);
        return curto.All(longo.Contains);
    }

    /// <summary>Só os números do registro, sem zeros à esquerda ("52.12345-6" vira "52123456").</summary>
    public static string DigitosDoRegistro(string? numero) => new string((numero ?? string.Empty).Where(char.IsAsciiDigit).ToArray()).TrimStart('0');

    /// <summary>
    /// O mesmo número no conselho, comparando só os números e ignorando o prefixo de dois números da UF que alguns conselhos põem na
    /// frente ("52 12345" e "12345"). O que veio de outro sistema sem número ("A INF …") nunca é igual a nada.
    /// </summary>
    public static bool MesmoNumero(string? a, string? b)
    {
        if (SemNumero(a) || SemNumero(b))
        {
            return false;
        }

        var da = DigitosDoRegistro(a);
        var db = DigitosDoRegistro(b);
        if (da.Length == 0 || db.Length == 0)
        {
            return false;
        }

        if (da == db)
        {
            return true;
        }

        var (curto, longo) = da.Length <= db.Length ? (da, db) : (db, da);
        return curto.Length >= 4 && longo.Length == curto.Length + 2 && longo.EndsWith(curto, StringComparison.Ordinal);
    }

    private static bool SemNumero(string? numero) => (numero ?? string.Empty).TrimStart().StartsWith("A INF", StringComparison.OrdinalIgnoreCase);

    /// <summary>Compara o que foi digitado (o que estiver em branco não conta) com um cadastro.</summary>
    public static SemelhancaDeProfissional Comparar(string? nome, string? conselho, string? numero, string? uf, ProfissionalDaClinica cadastro)
    {
        ArgumentNullException.ThrowIfNull(cadastro);
        return Comparar(nome, conselho, numero, uf, cadastro.Nome, cadastro.Conselho, cadastro.NumeroNoConselho, cadastro.UfDoConselho);
    }

    public static SemelhancaDeProfissional Comparar(string? nome, string? conselho, string? numero, string? uf,
        string? nomeDoCadastro, string? conselhoDoCadastro, string? numeroDoCadastro, string? ufDoCadastro)
    {
        var mesmoNumero = MesmoNumero(numero, numeroDoCadastro);
        var mesmoConselho = string.Equals((conselho ?? string.Empty).Trim(), conselhoDoCadastro, StringComparison.OrdinalIgnoreCase);
        var mesmaUf = string.Equals((uf ?? string.Empty).Trim(), ufDoCadastro, StringComparison.OrdinalIgnoreCase);
        if (mesmoNumero && mesmoConselho && mesmaUf)
        {
            return SemelhancaDeProfissional.MesmoRegistro;
        }

        // O mesmo número em outra UF, no mesmo conselho, parece (a UF digitada errada é o engano comum); em outro conselho, não.
        return mesmoNumero && mesmoConselho || NomesParecidos(nome, nomeDoCadastro) ? SemelhancaDeProfissional.Parecido : SemelhancaDeProfissional.Nenhuma;
    }
}
