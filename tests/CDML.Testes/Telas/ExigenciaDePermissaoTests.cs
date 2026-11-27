using CDML.Web.Entrada.Sessao;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Telas;

/// <summary>A exigência de permissão da tela: "|" separa as alternativas; "&amp;" exige todas (rodada v84: a Recepção que anexa).</summary>
public sealed class ExigenciaDePermissaoTests
{
    [Theory]
    [InlineData("A", "A", true)]
    [InlineData("A|B", "B", true)]
    [InlineData("A&B", "A", false)]
    [InlineData("A&B", "A,B", true)]
    [InlineData("A&B|C", "C", true)]
    [InlineData("A&B|C", "B", false)]
    public void Atende_alguma_alternativa_com_todas_as_suas_permissoes(string exigencia, string temCsv, bool esperado)
    {
        var tem = temCsv.Split(',').ToHashSet(StringComparer.Ordinal);
        ExigePermissaoAttribute.Atende(exigencia, tem.Contains).Should().Be(esperado);
    }
}
