using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>A regra do paciente faltoso (recepção v8): N faltas em M meses, padrão 2 em 12, limites e trilha de quem mudou.</summary>
public class RegraDoFaltosoTests
{
    private static readonly Autor Gerente = new(Guid.NewGuid(), "Gerente Fictícia");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Padrao_e_duas_faltas_em_doze_meses()
    {
        var r = RegraDoFaltoso.Padrao();
        r.MinimoDeFaltas.Should().Be(2);
        r.JanelaEmMeses.Should().Be(12);
        r.Faltoso(1).Should().BeFalse();
        r.Faltoso(2).Should().BeTrue();
        r.InicioDaJanela(new DateOnly(2026, 11, 12)).Should().Be(new DateOnly(2025, 11, 12));
    }

    [Fact]
    public void Definir_muda_a_regra_e_guarda_quem_mudou()
    {
        var r = RegraDoFaltoso.Padrao();
        r.Definir(3, 6, Gerente, Agora);
        r.Faltoso(2).Should().BeFalse();
        r.Faltoso(3).Should().BeTrue();
        r.InicioDaJanela(new DateOnly(2026, 11, 12)).Should().Be(new DateOnly(2026, 5, 12));
        r.AlteradaPorNome.Should().Be("Gerente Fictícia");
        r.AlteradaEm.Should().Be(Agora);
    }

    [Theory]
    [InlineData(0, 12, "minimo")]
    [InlineData(21, 12, "minimo")]
    [InlineData(2, 0, "meses")]
    [InlineData(2, 61, "meses")]
    public void Fora_dos_limites_recusa_com_o_campo(int minimo, int meses, string campo)
    {
        var acao = () => RegraDoFaltoso.Padrao().Definir(minimo, meses, Gerente, Agora);
        acao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }
}
