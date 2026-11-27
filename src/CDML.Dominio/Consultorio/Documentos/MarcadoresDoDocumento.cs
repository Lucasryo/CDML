using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Dominio.Consultorio;

/// <summary>O texto com os dados do paciente já escritos e, À PARTE, os rótulos dos campos que a ficha não tem ("CPF", "Endereço").</summary>
public sealed record TextoPreenchido(string Texto, IReadOnlyList<string> Faltando);

/// <summary>
/// Um pedaço de um modelo de texto (Meus modelos): texto puro, ou um dado da ficha mostrado como etiqueta com nome humano
/// ("Nome do paciente"). A pessoa nunca vê nem digita a chave; ela é só o jeito de guardar.
/// </summary>
public sealed record PedacoDoModelo(string? Texto, string? Campo, string? Rotulo)
{
    public bool EhCampo => Campo is not null;

    public static PedacoDoModelo DeTexto(string texto) => new(texto, null, null);

    public static PedacoDoModelo DoCampo(string campo) => new(null, MarcadoresDoDocumento.Canonico(campo), MarcadoresDoDocumento.RotuloDe(campo));
}

/// <summary>
/// Os dados da ficha nos documentos profissionais. Regra do dono (27/11/2026, "simplifica"): NENHUMA chave aparece em tela
/// nenhuma. Na emissão, o texto do modelo chega com os DADOS escritos; o que a ficha não tem some do texto e vai só para a lista
/// <see cref="TextoPreenchido.Faltando"/> (a tela avisa ao lado: "Falta o CPF na ficha · Completar"), nunca "[falta X]". Nos
/// modelos, cada dado é uma etiqueta com nome humano (<see cref="PedacoDoModelo"/>); por dentro, guarda-se a chave {nome},
/// {cpf}... Modelo antigo ({paciente}, {Endereco}, {data de hoje}) é convertido na leitura (<see cref="EmPedacos"/>). CID sem a
/// autorização do paciente nunca aparece. Chave desconhecida é texto do autor e fica como está.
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

    /// <summary>O modelo guardado em pedaços (texto e etiquetas), com as chaves antigas convertidas. Para o editor de Meus modelos.</summary>
    public static IReadOnlyList<PedacoDoModelo> EmPedacos(string? texto)
    {
        var pedacos = new List<PedacoDoModelo>();
        if (string.IsNullOrEmpty(texto))
        {
            return pedacos;
        }

        var resto = 0;
        foreach (Match m in Marcador().Matches(texto))
        {
            var chave = Chave(m.Groups[1].Value);
            if (!EhConhecido(chave))
            {
                continue;
            }

            if (m.Index > resto)
            {
                pedacos.Add(PedacoDoModelo.DeTexto(texto[resto..m.Index]));
            }

            pedacos.Add(PedacoDoModelo.DoCampo(chave));
            resto = m.Index + m.Length;
        }

        if (resto < texto.Length)
        {
            pedacos.Add(PedacoDoModelo.DeTexto(texto[resto..]));
        }

        return pedacos;
    }

    /// <summary>Os pedaços de volta ao texto guardado (cada etiqueta vira a sua chave). Chave desconhecida é recusada.</summary>
    public static string DePedacos(IEnumerable<PedacoDoModelo> pedacos)
    {
        ArgumentNullException.ThrowIfNull(pedacos);
        var sb = new StringBuilder();
        foreach (var p in pedacos)
        {
            if (p.Campo is { } campo)
            {
                var chave = Chave(campo);
                if (!EhConhecido(chave))
                {
                    throw new ArgumentException($"Dado da ficha desconhecido: {campo}.", nameof(pedacos));
                }

                sb.Append('{').Append(Canonico(chave)).Append('}');
            }
            else
            {
                sb.Append(p.Texto);
            }
        }

        return sb.ToString();
    }

    /// <summary>Um modelo antigo com as chaves na forma de hoje ({paciente} → {nome}, {Endereco} → {endereço}).</summary>
    public static string Normalizar(string? texto) => DePedacos(EmPedacos(texto));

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
