using System.Text.RegularExpressions;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Telas.Consultorio.Documentos;

/// <summary>
/// O texto dos modelos de documento sem chave à vista (dono, 27/11/2026: "esse negócio aí de {nome}, {cpf} … não vai dar certo!
/// Simplifica."). Nenhuma chave {xxx} aparece em tela nenhuma:
/// - na emissão, o modelo chega JÁ escrito com os dados do paciente (<see cref="ParaOPaciente"/>): o que a ficha não tem some do
///   texto e vai para a lista à parte ("Falta o CPF na ficha · Completar");
/// - em Meus modelos, a pessoa vê e insere ETIQUETAS com nome humano ("[Nome do paciente]"); a gravação guarda as chaves de sempre
///   (<see cref="ParaGuardar"/>) e a leitura as devolve como etiquetas (<see cref="ParaEditar"/>), também as antigas ({paciente}).
/// A regra do preenchimento é a do domínio (<see cref="MarcadoresDoDocumento.Preencher"/>); aqui só a tradução para a tela.
/// </summary>
public static class TextoDoModelo
{
    /// <summary>As etiquetas de Meus modelos, na ordem do menu: o nome humano e a chave guardada.</summary>
    public static IReadOnlyList<(string Chave, string Etiqueta)> Etiquetas { get; } =
    [
        ("nome", "Nome do paciente"), ("idade", "Idade"), ("cpf", "CPF"), ("nascimento", "Data de nascimento"), ("sexo", "Sexo"),
        ("endereco", "Endereço"), ("convenio", "Convênio e carteirinha"), ("data", "Data de hoje"),
        ("data do atendimento", "Data do atendimento"), ("profissional", "Profissional"),
    ];

    /// <summary>Chaves antigas e grafias que valem pela mesma etiqueta.</summary>
    private static readonly Dictionary<string, string> Sinonimos = new(StringComparer.Ordinal)
    {
        ["paciente"] = "nome", ["endereço"] = "endereco", ["convênio"] = "convenio",
    };

    private static readonly Regex Chave = new(@"\{([^{}\r\n]{1,40})\}", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex Etiqueta = new(@"\[([^\[\]\r\n]{1,40})\]", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex Falta = new(@"\[falta [^\]]*\]", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200));
    private static readonly Regex EspacoAntesDePontuacao = new(@"[ \t]+([,.;:)])", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex Espacos = new(@"[ \t]{2,}", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex VirgulasSeguidas = new(@",(\s*,)+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>O texto pronto para a pessoa ler e editar: o modelo com os dados do paciente, e à parte os rótulos do que falta.</summary>
    public sealed record Preenchido(string Texto, IReadOnlyList<string> Faltando);

    /// <summary>
    /// O modelo escrito para o paciente: cada chave vira o dado da ficha (a regra do domínio); a que a ficha não tem sai do texto
    /// e vai para <see cref="Preenchido.Faltando"/>; chave desconhecida também sai. O resultado nunca tem "{" de chave nem "[falta".
    /// </summary>
    public static Preenchido ParaOPaciente(string? modelo, IReadOnlyDictionary<string, string?> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        var feito = MarcadoresDoDocumento.Preencher(ParaGuardar(modelo ?? string.Empty), valores);
        return new Preenchido(Limpar(feito.Texto), feito.Faltando);
    }

    /// <summary>
    /// Para mostrar um texto que pode ter vindo com chave ou "[falta X]" (documento antigo, rascunho): tira os dois, sem mexer no
    /// resto. A folha e a prévia passam por aqui: nunca mostram chave.
    /// </summary>
    public static string Limpar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        var t = Falta.Replace(texto, string.Empty);
        t = Chave.Replace(t, string.Empty);
        t = VirgulasSeguidas.Replace(t, ",");
        t = EspacoAntesDePontuacao.Replace(t, "$1");
        t = Espacos.Replace(t, " ");
        return string.Join('\n', t.Split('\n').Select(l => l.TrimEnd()));
    }

    /// <summary>Meus modelos, ao abrir: {nome} → [Nome do paciente]. Chave sem etiqueta conhecida fica como está, para não perder texto.</summary>
    public static string ParaEditar(string? guardado) =>
        Chave.Replace(guardado ?? string.Empty, m => EtiquetaDa(m.Groups[1].Value) is { } e ? $"[{e}]" : m.Value);

    /// <summary>Meus modelos, ao gravar: [Nome do paciente] → {nome}. Colchete que não é etiqueta é texto do médico e fica.</summary>
    public static string ParaGuardar(string? editado) =>
        Etiqueta.Replace(editado ?? string.Empty, m => ChaveDa(m.Groups[1].Value) is { } c ? "{" + c + "}" : m.Value);

    /// <summary>A etiqueta humana de uma chave ({paciente} e {endereço} também valem).</summary>
    public static string? EtiquetaDa(string chave)
    {
        var k = Normalizar(chave);
        k = Sinonimos.TryGetValue(k, out var s) ? s : k;
        return Etiquetas.FirstOrDefault(e => Normalizar(e.Chave) == k).Etiqueta;
    }

    private static string? ChaveDa(string etiqueta)
    {
        var k = Normalizar(etiqueta);
        return Etiquetas.FirstOrDefault(e => Normalizar(e.Etiqueta) == k).Chave;
    }

    private static string Normalizar(string s) => TextoDaFolha.Normalizar(s);
}
