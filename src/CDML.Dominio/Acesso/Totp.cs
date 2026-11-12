using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CDML.Dominio.Acesso;

/// <summary>
/// Código de uso único por tempo (RFC 6238 sobre a RFC 4226): HMAC-SHA1, 6 algarismos, passo de
/// 30 s, o padrão que todo aplicativo autenticador entende (Google, Microsoft, Authy, 1Password).
/// Aceita o passo anterior e o seguinte (relógio do celular adiantado ou atrasado até 30 s) e
/// nunca o mesmo passo duas vezes.
/// </summary>
public static class Totp
{
    public const int Algarismos = 6;
    public const int SegundosPorPasso = 30;
    public const int TamanhoDoSegredo = 20;

    public static byte[] NovoSegredo() => RandomNumberGenerator.GetBytes(TamanhoDoSegredo);

    public static long Passo(DateTimeOffset quando) => quando.ToUnixTimeSeconds() / SegundosPorPasso;

    public static string Codigo(ReadOnlySpan<byte> segredo, long passo)
    {
        Span<byte> contador = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(contador, passo);
        Span<byte> hmac = stackalloc byte[20];
#pragma warning disable CA5350 // SHA1 aqui é o HMAC da RFC 6238, exigido pelos aplicativos; não é hash de senha.
        HMACSHA1.HashData(segredo, contador, hmac);
#pragma warning restore CA5350
        var deslocamento = hmac[^1] & 0x0F;
        var numero = (BinaryPrimitives.ReadInt32BigEndian(hmac[deslocamento..]) & 0x7FFFFFFF) % 1_000_000;
        return numero.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Confere o código. Devolve o passo aceito, ou nulo. <paramref name="ultimoPassoAceito"/>
    /// impede repetir um código já usado (ou um anterior a ele).
    /// </summary>
    public static long? Conferir(ReadOnlySpan<byte> segredo, string? digitado, DateTimeOffset agora, long ultimoPassoAceito)
    {
        var codigo = SoAlgarismos(digitado);
        if (codigo.Length != Algarismos)
        {
            return null;
        }

        var atual = Passo(agora);
        for (var desvio = -1; desvio <= 1; desvio++)
        {
            var passo = atual + desvio;
            if (passo <= ultimoPassoAceito)
            {
                continue;
            }

            var esperado = Codigo(segredo, passo);
            if (CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.ASCII.GetBytes(esperado), System.Text.Encoding.ASCII.GetBytes(codigo)))
            {
                return passo;
            }
        }

        return null;
    }

    /// <summary>O endereço que o QR leva ao aplicativo: otpauth://totp/Emissor:conta?secret=…</summary>
    public static string EnderecoParaAplicativo(string emissor, string conta, ReadOnlySpan<byte> segredo)
    {
        var rotulo = Uri.EscapeDataString(emissor) + ":" + Uri.EscapeDataString(conta);
        return $"otpauth://totp/{rotulo}?secret={Base32.Codificar(segredo)}&issuer={Uri.EscapeDataString(emissor)}" +
               $"&algorithm=SHA1&digits={Algarismos}&period={SegundosPorPasso}";
    }

    /// <summary>Tira espaço, hífen e o que mais a pessoa digitar entre os números ("418 236").</summary>
    public static string SoAlgarismos(string? texto) =>
        texto is null ? string.Empty : new string(texto.Where(char.IsAsciiDigit).ToArray());
}

/// <summary>Base32 (RFC 4648, sem preenchimento): o formato do segredo que os aplicativos aceitam digitado.</summary>
public static class Base32
{
    private const string Alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Codificar(ReadOnlySpan<byte> dados)
    {
        var saida = new System.Text.StringBuilder((dados.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in dados)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                saida.Append(Alfabeto[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            saida.Append(Alfabeto[(buffer << (5 - bits)) & 31]);
        }

        return saida.ToString();
    }

    public static byte[] Decodificar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var limpo = texto.Replace(" ", string.Empty, StringComparison.Ordinal).TrimEnd('=').ToUpperInvariant();
        var saida = new List<byte>(limpo.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in limpo)
        {
            var valor = Alfabeto.IndexOf(c, StringComparison.Ordinal);
            if (valor < 0)
            {
                throw new FormatException("O texto não está em Base32.");
            }

            buffer = (buffer << 5) | valor;
            bits += 5;
            if (bits >= 8)
            {
                saida.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. saida];
    }
}
