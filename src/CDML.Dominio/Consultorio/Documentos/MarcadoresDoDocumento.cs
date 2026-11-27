using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Dominio.Consultorio;

/// <summary>O texto com os dados do paciente já escritos e, À PARTE, os rótulos dos campos que a ficha não tem ("CPF", "Endereço").</summary>
public sealed record TextoPreenchido(string Texto, IReadOnlyList<string> Faltando);

/// <summary>
/// As chaves antigas dos modelos ({nome}, {cpf}, {paciente}...). Regra do dono (27/11/2026): NENHUMA chave em lugar nenhum. Os dados
/// do paciente saem no cabeçalho da folha; o médico escreve texto puro. Modelo antigo: na emissão, cada chave é trocada pelo dado
/// real do paciente escolhido (<see cref="Preencher"/>); fora de um paciente e ao gravar, a chave some (<see cref="SemChaves"/>).
/// O que falta some do texto e vai só para a lista <see cref="TextoPreenchido.Faltando"/>, nunca "[falta X]". Chave desconhecida
/// é texto do autor e fica como está.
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
        (Nome, "Nome do paciente"), (Idade, "Idade"), (Cpf, "CPF"), (Nascimento, "Data de nascimento"), (Sexo, "Sexo"), (Endereco, "Endereço"),
        (Convenio, "Convênio e carteirinha"), (Data, "Data de hoje"), (DataDoAtendimento, "Data do atendimento"), (Cid, "CID"),
        (Dias, "Dias de afastamento"), (Exames, "Exames"), (Profissional, "Profissional"),
    ];

    /// <summary>Os que somem quando não há valor (não se aplicam ao tipo, ou o CID sem autorização).</summary>
    private static readonly HashSet<string> SomemSemValor = new(StringComparer.Ordinal) { Cid, Dias, Exames, DataDoAtendimento };

    /// <summary>Os nomes antigos e os sinônimos, já sem acento.</summary>
    private static readonly Dictionary<string, string> Sinonimos = new(StringComparer.Ordinal)
    {
        ["paciente"] = Nome,
        ["nome do paciente"] = Nome,
        ["data de nascimento"] = Nascimento,
        ["convenio e carteirinha"] = Convenio,
        ["carteirinha"] = Convenio,
        ["data de hoje"] = Data,
        ["dias de afastamento"] = Dias,
    };

    /// <summary>
    /// Escreve os dados no lugar de cada chave conhecida. O que não tem valor SOME do texto (com o espaço antes dele) e, se é dado
    /// da ficha, entra em <see cref="TextoPreenchido.Faltando"/>. O texto devolvido nunca tem chave conhecida nem "[falta".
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
        var saida = MarcadorComEspaco().Replace(texto, m =>
        {
            var chave = Chave(m.Groups[2].Value);
            if (!EhConhecido(chave))
            {
                return m.Value;
            }

            if (normalizados.TryGetValue(chave, out var valor) && !string.IsNullOrWhiteSpace(valor))
            {
                return m.Groups[1].Value + valor.Trim();
            }

            if (!SomemSemValor.Contains(chave))
            {
                var rotulo = Rotulo(chave);
                if (!faltando.Contains(rotulo, StringComparer.Ordinal))
                {
                    faltando.Add(rotulo);
                }
            }

            return string.Empty;
        });

        return new TextoPreenchido(saida, faltando);
    }

    /// <summary>
    /// O texto sem nenhuma chave conhecida (dono, 27/11/2026: "retire as chaves"): para o modelo lido fora de um paciente e para
    /// gravar o modelo (a chave não volta a ser gravada). Chave desconhecida é texto do autor e fica.
    /// </summary>
    public static string SemChaves(string? texto) => Preencher(texto, new Dictionary<string, string?>(StringComparer.Ordinal)).Texto;

    /// <summary>A chave na grafia oficial (a da lista <see cref="Todos"/>).</summary>
    public static string Canonico(string marcador)
    {
        var chave = Chave(marcador);
        return Todos.FirstOrDefault(t => Chave(t.Marcador) == chave).Marcador ?? chave;
    }

    /// <summary>O nome humano do dado ("Nome do paciente"), ou o próprio texto se não é um dado conhecido.</summary>
    public static string RotuloDe(string marcador)
    {
        var chave = Chave(marcador);
        return EhConhecido(chave) ? Rotulo(chave) : marcador;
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

    [GeneratedRegex(@"( ?)\{([^{}\r\n]{1,40})\}")]
    private static partial Regex MarcadorComEspaco();
}
