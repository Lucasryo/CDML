using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>Pacote de sessões (dono, 25/11/2026): "sessão 3 de 10" na chegada e o aviso de pacote acabando ou vencendo.</summary>
public class PacoteAcabandoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 25);

    [Theory]
    [InlineData(3, 2, false)]
    [InlineData(2, 2, true)]
    [InlineData(1, 2, true)]
    [InlineData(3, 3, true)]
    public void Acabando_quando_restam_ate_o_limiar(int restantes, int limiar, bool acabando)
    {
        PacoteDoPaciente.Aviso(restantes, Hoje.AddDays(90), Hoje, limiar).Acabando.Should().Be(acabando);
        PacoteDoPaciente.Aviso(restantes, Hoje.AddDays(90), Hoje, limiar).Vencendo.Should().BeFalse("vence em 90 dias");
    }

    [Fact]
    public void Vencendo_em_ate_7_dias_com_sessao_e_nunca_depois_de_vencido()
    {
        PacoteDoPaciente.Aviso(5, Hoje.AddDays(7), Hoje, 2).Vencendo.Should().BeTrue();
        PacoteDoPaciente.Aviso(5, Hoje.AddDays(8), Hoje, 2).Vencendo.Should().BeFalse();
        PacoteDoPaciente.Aviso(0, Hoje.AddDays(3), Hoje, 2).Vencendo.Should().BeFalse("sem sessão não há o que vencer");
        PacoteDoPaciente.Aviso(5, Hoje.AddDays(-1), Hoje, 2).Vencendo.Should().BeFalse("já venceu");
    }

    [Fact]
    public void A_frase_da_chegada_diz_a_sessao_da_vinda_e_avisa_quando_acaba()
    {
        new CoberturaDoPacote(Guid.NewGuid(), "Fisioterapia", 2, 10, false, Hoje.AddDays(60), 2, Hoje).Frase.Should().Be("Pacote Fisioterapia · sessão 3 de 10");
        new CoberturaDoPacote(Guid.NewGuid(), "Fisioterapia", 3, 10, true, Hoje.AddDays(60), 2, Hoje).Frase.Should().Be("Pacote Fisioterapia · sessão 3 de 10", "a sessão já baixada é a desta vinda");
        new CoberturaDoPacote(Guid.NewGuid(), "Fisioterapia", 8, 10, false, Hoje.AddDays(60), 2, Hoje).Frase.Should().Be("Pacote Fisioterapia · sessão 9 de 10 · resta 1");
        new CoberturaDoPacote(Guid.NewGuid(), "Fisioterapia", 9, 10, false, Hoje.AddDays(60), 2, Hoje).Frase.Should().Be("Pacote Fisioterapia · sessão 10 de 10 · última sessão");
        new CoberturaDoPacote(Guid.NewGuid(), "Fisioterapia", 2, 10, false, Hoje.AddDays(5), 2, Hoje).Frase.Should().Be("Pacote Fisioterapia · sessão 3 de 10 · vence em 30/11");
        new CoberturaDoPacote(Guid.NewGuid(), "Fisioterapia", 2, 10, false, Hoje.AddDays(5), 2, Hoje).Vencendo.Should().BeTrue();
    }
}
