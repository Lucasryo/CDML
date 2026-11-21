using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>A regra única do anexo clínico (pentest 20/11): PDF, JPG ou PNG, pela extensão e pelos primeiros bytes.</summary>
public class ArquivoAceitoTests
{
    [Theory]
    [InlineData("exame.pdf", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "application/pdf")]
    [InlineData("foto.PNG", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData("foto.jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE1 }, "image/jpeg")]
    public void Aceita_o_formato_certo_e_diz_o_tipo_pelo_arquivo(string nome, byte[] inicio, string tipo)
    {
        ArquivoAceito.Recusa(nome, inicio).Should().BeNull();
        ArquivoAceito.TipoDeConteudo(nome).Should().Be(tipo);
    }

    [Theory]
    [InlineData("pagina.html")]
    [InlineData("imagem.svg")]
    [InlineData("programa.exe")]
    [InlineData("sem-extensao")]
    [InlineData(null)]
    public void Recusa_extensao_fora_da_lista(string? nome) =>
        ArquivoAceito.Recusa(nome, "%PDF-"u8).Should().Be(ArquivoAceito.FraseDoFormato);

    [Theory]
    [InlineData("exame.pdf", "<html>")]
    [InlineData("foto.png", "%PDF-1.4")]
    [InlineData("foto.jpg", "")]
    public void Recusa_bytes_que_nao_batem_com_a_extensao(string nome, string inicio) =>
        ArquivoAceito.Recusa(nome, System.Text.Encoding.ASCII.GetBytes(inicio)).Should().Be(ArquivoAceito.FraseDoConteudo);
}
