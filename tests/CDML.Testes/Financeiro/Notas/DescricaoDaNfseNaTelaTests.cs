using CDML.Dominio.Financeiro;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>
/// Nenhuma chave em tela (dono, 27/11): a descrição da NFS-e aparece sem a marca das configurações antigas,
/// e a nota continua dizendo o que foi atendido.
/// </summary>
public sealed class DescricaoDaNfseNaTelaTests
{
    [Theory]
    [InlineData("Serviço médico: {atendimento}", "Serviço médico")]
    [InlineData("{atendimento} - serviço médico", "- serviço médico")]
    [InlineData("Serviço médico", "Serviço médico")]
    [InlineData(null, "")]
    public void A_tela_nao_mostra_a_marca(string? guardada, string naTela) =>
        ConfiguracaoDaNfse.ParaATela(guardada).Should().Be(naTela).And.NotContain("{");

    [Fact]
    public void Salva_sem_a_marca_a_nota_acrescenta_o_atendimento_no_fim()
    {
        var c = ConfiguracaoDaNfse.Definir(null, "4.01", null, 2m, "Serviço médico", new Autor(null, "Joana Exemplo"), new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.FromHours(-3)));
        c.Discriminar("Consulta").Should().Be("Serviço médico · Consulta");
    }
}
