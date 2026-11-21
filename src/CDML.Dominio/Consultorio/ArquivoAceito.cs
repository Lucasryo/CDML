namespace CDML.Dominio.Consultorio;

/// <summary>
/// O arquivo que a ficha aceita como anexo clínico: PDF, JPG ou PNG, pela extensão E pelos primeiros bytes (pentest 20/11:
/// o tipo que o navegador declara não vale, porque quem envia escolhe). O tipo de conteúdo gravado é o que vem daqui, nunca o
/// declarado. Um lugar só: o serviço do consultório confere antes de guardar.
/// </summary>
public static class ArquivoAceito
{
    /// <summary>Quantos bytes do começo do arquivo bastam para conferir a assinatura dos três formatos.</summary>
    public const int BytesDoInicio = 8;

    public const string FraseDoFormato = "Formato não aceito. Anexe PDF, JPG ou PNG.";

    public const string FraseDoConteudo = "O conteúdo do arquivo não é de PDF, JPG ou PNG, mesmo com essa extensão. Anexe o arquivo original.";

    private static readonly byte[] Pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF];

    /// <summary>O tipo de conteúdo pela extensão aceita; nulo quando a extensão não é aceita.</summary>
    public static string? TipoDeConteudo(string? nomeOriginal) =>
        Path.GetExtension(nomeOriginal ?? string.Empty).ToUpperInvariant() switch
        {
            ".PDF" => "application/pdf",
            ".JPG" or ".JPEG" => "image/jpeg",
            ".PNG" => "image/png",
            _ => null,
        };

    /// <summary>A frase da recusa, ou nulo quando a extensão é aceita e os primeiros bytes são do mesmo formato.</summary>
    public static string? Recusa(string? nomeOriginal, ReadOnlySpan<byte> inicio)
    {
        var tipo = TipoDeConteudo(nomeOriginal);
        if (tipo is null)
        {
            return FraseDoFormato;
        }

        var assinatura = tipo switch
        {
            "application/pdf" => Pdf,
            "image/png" => Png,
            _ => Jpg,
        };
        return inicio.StartsWith(assinatura) ? null : FraseDoConteudo;
    }
}
