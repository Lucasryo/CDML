using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// v121: "Corrigir valor" numa linha do repasse do dia (item 18 de financeiro-repasses.md). A linha fica, a diferença vira ajuste
/// com o dia, a linha e o motivo, com trilha; entra num fechamento só (o do dia ou o do mês), e se desfaz pelo cancelamento do
/// ajuste. Serviço real, PostgreSQL de verdade, dados inventados (a consulta da cena dá R$ 140,00 de repasse).
/// </summary>
public class CorrecaoDoDiaNoBancoTests
{
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;
    private static readonly DateOnly Dia10 = new(2026, 11, 10);
    private static readonly DateOnly DepoisDoMes = new(2026, 12, 2);

    private static async Task<LinhaDaProducao> LinhaAsync(CenarioDoRepasseDoDia c, DateOnly dia) =>
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, dia))!.AFechar.Single(l => l.Origem == OrigemDaProducao.Particular);

    private static Task<Resultado<Guid>> CorrigirAsync(CenarioDoRepasseDoDia c, DateOnly dia, LinhaDaProducao linha, decimal? certo, decimal visto, string? motivo = "Valor por atendimento") =>
        c.Repasses.CorrigirLinhaDoDiaAsync(new PedidoDeCorrecaoDoDia(c.Medica, dia, linha.ChaveDeOrigem, certo, visto, motivo));

    [FatoComBanco]
    public async Task A_correcao_entra_no_dia_fecha_junto_com_a_linha_e_o_mes_nao_a_conta_de_novo()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var linha = await LinhaAsync(c, Hoje);
        linha.Valor.Should().Be(140m);

        var r = await CorrigirAsync(c, Hoje, linha, 100m, 140m);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        previa.Total.Should().Be(100m);
        previa.AFechar.Should().HaveCount(2).And.ContainSingle(l => l.ChaveDeOrigem == linha.ChaveDeOrigem && l.Valor == 140m, "a linha calculada fica como está");
        previa.Correcoes.Should().ContainSingle().Which.Should().Match<CorrecaoDoDia>(x => x.AjusteId == r.Valor && x.ChaveDaLinha == linha.ChaveDeOrigem && x.Valor == -40m
            && x.Motivo == "Valor por atendimento" && x.CriadoPor == "Renata Gestora");
        var ajuste = await a.Banco().Set<AjusteDeRepasse>().SingleAsync();
        (ajuste.Dia, ajuste.ChaveDaLinha, ajuste.Valor, ajuste.Ano, ajuste.Mes).Should().Be(((DateOnly?)Hoje, linha.ChaveDeOrigem, -40m, 2026, 11));
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(t => t.EntidadeId == r.Valor).ToListAsync();
        trilha.Should().ContainSingle().Which.Should().Match<RegistroDeAuditoria>(t => t.Acao == "repasse.ajuste.incluido" && t.Resumo.Contains("de R$") && t.Resumo.Contains("12/11/2026"));
        (await c.Repasses.ResumirDiaAsync(Hoje)).AFechar.Should().Be(100m, "o resumo do dia lê o mesmo cálculo");

        var fechado = await c.FecharDiaAsync(Hoje);

        fechado.Total.Should().Be(100m);
        fechado.Producao.Select(i => i.ChaveDeOrigem).Should().BeEquivalentTo([linha.ChaveDeOrigem, ajuste.ChaveDeOrigem]);
        a.Relogio.Hoje = DepoisDoMes;
        var mes = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!;
        (mes.Total, mes.TotalFechadoNoDia, mes.Situacao).Should().Be((0m, 100m, SituacaoDoRepasse.FechadoNoDia));
        mes.Producao.Should().BeEmpty("a correção fechada no dia não entra no mês");
        (await c.Repasses.CancelarAjusteAsync(ajuste.Id, "Engano")).Mensagem.Should().Be("Esta correção já está num fechamento: para tirá-la, reabra o fechamento.");
    }

    [FatoComBanco]
    public async Task Dia_nao_fechado_leva_a_correcao_ao_mes_uma_vez_so()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        var (atendimento, _) = await c.AtendidoEPagoAsync(Dia10, 9);
        a.Relogio.Hoje = Hoje;
        var linha = await LinhaAsync(c, Dia10);
        (await CorrigirAsync(c, Dia10, linha, 90m, 140m)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = DepoisDoMes;

        var previa = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!;
        previa.Total.Should().Be(90m);
        previa.Producao.Where(l => l.Origem == OrigemDaProducao.Ajuste).Should().ContainSingle().Which.Data.Should().Be(Dia10, "a correção diz o dia que corrige");
        var mes = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, DepoisDoMes));

        mes.Sucesso.Should().BeTrue(mes.Mensagem);
        (await a.Banco().Set<FechamentoDeRepasse>().SingleAsync()).Total.Should().Be(90m);
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Dia10))!.Should().Match<PreviaDoDia>(d => d.Total == 0m && d.Correcoes.Count == 0, "o dia não paga de novo o que o mês levou");
        previa.Producao.Should().Contain(l => l.AgendamentoId == atendimento);
    }

    [FatoComBanco]
    public async Task Segunda_correcao_parte_do_valor_ja_corrigido_e_desfazer_volta_ao_calculado_sem_apagar()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var linha = await LinhaAsync(c, Hoje);
        (await CorrigirAsync(c, Hoje, linha, 100m, 140m)).Sucesso.Should().BeTrue();

        (await CorrigirAsync(c, Hoje, linha, 120m, 140m)).Mensagem.Should().Be("O valor desta linha mudou desde que a tela foi aberta: recarregue e confira.");
        var segunda = await CorrigirAsync(c, Hoje, linha, 120m, 100m);
        segunda.Sucesso.Should().BeTrue(segunda.Mensagem);
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Total.Should().Be(120m);

        (await c.Repasses.CancelarAjusteAsync(segunda.Valor, "Lancei a mais")).Sucesso.Should().BeTrue();
        var primeira = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Correcoes.Should().ContainSingle().Subject;
        (await c.Repasses.CancelarAjusteAsync(primeira.AjusteId, "Era o valor certo")).Sucesso.Should().BeTrue();

        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        (previa.Total, previa.Correcoes.Count, previa.AFechar.Count).Should().Be((140m, 0, 1));
        (await a.Banco().Set<AjusteDeRepasse>().CountAsync(x => x.CanceladoEm != null)).Should().Be(2, "nada se apaga: os dois ficam, cancelados, com o motivo");
    }

    [FatoComBanco]
    public async Task Recusas_nao_gravam_nada_nem_deixam_trilha()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var linha = await LinhaAsync(c, Hoje);
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        (await CorrigirAsync(c, Hoje, linha, 140m, 140m)).Campo.Should().Be("valor");
        (await CorrigirAsync(c, Hoje, linha, null, 140m)).Campo.Should().Be("valor");
        (await CorrigirAsync(c, Hoje, linha, 100m, 140m, "  ")).Campo.Should().Be("motivo");
        (await CorrigirAsync(c, Hoje, linha with { ChaveDeOrigem = "particular:outra:consulta" }, 100m, 140m)).Campo.Should().Be("linha");
        (await CorrigirAsync(c, Hoje.AddDays(1), linha, 100m, 140m)).Campo.Should().Be("dia", "o dia que não chegou não se corrige");

        (await a.Banco().Set<AjusteDeRepasse>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);

        // Prova negativa: o mesmo pedido, válido, grava.
        (await CorrigirAsync(c, Hoje, linha, 100m, 140m)).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Mes_fechado_recusa_a_correcao_com_a_frase_do_mes()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Dia10, 9);
        a.Relogio.Hoje = Hoje;
        var linha = await LinhaAsync(c, Dia10);
        a.Relogio.Hoje = DepoisDoMes;
        (await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, DepoisDoMes))).Sucesso.Should().BeTrue();

        var r = await CorrigirAsync(c, Dia10, linha, 100m, 140m);

        (r.Sucesso, r.Campo).Should().Be((false, "mes"));
        r.Mensagem.Should().StartWith("O repasse de novembro");
        (await a.Banco().Set<AjusteDeRepasse>().CountAsync()).Should().Be(0);
    }
}
