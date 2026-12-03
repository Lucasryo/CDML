using CDML.Web.Design;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v108: a grafia das listas de escolha. Maiúsculas viram grafia normal; "da/de/do/dos/e" ficam em minúsculas; Doppler e as
/// siglas ficam como são; o que já foi escrito com maiúsculas e minúsculas não muda. Nomes inventados.
/// </summary>
public class GrafiaNaTelaTests
{
    [Theory]
    [InlineData("PACIENTE DOS EXEMPLOS", "Paciente dos Exemplos")]
    [InlineData("paciente da silva e souza", "Paciente da Silva e Souza")]
    [InlineData("ANA-LUÍSA DE TESTE", "Ana-Luísa de Teste")]
    [InlineData("Paciente de Exemplo", "Paciente de Exemplo")]
    [InlineData("Paciente McExemplo", "Paciente McExemplo")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Nome_em_caixa_unica_vira_nome_proprio_e_o_resto_fica(string? entrada, string esperado) =>
        GrafiaNaTela.Nome(entrada).Should().Be(esperado);

    [Theory]
    [InlineData("ULTRASSONOGRAFIA DA TIREOIDE COM DOPPLER", "Ultrassonografia da tireoide com Doppler")]
    [InlineData("USG DE ABDOME TOTAL", "USG de abdome total")]
    [InlineData("LAUDO PARA O INSS", "Laudo para o INSS")]
    [InlineData("Ultrassonografia de rins", "Ultrassonografia de rins")]
    public void Frase_em_maiusculas_vira_frase_e_mantem_siglas(string entrada, string esperado) =>
        GrafiaNaTela.Frase(entrada).Should().Be(esperado);

    [Fact]
    public void Tres_modelos_com_a_mesma_primeira_palavra_viram_um_grupo()
    {
        var linhas = GrafiaNaTela.Agrupar(["ULTRASSONOGRAFIA DE PRÓSTATA", "ULTRASSONOGRAFIA DA TIREOIDE COM DOPPLER", "ULTRASSONOGRAFIA DOS RINS E VIAS URINÁRIAS", "ATESTADO SIMPLES"]);

        linhas.Should().Equal(
            ("Ultrassonografia", "Próstata"),
            ("Ultrassonografia", "Tireoide com Doppler"),
            ("Ultrassonografia", "Rins e vias urinárias"),
            ((string?)null, "Atestado simples"));
    }

    [Fact]
    public void Com_menos_de_tres_nao_agrupa() =>
        GrafiaNaTela.Agrupar(["ULTRASSONOGRAFIA DE PRÓSTATA", "ULTRASSONOGRAFIA DE MAMAS"])
            .Should().OnlyContain(l => l.Grupo == null);
}
