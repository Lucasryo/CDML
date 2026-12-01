using System.Text.RegularExpressions;

namespace CDML.Web.Telas.Configuracao;

/// <summary>
/// Regra do dono (v91): nunca chave de modelo na tela. O texto de um modelo do WhatsApp aparece sempre preenchido com um exemplo
/// fictício ("Olá, Maria! Seu horário na Clínica Exemplo com Dra. Ana…"); as chaves ({{primeiro_nome}}) só existem na definição que
/// vai para a Meta (o botão "Copiar para a Meta" leva o texto original, sem mostrá-lo). Uma variável que o exemplo não conhece vira "…".
/// </summary>
public static partial class ExemploDeModelo
{
    public static readonly IReadOnlyDictionary<string, string> Valores = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["primeiro_nome"] = "Maria",
        ["clinica"] = "Clínica Exemplo",
        ["profissional"] = "Dra. Ana",
        ["data"] = "terça-feira, 01/12",
        ["hora"] = "09:30",
        ["endereco"] = "Rua Exemplo, 100, Centro",
        ["atendimento"] = "consulta",
    };

    /// <summary>O nome que a pessoa lê para cada variável (no lugar da chave).</summary>
    public static string Rotulo(string variavel) => variavel switch
    {
        "primeiro_nome" => "Primeiro nome",
        "clinica" => "Clínica",
        "profissional" => "Profissional",
        "data" => "Data",
        "hora" => "Hora",
        "endereco" => "Endereço da clínica",
        "atendimento" => "Consulta ou retorno",
        _ => variavel.Replace('_', ' '),
    };

    public static string Preencher(string? corpo) =>
        string.IsNullOrEmpty(corpo) ? string.Empty : Chave().Replace(corpo, m => Valores.TryGetValue(m.Groups[1].Value, out var v) ? v : "…");

    [GeneratedRegex(@"\{\{\s*(\w+)\s*\}\}")]
    private static partial Regex Chave();
}
