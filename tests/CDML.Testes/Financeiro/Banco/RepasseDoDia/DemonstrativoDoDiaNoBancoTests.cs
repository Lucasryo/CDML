using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// v121: o demonstrativo do dia e o do mês na mesma folha. O dia leva o que falta fechar (com a correção e o motivo) e o que já
/// fechou (com quem e quando); o mês soma os dias fechados sem contar a mesma linha duas vezes. Serviço real, PostgreSQL de
/// verdade, dados inventados (cada consulta da cena dá R$ 140,00 de repasse).
/// </summary>
public class DemonstrativoDoDiaNoBancoTests
{
    private static readonly DateOnly Dia10 = new(2026, 11, 10);
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    private static IEnumerable<string> ChavesDaFolha(PreviaDoRepasse folha) =>
        folha.Producao.Concat(folha.FechadosNoDia.SelectMany(f => f.Producao)).Select(l => l.ChaveDeOrigem);

    [FatoComBanco]
    public async Task Folha_do_dia_leva_o_fechado_e_o_que_falta_com_a_correcao_sem_repetir_linha()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9);
        var fechado = await c.FecharDiaAsync(Hoje);
        await c.AtendidoEPagoAsync(Hoje, 10);
        var aberta = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.AFechar.Single(l => l.Origem == OrigemDaProducao.Particular);
        (await c.Repasses.CorrigirLinhaDoDiaAsync(new PedidoDeCorrecaoDoDia(c.Medica, Hoje, aberta.ChaveDeOrigem, 100m, 140m, "Valor combinado"))).Sucesso.Should().BeTrue();

        var dia = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        var folha = dia.ComoDemonstrativo();

        (folha.Ano, folha.Mes, folha.Total, folha.TotalFechadoNoDia).Should().Be((2026, 11, 100m, 140m));
        folha.FechadosNoDia.Should().ContainSingle().Which.Should().Match<FechamentoDoDia>(f => f.FechamentoId == fechado.Id && f.FechadoPor == "Renata Gestora");
        folha.Producao.Should().ContainSingle(l => l.Origem == OrigemDaProducao.Ajuste && l.Valor == -40m && l.Detalhe!.Contains("Valor combinado"),
            "a correção sai como linha de ajuste, com o motivo");
        ChavesDaFolha(folha).Should().OnlyHaveUniqueItems("a linha fechada não volta na prévia");
        (folha.Total + folha.TotalFechadoNoDia).Should().Be(240m, "R$ 140,00 fechado + R$ 140,00 − R$ 40,00 da correção");
    }

    [FatoComBanco]
    public async Task Folha_do_mes_soma_o_dia_fechado_e_o_aberto_uma_vez_cada()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Dia10, 9);
        var do10 = await c.FecharDiaAsync(Dia10);
        var (aberto, _) = await c.AtendidoEPagoAsync(Hoje, 9);

        var mes = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!;

        mes.FechadosNoDia.Should().ContainSingle().Which.FechamentoId.Should().Be(do10.Id);
        mes.Producao.Should().ContainSingle().Which.AgendamentoId.Should().Be(aberto);
        ChavesDaFolha(mes).Should().OnlyHaveUniqueItems("nada do dia fechado volta na prévia do mês");
        (mes.Total, mes.TotalFechadoNoDia, mes.Total + mes.TotalFechadoNoDia).Should().Be((140m, 140m, 280m));
        var doDia10 = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Dia10))!.ComoDemonstrativo();
        (doDia10.Total, doDia10.TotalFechadoNoDia).Should().Be((0m, 140m), "a folha do dia 10 mostra o mesmo fechamento que o mês soma");
        doDia10.FechadosNoDia.Single().Producao.Select(l => l.ChaveDeOrigem).Should().BeEquivalentTo(mes.FechadosNoDia.Single().Producao.Select(l => l.ChaveDeOrigem));
    }
}
