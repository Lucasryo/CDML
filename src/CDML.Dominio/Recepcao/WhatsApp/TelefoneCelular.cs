namespace CDML.Dominio.Recepcao;

/// <summary>
/// O celular brasileiro que o WhatsApp alcança: DDD (dois algarismos de 1 a 9, como os DDD de verdade) e nove algarismos
/// começando por 9. Fixo, número curto ou DDD inventado não é celular: o sistema não manda nada e a tela diz por quê.
/// O número vai à Meta no formato internacional com o "+" (a documentação da Cloud API recomenda o código do país: sem ele,
/// a Meta acrescenta o do número da clínica).
/// </summary>
public static class TelefoneCelular
{
    /// <summary>Só os algarismos, com o 55 do Brasil na frente ("5511987654321"); nulo quando não é celular.</summary>
    public static string? Normalizar(string? telefone)
    {
        if (string.IsNullOrWhiteSpace(telefone))
        {
            return null;
        }

        var d = new string(telefone.Where(char.IsAsciiDigit).ToArray());
        if (d.Length == 13 && d.StartsWith("55", StringComparison.Ordinal))
        {
            d = d[2..];
        }
        else if (d.Length == 12 && d[0] == '0')
        {
            d = d[1..];
        }

        if (d.Length != 11 || d[0] == '0' || d[1] == '0' || d[2] != '9')
        {
            return null;
        }

        return "55" + d;
    }

    public static bool EhCelular(string? telefone) => Normalizar(telefone) is not null;

    /// <summary>Para a trilha e a tela: "+55 (11) 9****-4321". Nunca o número inteiro fora do cadastro.</summary>
    public static string Mascarar(string? numero)
    {
        var d = new string((numero ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (d.Length == 13 && d.StartsWith("55", StringComparison.Ordinal))
        {
            return $"+55 ({d[2..4]}) {d[4]}****-{d[^4..]}";
        }

        return d.Length >= 4 ? $"***{d[^4..]}" : "***";
    }
}
