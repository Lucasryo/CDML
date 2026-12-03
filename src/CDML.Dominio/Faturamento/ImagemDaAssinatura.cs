using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

/// <summary>
/// v107 (dono, 03/12/2026): o que a imagem da assinatura precisa ser: PNG ou JPG de verdade (conferido pelos primeiros bytes, não
/// pelo nome), até 1 MB. Fundo branco ou transparente é orientação da tela; o conteúdo do desenho não se confere.
/// </summary>
public static class ImagemDaAssinatura
{
    public const long TamanhoMaximo = 1024 * 1024;

    public const string Aviso = "Assinatura em imagem não substitui assinatura digital (ICP-Brasil).";

    /// <summary>O tipo do arquivo (image/png ou image/jpeg) pelos primeiros bytes. Recusa com a frase do campo.</summary>
    public static string Conferir(ReadOnlySpan<byte> inicio, long tamanho)
    {
        if (tamanho <= 0)
        {
            throw new RegraVioladaException("O arquivo está vazio: escolha a imagem da assinatura.", "assinatura");
        }

        if (tamanho > TamanhoMaximo)
        {
            throw new RegraVioladaException("A imagem passa de 1 MB: recorte só a assinatura ou salve em PNG menor.", "assinatura");
        }

        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (inicio.StartsWith(png))
        {
            return "image/png";
        }

        if (inicio.Length >= 3 && inicio[0] == 0xFF && inicio[1] == 0xD8 && inicio[2] == 0xFF)
        {
            return "image/jpeg";
        }

        throw new RegraVioladaException("Envie a assinatura em PNG ou JPG.", "assinatura");
    }
}
