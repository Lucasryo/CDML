using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>As regras das evoluções anteriores sem banco (dono, 22/11/2026): o recorte da impressão, a escolha da última e o compartilhar.</summary>
public class RegrasDasEvolucoesTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();

    private static EvolucaoAnterior E(int dia, Guid profissional) =>
        new(Guid.NewGuid(), new DateTimeOffset(2026, 11, dia, 10, 0, 0, TimeSpan.FromHours(-3)), profissional, profissional == Ana ? "Dra. Ana" : "Dr. Bruno", "Consulta",
            null, null, null, null, $"Evolução do dia {dia}", [], [], profissional == Ana);

    [Fact]
    public void O_recorte_e_as_escolhidas_senao_o_periodo_senao_todas()
    {
        var todas = new[] { E(2, Ana), E(5, Bruno), E(9, Ana) };
        var (tudo, r0) = ServicoDasEvolucoes.Recortar(todas, null, null, null);
        (tudo.Count, r0).Should().Be((3, "todas"));
        var (porPeriodo, recorte) = ServicoDasEvolucoes.Recortar(todas, null, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 9));
        porPeriodo.Select(e => e.Em.Day).Should().Equal(5, 9);
        recorte.Should().Be("de 03/11/2026 a 09/11/2026");
        var (escolhidas, r2) = ServicoDasEvolucoes.Recortar(todas, [todas[0].AtendimentoId, todas[2].AtendimentoId], new DateOnly(2026, 11, 5), null);
        escolhidas.Should().HaveCount(2, "a escolha vence o período");
        r2.Should().Be("2 escolhidas");
        ServicoDasEvolucoes.Recortar(todas, null, null, new DateOnly(2026, 11, 4)).Recorte.Should().Be("até 04/11/2026");
    }

    [Fact]
    public void A_ultima_e_a_do_mesmo_profissional_senao_a_de_qualquer_um()
    {
        var todas = new[] { E(2, Ana), E(9, Bruno) };
        var (minha, doMesmo) = ServicoDasEvolucoes.Escolher(todas, Ana);
        (minha!.Em.Day, doMesmo).Should().Be((2, true), "a do mesmo profissional, mesmo mais antiga");
        var (outra, doMesmo2) = ServicoDasEvolucoes.Escolher(todas, Guid.NewGuid());
        (outra!.Em.Day, doMesmo2).Should().Be((9, false), "sem a própria, a mais nova de qualquer um");
        ServicoDasEvolucoes.Escolher([], Ana).Ultima.Should().BeNull();
    }

    [Fact]
    public void So_o_modelo_da_evolucao_se_compartilha()
    {
        var agora = DateTimeOffset.UtcNow;
        var modelo = ModeloDeTexto.Criar(Ana, TipoDeModeloDeTexto.ModeloDaEvolucao, "Rotina", "PA: ___", agora);
        modelo.Compartilhar(true, agora);
        modelo.Compartilhado.Should().BeTrue();
        var laudo = ModeloDeTexto.Criar(Ana, TipoDeModeloDeTexto.Laudo, "Laudo", "Texto", agora);
        FluentActions.Invoking(() => laudo.Compartilhar(true, agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("compartilhado");
        laudo.Compartilhar(false, agora);
        laudo.Compartilhado.Should().BeFalse();
    }
}
