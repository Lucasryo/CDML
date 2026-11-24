using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>G14 (teste do gestor, 24/11): "Quem leu o prontuário" junta as leituras repetidas na lista, sem apagar o registro.</summary>
public class LeiturasRepetidasTests
{
    private static readonly Guid Ana = Guid.NewGuid(), Paulo = Guid.NewGuid(), Filomena = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 11, 24, 1, 47, 0, TimeSpan.FromHours(-3));

    private static LeituraDoProntuarioNaTela L(int minutos, Guid usuario, Guid paciente, OndeFoiLido onde) =>
        new(Guid.NewGuid(), T0.AddMinutes(minutos), usuario, usuario == Ana ? "Ana Fictícia" : "Outro", paciente, "Paciente fictício", onde, null);

    [Fact]
    public void Mesma_pessoa_paciente_e_lugar_em_poucos_minutos_viram_uma_linha_com_a_contagem()
    {
        var onde = Enum.GetValues<OndeFoiLido>()[0];
        var outro = Enum.GetValues<OndeFoiLido>()[^1];
        var juntas = LeituraDoProntuarioNaTela.JuntarRepetidas([L(0, Ana, Paulo, onde), L(1, Ana, Paulo, onde), L(3, Ana, Paulo, onde), L(30, Ana, Paulo, onde),
            L(4, Ana, Filomena, onde), L(5, Ana, Paulo, outro)]);
        juntas.Sum(l => l.Vezes).Should().Be(6, "nenhuma leitura some da conta");
        juntas.Should().ContainSingle(l => l.Vezes == 3 && l.PacienteId == Paulo && l.Onde == onde)
            .Which.Should().Match<LeituraDoProntuarioNaTela>(l => l.Quando == T0.AddMinutes(3) && l.Desde == T0);
        juntas.Should().Contain(l => l.Quando == T0.AddMinutes(30) && l.Vezes == 1, "meia hora depois é outra leitura");
        juntas.Should().BeInDescendingOrder(l => l.Quando);
    }
}
