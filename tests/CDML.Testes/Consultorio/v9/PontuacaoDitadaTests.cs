using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio.V9;

/// <summary>O ditado por voz: a pontuação falada vira sinal, com maiúscula depois de ponto e de nova linha.</summary>
public class PontuacaoDitadaTests
{
    [Theory]
    [InlineData("paciente refere dor vírgula febre ponto final nega tosse ponto", null, "Paciente refere dor, febre. Nega tosse.")]
    [InlineData("febre ponto nova linha tosse", null, "Febre.\nTosse")]
    [InlineData("nova linha exame físico dois pontos normal", "Queixa: cefaleia.", "\nExame físico: normal")]
    [InlineData("há dois dias", "Febre", " há dois dias")]
    [InlineData("pressão estável ponto final", "Febre ", "pressão estável.")]
    [InlineData("hipertensão ponto e vírgula diabetes", null, "Hipertensão; diabetes")]
    [InlineData("dor ponto de interrogação", null, "Dor?")]
    [InlineData("apontou dor no ponto exato", null, "Apontou dor no ponto exato")]
    [InlineData("abre parênteses à direita fecha parênteses", "Dor no joelho ", "(à direita)")]
    [InlineData("novo parágrafo conduta dois pontos repouso", "Evolução estável.", "\n\nConduta: repouso")]
    [InlineData("   ", null, "")]
    public void Converte_a_pontuacao_falada(string ditado, string? antes, string esperado) =>
        PontuacaoDitada.Converter(ditado, antes).Should().Be(esperado);
}
