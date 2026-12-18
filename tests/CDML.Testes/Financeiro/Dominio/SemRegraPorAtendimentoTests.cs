using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// v122 (teste de uso, A13): o "sem regra" do Repasses conta atendimentos, como o RDO e a coluna "Com repasse". Um atendimento pago
/// em dois recibos fica de fora duas vezes no motor (um por recibo), mas é um atendimento. Dados inventados.
/// </summary>
public class SemRegraPorAtendimentoTests
{
    private static readonly DateOnly Dia = new(2026, 11, 12);
    private static readonly Guid Profissional = Guid.NewGuid();

    private static ProducaoParticular Recibo(Guid agendamento, string recibo, decimal valor, bool complemento = false) =>
        new(agendamento, Guid.NewGuid(), recibo, "Paciente Fictício", Dia, Dia, valor, 0m,
            [new ItemDaProducaoParticular("consulta", TipoDeAgendamento.Consulta, null, "Consulta", 1, valor)], Complemento: complemento);

    [Fact]
    public void Atendimento_pago_em_dois_recibos_sem_regra_conta_um()
    {
        var agendamento = Guid.NewGuid();
        var (_, deFora) = MotorDoRepasseParticular.Calcular(Profissional, [Recibo(agendamento, "2026-000020", 200m), Recibo(agendamento, "2026-000021", 150m, true)], [], [],
            new DateOnly(2026, 11, 30));

        deFora.Should().HaveCount(2, "o motor deixa de fora cada recibo");
        ServicoDeRepasses.Atendimentos(deFora).Should().Be(1);
    }

    [Fact]
    public void Dois_atendimentos_sem_regra_contam_dois()
    {
        var (_, deFora) = MotorDoRepasseParticular.Calcular(Profissional, [Recibo(Guid.NewGuid(), "2026-000022", 200m), Recibo(Guid.NewGuid(), "2026-000023", 150m)], [], [],
            new DateOnly(2026, 11, 30));

        ServicoDeRepasses.Atendimentos(deFora).Should().Be(2);
    }
}
