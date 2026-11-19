using System.Text.RegularExpressions;
using CDML.Aplicacao.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>R6 (Bot Recepção, 19/11): a busca pelo nome acha com ou sem acento, em qualquer caixa.</summary>
public class BuscaSemAcentoTests
{
    [Theory]
    [InlineData("Joao", "João Fictício", true)]
    [InlineData("antonio", "ANTÔNIO FICTÍCIO", true)]
    [InlineData("João", "Joao Fictício", true)]
    [InlineData("conceicao", "Maria da Conceição", true)]
    [InlineData("nuñez", "Ana Nunez", true)]
    [InlineData("Joaozinho", "João Fictício", false)]
    [InlineData("a.b", "aXb", false)]
    public void Padrao_acha_com_ou_sem_acento(string digitado, string nome, bool acha) =>
        Regex.IsMatch(nome, BuscaSemAcento.Padrao(digitado), RegexOptions.IgnoreCase).Should().Be(acha);

    [Fact]
    public void Sem_acento_tira_o_acento_e_baixa_a_caixa() => BuscaSemAcento.SemAcento("Antônio Ção").Should().Be("antonio cao");
}
