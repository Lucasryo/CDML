using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Financeiro.Banco.RepasseDoDia;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v123 (R3-14, R3-15, R3-16 e R3-17), num PostgreSQL de verdade com dados inventados; hoje é quinta, 12/11/2026, a consulta particular
/// custa R$ 350,00 e a do convênio R$ 150,00. Em Repasses › Mês, todo atendimento realizado do mês está em alguma conta da linha, e a
/// soma por profissional bate com a "Produção por profissional" do RDO; o que falta receber é o "A receber" do RDO.
/// </summary>
public class ConvenioACaminhoNoMesNoBancoTests
{
    private const string Consulta = "10101012";
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    [FatoComBanco]
    public async Task Cada_atendimento_do_mes_esta_numa_conta_da_linha_e_a_soma_bate_com_o_rdo()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje.AddDays(-2), 9);                  // entra no repasse
        await c.AtendidoAsync(Hoje.AddDays(-1), 10);                      // sem pagamento no balcão (R$ 350,00)
        var semGuia = await c.AtendidoAsync(Hoje.AddDays(-1), 11);        // convênio, ainda sem guia
        var semGuiaHoje = await c.AtendidoAsync(Hoje, 9);                 // convênio, ainda sem guia
        var comGuia = await c.AtendidoAsync(Hoje, 10);                    // convênio, guia baixada: entra pelo faturado
        await c.AtendidoEPagoAsync(Hoje, 11, c.SemRegra);                 // do particular, sem regra
        var guia = await c.GuiaDoConvenioAsync();
        var banco = c.A.Banco();
        var convenio = await banco.Set<Guia>().Where(g => g.Id == guia).Select(g => g.ConvenioId).SingleAsync();
        await banco.Set<Agendamento>().Where(a => a.Id == semGuia || a.Id == semGuiaHoje || a.Id == comGuia)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.ConvenioId, (Guid?)convenio).SetProperty(a => a.CodigoDoProcedimento, Consulta));
        await banco.Set<Agendamento>().Where(a => a.Id == comGuia).ExecuteUpdateAsync(u => u.SetProperty(a => a.GuiaId, (Guid?)guia));

        var resumo = await c.Repasses.ResumirAsync(2026, 11);
        var central = c.A.Servico<ICentralDeRelatorios>();
        // O RDO de hoje traz o acumulado do mês por profissional; o "A receber do período" é o do período pedido (o mês até hoje).
        var rdo = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje, null));
        var rdoDoMes = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 11, 1), Hoje, null));

        var medica = resumo.Profissionais.Single(p => p.ProfissionalId == c.Medica);
        (medica.Atendimentos, medica.SemPagamento, medica.ConvenioAReceber).Should().Be((2, 1, 2), "a guia baixada entra (60% do faturado); os dois sem guia esperam");
        (medica.ValorSemPagamento, medica.ValorConvenioAReceber).Should().Be((350m, 300m));
        AReceberNoRdo(rdoDoMes, CenarioDoRepasseDoDia.MedicaNaGuia.Nome).Should().Be(medica.ValorSemPagamento + medica.ValorConvenioAReceber + 150m,
            "o mesmo \"A receber\" do RDO; a guia de R$ 150,00 ainda não paga já está no repasse, pelo faturado");
        foreach (var p in resumo.Profissionais)
        {
            NaLinha(p).Should().Be(AtendimentosNoRdo(rdo, p.Nome), $"nenhum atendimento de {p.Nome} cai fora das contas do Mês");
        }

        (resumo.ConvenioAReceber, resumo.GuiasQueFicam).Should().Be((2, 0), "o cartão conta o atendimento de convênio ainda sem guia; a guia faturada não conta duas vezes");
        resumo.FicaParaOProximo.Should().Be(300m);
        FrasesDoQueFicaFora.ConvenioACaminho(medica.ConvenioAReceber, medica.ValorConvenioAReceber)
            .Should().Be($"2 de convênio ({Dinheiro.Formatar(300m)}): entram quando o convênio pagar");

        // Prova negativa: em outubro não houve atendimento; nada a caminho.
        var outubro = await c.Repasses.ResumirAsync(2026, 10);
        (outubro.ConvenioAReceber, outubro.FicaParaOProximo).Should().Be((0, 0m));
        outubro.Profissionais.Should().NotContain(p => p.ProfissionalId == c.Medica);
    }

    [FatoComBanco]
    public async Task Antes_da_regra_tem_a_mesma_frase_no_dia_no_mes_e_no_lote()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9, c.SemRegra);
        (await c.Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.SemRegra, null, null, TipoDeRepasse.Percentual, 30m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 11, 20), OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();
        var frase = $"1 antes de 20/11, quando a regra começa ({Dinheiro.Formatar(350m)})";

        var doDia = (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.SemRegra);
        doDia.Motivo.Should().Be(frase, "antes o Dia dizia \"sem regra\" para o mesmo atendimento");
        (await c.Repasses.PreverLoteDoDiaAsync(Hoje)).DeFora.Single(f => f.ProfissionalId == c.SemRegra).Frase
            .Should().Be($"Sem valor a fechar neste dia: {frase}.", "o lote diz o motivo de cada um");

        var doMes = (await c.Repasses.ResumirAsync(2026, 11)).Profissionais.Single(p => p.ProfissionalId == c.SemRegra);
        FrasesDoQueFicaFora.AntesDaRegra(doMes.AntesDaRegra, doMes.ValorAntesDaRegra, doMes.RegraDesde!.Value).Should().Be(frase);
        (await c.Repasses.CalcularPreviaAsync(c.SemRegra, 2026, 11))!.ParticularDeFora.Single().Frase
            .Should().Contain("de antes de 20/11/2026, quando a regra começa").And.Contain("mude o \"Vale desde\"");

        // Prova negativa: sem regra nenhuma, o mesmo atendimento é "sem regra de repasse" nos dois.
        await using var semNada = await CenarioDoRepasseDoDia.CriarAsync();
        await semNada.AtendidoEPagoAsync(Hoje, 9, semNada.SemRegra);
        (await semNada.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == semNada.SemRegra).Motivo.Should().Be("1 sem regra de repasse");
        (await semNada.Repasses.ResumirAsync(2026, 11)).Profissionais.Single(p => p.ProfissionalId == semNada.SemRegra).AntesDaRegra.Should().Be(0);
    }

    [FatoComBanco]
    public async Task Convenio_faturado_e_pago_no_mes_seguinte_nao_esta_a_caminho()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var ag = await c.AtendidoAsync(Hoje, 10);
        var guia = await c.GuiaDoConvenioAsync();
        var banco = c.A.Banco();
        var convenio = await banco.Set<Guia>().Where(g => g.Id == guia).Select(g => g.ConvenioId).SingleAsync();
        await banco.Set<Agendamento>().Where(a => a.Id == ag).ExecuteUpdateAsync(u => u.SetProperty(a => a.ConvenioId, (Guid?)convenio)
            .SetProperty(a => a.GuiaId, (Guid?)guia));
        await banco.Set<Guia>().Where(g => g.Id == guia).ExecuteUpdateAsync(u => u.SetProperty(g => g.BaixadaEm, (DateOnly?)new DateOnly(2026, 12, 2))
            .SetProperty(g => g.Situacao, SituacaoDaGuia.Paga).SetProperty(g => g.ValorPago, (decimal?)150m));
        c.A.Relogio.Hoje = new DateOnly(2026, 12, 20);

        (await c.Repasses.ResumirAsync(2026, 11)).ConvenioAReceber.Should().Be(0, "o convênio já pagou e a guia já entrou em dezembro");
    }

    /// <summary>As contas da linha do Mês: o que entra, o sem regra (convênio e particular), o de antes da regra, o sem pagamento e o convênio a caminho.</summary>
    private static int NaLinha(ProfissionalNoRepasse p) => p.Atendimentos + p.GuiasSemRegra + p.AntesDaRegra + p.SemPagamento + p.ConvenioAReceber;

    private static int AtendimentosNoRdo(RelatorioPronto r, string nome) =>
        Convert.ToInt32(Tabela(r, "Produção por profissional").Linhas.Single(l => (string)l[0]! == nome)[5], System.Globalization.CultureInfo.InvariantCulture);

    private static decimal AReceberNoRdo(RelatorioPronto r, string nome) =>
        Tabela(r, "A receber do período").Linhas.Where(l => (string?)l[2] == nome).Sum(l => (decimal)l[4]!);

    private static TabelaDoRelatorio Tabela(RelatorioPronto r, string titulo) => r.Tabelas.Single(t => t.Titulo == titulo);
}
