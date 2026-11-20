using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>O CID, o início e o "acompanhar" do problema (painel do paciente, fase 2): só para problema, CID-10 e nunca no futuro.</summary>
public class DetalhesDoProblemaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 20);

    [Fact]
    public void Problema_aceita_CID_inicio_e_acompanhar()
    {
        var (cid, desde) = ProblemaDoPaciente.ConferirDetalhes(TipoDeProblema.Problema, "e119", new DateOnly(2021, 6, 1), true, Hoje);
        cid.Should().Be("E11.9");
        desde.Should().Be(new DateOnly(2021, 6, 1));
    }

    [Fact]
    public void Inicio_no_futuro_e_detalhe_em_alergia_sao_recusados()
    {
        FluentActions.Invoking(() => ProblemaDoPaciente.ConferirDetalhes(TipoDeProblema.Problema, null, Hoje.AddDays(1), false, Hoje))
            .Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>().Which.Campo.Should().Be("desde");
        FluentActions.Invoking(() => ProblemaDoPaciente.ConferirDetalhes(TipoDeProblema.Alergia, "I10", null, false, Hoje))
            .Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>().Which.Campo.Should().Be("tipo");
    }
}
