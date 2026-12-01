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
    [InlineData("Dra. Alice Fictícia (Clínica geral)", "AF")]
    [InlineData("Bruno (Cardiologia)", "BR")]
    [InlineData("Dr. Caio Bittencourt (Ortopedia e Traumatologia)", "CB")]
    [InlineData("Paciente 123 Silva", "PS")]
    [InlineData("Dra. Diana (Ginecologia", "DI")]
    public void Iniciais_pulam_o_titulo_antes_do_nome(string nome, string esperado)
    {
        TitulosDoPopout.Iniciais(nome).Should().Be(esperado);
    }

    [Theory]
    [InlineData("Bruno (Cardiologia)")]
    [InlineData("Cora (Dermatologia)")]
    [InlineData("Dra. Diana Fictícia (Ginecologia)")]
    [InlineData("(sem nome)")]
    [InlineData("Paciente 2026")]
    public void Iniciais_nunca_tem_parentese_nem_numero(string nome) =>
        TitulosDoPopout.Iniciais(nome).Should().MatchRegex(@"^(\p{L}{1,2}|\?)$", "prova negativa do \"B(\" dos Repasses");
}
