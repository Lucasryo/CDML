using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Dominio.Consultorio;

/// <summary>O texto com os marcadores trocados e os rótulos dos campos que a ficha não tem ("CPF", "Endereço").</summary>
public sealed record TextoPreenchido(string Texto, IReadOnlyList<string> Faltando);

/// <summary>
/// Os marcadores dos documentos profissionais (dono, 26/11/2026): {nome}, {idade}, {cpf}, {nascimento}, {sexo}, {endereço},
/// {convênio}, {data}, {data do atendimento}, {cid}, {dias}, {exames} e {profissional} (quem ASSINA). Uma regra só, para a prévia
/// e para a emissão. Maiúsculas, acentos e espaços não importam ({Endereco} = {endereço}). O que a ficha não tem vira
/// "[falta CPF]" (a prévia destaca; quem emite decide). CID, dias e exames que não se aplicam somem: sem a autorização do
/// paciente o CID nunca aparece, nem como "falta". Marcador desconhecido fica como está.
/// </summary>
public static partial class MarcadoresDoDocumento
{
    public const string Nome = "nome";
    public const string Idade = "idade";
    public const string Cpf = "cpf";
    public const string Nascimento = "nascimento";
    public const string Sexo = "sexo";
    // Uma grafia só, a do menu "Inserir campo" e a do CampoDaFicha (achado do Qualidade, 26/11: "endereco" × "endereço").
    // Quem compara marcadores usa Chave(), que tira acento e maiúscula.
    public const string Endereco = "endereço";
    public const string Convenio = "convênio";
    public const string Data = "data";
    public const string DataDoAtendimento = "data do atendimento";
    public const string Cid = "cid";
    public const string Dias = "dias";
    public const string Exames = "exames";
    public const string Profissional = "profissional";

    /// <summary>A lista oficial, na ordem do menu "Inserir campo": o marcador (sem chaves) e o rótulo da tela.</summary>
    public static IReadOnlyList<(string Marcador, string Rotulo)> Todos { get; } =
    [
        (Nome, "Nome"), (Idade, "Idade"), (Cpf, "CPF"), (Nascimento, "Nascimento"), (Sexo, "Sexo"), (Endereco, "Endereço"),
        (Convenio, "Convênio e carteirinha"), (Data, "Data de hoje"), (DataDoAtendimento, "Data do atendimento"), (Cid, "CID"),
        (Dias, "Dias de afastamento"), (Exames, "Exames"), (Profissional, "Profissional"),
    ];

    /// <summary>Os que somem quando não há valor (não se aplicam ao tipo, ou o CID sem autorização).</summary>
    private static readonly HashSet<string> SomemSemValor = new(StringComparer.Ordinal) { Cid, Dias, Exames, DataDoAtendimento };

    /// <summary>Os nomes antigos e os sinônimos, já sem acento.</summary>
    private static readonly Dictionary<string, string> Sinonimos = new(StringComparer.Ordinal)
    {
        ["paciente"] = Nome,
        ["convenio e carteirinha"] = Convenio,
        ["carteirinha"] = Convenio,
        ["data de hoje"] = Data,
        ["dias de afastamento"] = Dias,
    };

    /// <summary>
    /// Troca cada {marcador} pelo valor de <paramref name="valores"/> (chaves como as constantes desta classe; acento indiferente).
    /// </summary>
    public static TextoPreenchido Preencher(string? texto, IReadOnlyDictionary<string, string?> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        if (string.IsNullOrEmpty(texto) || !texto.Contains('{', StringComparison.Ordinal))
        {
            return new TextoPreenchido(texto ?? string.Empty, []);
        }

        var normalizados = valores.ToDictionary(kv => Chave(kv.Key), kv => kv.Value, StringComparer.Ordinal);
        var faltando = new List<string>();
        var saida = Marcador().Replace(texto, m =>
        {
            var chave = Chave(m.Groups[1].Value);
            if (!EhConhecido(chave))
            {
                return m.Value;
            }

            if (normalizados.TryGetValue(chave, out var valor) && !string.IsNullOrWhiteSpace(valor))
            {
                return valor.Trim();
            }

            if (SomemSemValor.Contains(chave))
            {
                return string.Empty;
            }

            var rotulo = Rotulo(chave);
            if (!faltando.Contains(rotulo, StringComparer.Ordinal))
            {
                faltando.Add(rotulo);
            }

            return $"[falta {rotulo}]";
        });

        return new TextoPreenchido(saida, faltando);
    }

    /// <summary>O marcador como chave: minúsculas, sem acento, espaços simples; sinônimos resolvidos.</summary>
    public static string Chave(string marcador)
    {
        ArgumentNullException.ThrowIfNull(marcador);
        var semAcento = new StringBuilder(marcador.Length);
        foreach (var c in marcador.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                semAcento.Append(c);
            }
        }

        var chave = string.Join(' ', semAcento.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return Sinonimos.TryGetValue(chave, out var s) ? s : chave;
    }

    private static bool EhConhecido(string chave) => Todos.Any(t => Chave(t.Marcador) == chave);

    private static string Rotulo(string chave) => Todos.First(t => Chave(t.Marcador) == chave).Rotulo;

    [GeneratedRegex(@"\{([^{}\r\n]{1,40})\}")]
    private static partial Regex Marcador();
}
