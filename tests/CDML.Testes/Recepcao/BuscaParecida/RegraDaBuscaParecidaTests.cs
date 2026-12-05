using CDML.Aplicacao.Recepcao.BuscaParecida;
using FluentAssertions;

namespace CDML.Testes.Recepcao.BuscaParecida;

/// <summary>v113: a regra pura da busca que perdoa erro de digitação (o que entra na comparação) e a conta em memória da prévia.</summary>
public class RegraDaBuscaParecidaTests
{
    [Theory]
    [InlineData("Kátia Souza", "catia sousa")]
    [InlineData("Wagner Yasmin", "vagner iasmin")]
    [InlineData("JOÃO Antônio", "joao antonio")]
    public void O_nome_e_comparado_sem_acento_em_minusculas_e_com_as_letras_que_soam_igual_trocadas(string nome, string esperado) =>
        RegraDaBuscaParecida.Normalizar(nome).Should().Be(esperado);

    [Theory]
    [InlineData("catia sousa", "catia sousa")]
    [InlineData("Maria de Fátima", "maria fatima")]
    [InlineData("ana", "")] // sem palavra de 4 letras: o trecho exato já acha
    [InlineData("lu da", "")]
    [InlineData("123.456.789-09", "")]
    [InlineData("katia 1990", "")] // com número é CPF, telefone, data ou carteirinha
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Entram_na_comparacao_so_as_palavras_de_letras_e_so_quando_ha_uma_de_quatro(string? termo, string esperadas) =>
        string.Join(' ', RegraDaBuscaParecida.Palavras(termo)).Should().Be(esperadas);

    [Theory]
    [InlineData("catia sousa", "Kátia Regina Souza", true)]
    [InlineData("gonsalves", "Bento Gonçalves Exemplo", true)]
    [InlineData("olivera", "Ana Oliveira Exemplo", true)]
    [InlineData("catia sousa", "Kátia Oliveira", false)] // toda palavra tem de se parecer com alguma do nome
    [InlineData("pereira", "Ana Oliveira Exemplo", false)]
    public void Em_memoria_cada_palavra_tem_de_se_parecer_com_uma_palavra_do_nome(string termo, string nome, bool parece) =>
        (BuscaParecidaEmMemoria.Nota(RegraDaBuscaParecida.Palavras(termo), nome) > 0).Should().Be(parece);
}
