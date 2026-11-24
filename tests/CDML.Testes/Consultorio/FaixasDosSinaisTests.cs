using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>O realce do painel do paciente: o que sai da faixa de adulto pinta em cor de erro; o resto fica neutro.</summary>
public class FaixasDosSinaisTests
{
    [Theory]
    [InlineData(120, 80, false)]
    [InlineData(139, 89, false)]
    [InlineData(148, 92, true)]
    [InlineData(130, 90, true)]
    [InlineData(85, 55, true)]
    public void Pressao(int s, int d, bool fora) => FaixasDosSinais.PressaoFora(s, d).Should().Be(fora);

    [Theory]
    [InlineData(76, false)]
    [InlineData(48, true)]
    [InlineData(112, true)]
    public void Pulso(int fc, bool fora) => FaixasDosSinais.PulsoFora(fc).Should().Be(fora);

    [Theory]
    [InlineData(92, true, false)]
    [InlineData(110, true, true)]
    [InlineData(110, null, false)]
    [InlineData(162, false, true)]
    [InlineData(65, null, true)]
    public void Glicemia(int g, bool? jejum, bool fora) => FaixasDosSinais.GlicemiaFora(g, jejum).Should().Be(fora);

    [Theory]
    [InlineData(36.5, false)]
    [InlineData(37.8, true)]
    [InlineData(34.9, true)]
    public void Temperatura(decimal t, bool fora) => FaixasDosSinais.TemperaturaFora(t).Should().Be(fora);

    [Theory]
    [InlineData(98, false)]
    [InlineData(94, false)]
    [InlineData(93, true)]
    public void Saturacao(int s, bool fora) => FaixasDosSinais.SaturacaoFora(s).Should().Be(fora);

    [Fact]
    public void Imc_com_uma_casa_e_nulo_sem_altura()
    {
        FaixasDosSinais.Imc(82.4m, 170).Should().Be(28.5m);
        FaixasDosSinais.Imc(82.4m, null).Should().BeNull();
    }
}
