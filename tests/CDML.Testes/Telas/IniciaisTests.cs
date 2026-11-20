using CDML.Web.Design;
using FluentAssertions;

namespace CDML.Testes.Telas;

public class IniciaisTests
{
    [Theory]
    [InlineData("Dr. Rafael Moura", "RM")]
    [InlineData("Dra. Lívia Moraes", "LM")]
    [InlineData("Fga. Marina Albuquerque Sampaio", "MS")]
    [InlineData("Psic. Rafael Queiroz", "RQ")]
    [InlineData("Téc. Sílvia Arantes Prado", "SP")]
    [InlineData("Ana Souza da Silva", "AS")]
    [InlineData("Unimed", "UN")]
    [InlineData("Dr.", "?")]
    [InlineData("Zé", "Z")]
    [InlineData("Zé Ninguém", "ZN")]
    [InlineData("Élcio Ávila", "ÉÁ")]
    [InlineData("Íris", "ÍR")]
    public void Iniciais_pulam_o_titulo_antes_do_nome(string nome, string esperado)
    {
        TitulosDoPopout.Iniciais(nome).Should().Be(esperado);
    }
}
