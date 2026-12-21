using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Financeiro.Banco.RepasseDoDia;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v122 (R2-3 e R2-4, homologação): as frases de quem fica fora do repasse contam só o mês escolhido, com o motivo e o valor, e o
/// "Fechado" do dia diz o atendido sem pagamento. Dados inventados; hoje é 12/11/2026, a consulta custa R$ 350,00.
/// </summary>
public class QuemFicaForaNoMesNoBancoTests
{
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    [FatoComBanco]
    public async Task O_mes_conta_so_os_atendimentos_dele_com_o_motivo_e_o_valor()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9, c.SemRegra);
        await c.AtendidoAsync(Hoje, 10);

        c.A.Relogio.Hoje = new DateOnly(2026, 12, 1);
        var novembro = (await c.Repasses.ResumirAsync(2026, 11)).Profissionais;
        novembro.Single(p => p.ProfissionalId == c.SemRegra).Should().BeEquivalentTo(new { GuiasSemRegra = 1, ValorSemRegra = 350m, SemPagamento = 0 });
        novembro.Single(p => p.ProfissionalId == c.Medica).SemPagamento.Should().Be(1, "atendido em novembro e não pago");

        // Dezembro: um atendimento pago da médica, para ela ter linha. Os de novembro não são de dezembro e saem das frases.
        await c.AtendidoEPagoAsync(new DateOnly(2026, 12, 2), 9);
        var dezembro = (await c.Repasses.ResumirAsync(2026, 12)).Profissionais;
        dezembro.Should().NotContain(p => p.ProfissionalId == c.SemRegra, "o único atendimento dele é de novembro");
        dezembro.Single(p => p.ProfissionalId == c.Medica).Should().BeEquivalentTo(new { GuiasSemRegra = 0, SemPagamento = 0, AntesDaRegra = 0 });
    }

    [FatoComBanco]
    public async Task Fechado_no_dia_diz_o_atendido_sem_pagamento()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9);
        await c.AtendidoAsync(Hoje, 10);
        await c.FecharDiaAsync(Hoje);

        var medica = (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.Medica);

        (medica.Situacao, medica.Motivo).Should().Be((SituacaoDoRepasse.Fechado, $"1 sem pagamento no balcão ({Dinheiro.Formatar(350m)})"));
        medica.MotivoPrincipal.Should().BeNull("só o dia inteiro sem valor junta os profissionais por motivo");
    }
}
