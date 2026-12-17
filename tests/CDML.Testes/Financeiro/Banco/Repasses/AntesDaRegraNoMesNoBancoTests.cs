using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Financeiro.Banco.RepasseDoDia;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// No Mês, o atendimento do particular de antes de a regra começar a valer não é "sem regra" a cadastrar: conta à parte, com a
/// data em que a regra passa a valer. Dados inventados; hoje é 12/11/2026.
/// </summary>
public class AntesDaRegraNoMesNoBancoTests
{
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    [FatoComBanco]
    public async Task Atendimento_de_antes_da_regra_conta_a_parte_e_nao_pede_para_cadastrar_regra()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9, c.SemRegra);
        (await c.Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.SemRegra, null, null, TipoDeRepasse.Percentual, 30m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 11, 20), OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();

        c.A.Relogio.Hoje = new DateOnly(2026, 12, 1);
        var p = (await c.Repasses.ResumirAsync(2026, 11)).Profissionais.Single(x => x.ProfissionalId == c.SemRegra);

        (p.GuiasSemRegra, p.AntesDaRegra, p.RegraDesde).Should().Be((0, 1, (DateOnly?)new DateOnly(2026, 11, 20)));
    }

    [FatoComBanco]
    public async Task Sem_nenhuma_regra_o_atendimento_segue_sem_regra_e_sem_data()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9, c.SemRegra);

        c.A.Relogio.Hoje = new DateOnly(2026, 12, 1);
        var p = (await c.Repasses.ResumirAsync(2026, 11)).Profissionais.Single(x => x.ProfissionalId == c.SemRegra);

        (p.GuiasSemRegra, p.AntesDaRegra, p.RegraDesde).Should().Be((1, 0, (DateOnly?)null));
    }
}
