using QRCoder;

namespace CDML.Web.Entrada.Componentes;

/// <summary>O código QR do aplicativo autenticador, em SVG gerado no servidor (nada vai a serviço de fora).</summary>
public static class Qr
{
    public static string Svg(string conteudo, string rotulo = "Código QR para o aplicativo autenticador")
    {
        using var gerador = new QRCodeGenerator();
        using var dados = gerador.CreateQrCode(conteudo, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(dados).GetGraphic(4, "#000000", "#ffffff", true, SvgQRCode.SizingMode.ViewBoxAttribute);
        // A classe "qr" (design system) dá o tamanho; o rótulo diz ao leitor de tela o que é.
        return svg.Replace("<svg ", $"<svg class=\"qr\" role=\"img\" aria-label=\"{System.Net.WebUtility.HtmlEncode(rotulo)}\" ", StringComparison.Ordinal);
    }
}
