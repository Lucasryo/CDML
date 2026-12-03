using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>v107: a imagem da assinatura é PNG ou JPG pelos primeiros bytes (não pelo nome), até 1 MB, nunca vazia.</summary>
public class ImagemDaAssinaturaTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0];
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 0];

    [Fact]
    public void Png_e_jpg_de_verdade_passam_com_o_tipo_certo()
    {
        ImagemDaAssinatura.Conferir(Png, Png.Length).Should().Be("image/png");
        ImagemDaAssinatura.Conferir(Jpg, Jpg.Length).Should().Be("image/jpeg");
        ImagemDaAssinatura.Conferir(Png, ImagemDaAssinatura.TamanhoMaximo).Should().Be("image/png", "1 MB exato ainda cabe");
    }

    [Theory]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, 6, "PNG ou JPG")]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 }, 4, "PNG ou JPG")]
    [InlineData(new byte[] { 0x89, 0x50 }, 2, "PNG ou JPG")]
    [InlineData(new byte[0], 0, "vazio")]
    public void Outro_formato_ou_vazio_e_recusado_no_campo(byte[] inicio, long tamanho, string frase)
    {
        var recusa = () => ImagemDaAssinatura.Conferir(inicio, tamanho);
        recusa.Should().Throw<RegraVioladaException>().Where(e => e.Message.Contains(frase) && e.Campo == "assinatura");
    }

    [Fact]
    public void Acima_de_1_MB_e_recusado_mesmo_sendo_png()
    {
        var recusa = () => ImagemDaAssinatura.Conferir(Png, ImagemDaAssinatura.TamanhoMaximo + 1);
        recusa.Should().Throw<RegraVioladaException>().WithMessage("*1 MB*");
    }
}
