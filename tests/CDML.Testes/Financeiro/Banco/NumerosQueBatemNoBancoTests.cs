using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Analise.Metas;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v106 (dono, 02/12/2026: "ajuste e melhorias em todo o financeiro para que os valores batam"): o mesmo dia, lido por todas as
/// portas do dinheiro, dá o mesmo total por forma. Dia fictício (quinta, 12/11/2026), consulta da profissional a R$ 350:
/// <list type="bullet">
/// <item>11h: PIX 350; o financeiro devolve PARTE (R$ 100) em dinheiro, da gaveta (a devolução parcial).</item>
/// <item>14h: dinheiro 350 com R$ 400 entregues (troco 50); depois devolvido inteiro pelo balcão (o estorno total).</item>
/// <item>15h: a gerência ajusta o valor para R$ 300 (o ajuste de valor); débito 300.</item>
/// <item>16h: crédito 200 + dinheiro 150; o crédito é estornado por Contas a receber, no movimento (antes ficava fora do balcão e do
/// RDO: a divergência que esta versão fecha).</item>
/// <item>Amanhã: pago hoje, no PIX, antes do atendimento (o antecipado).</item>
/// </list>
/// Por forma, no dia: dinheiro −100 + 0 + 150 = 50; PIX 350 + 350 = 700; débito 300; crédito 0. Total 1.050. Entradas e saídas,
/// Hoje no particular, RDO (dia e mês), Painel, o dinheiro das contas e a baixa das contas a receber dão os mesmos números.
/// </summary>
public class NumerosQueBatemNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task O_mesmo_dia_da_o_mesmo_total_por_forma_em_todas_as_portas_do_dinheiro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var ag14 = await AtendimentoAsync(a, c.Profissional, c.Paciente, 14);
        var ag15 = await AtendimentoAsync(a, c.Profissional, c.Paciente, 15);
        var ag16 = await AtendimentoAsync(a, c.Profissional, c.Paciente, 16);
        var amanha = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0),
            TipoDeAgendamento.Consulta, null));
        amanha.Sucesso.Should().BeTrue(amanha.Mensagem);

        async Task<ComprovanteDoBalcao> ReceberAsync(Guid ag, params ParteInformada[] partes)
        {
            var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(ag, partes));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor!;
        }

        var r11 = await ReceberAsync(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m));
        var r14 = await ReceberAsync(ag14, new ParteInformada(FormaNoBalcao.Dinheiro, 350m, Entregue: 400m));
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDaRecepcao.AjustarValorDoAtendimento], Guid.NewGuid());
        (await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(ag15, 300m, MotivoDoAjusteDeValor.Outro, "Valor combinado (fictício)")).Sucesso.Should().BeTrue();
        await ReceberAsync(ag15, new ParteInformada(FormaNoBalcao.CartaoDeDebito, 300m));
        var r16 = await ReceberAsync(ag16, new ParteInformada(FormaNoBalcao.CartaoDeCredito, 200m, Parcelas: 1, Autorizacao: "AB0001"), new ParteInformada(FormaNoBalcao.Dinheiro, 150m));
        await ReceberAsync(amanha.Valor!.AgendamentoId, new ParteInformada(FormaNoBalcao.Pix, 350m));

        a.Usuario.EntrarComoGestor();
        (await balcao.DevolverParteAsync(new DevolucaoParcial(r11.RecebimentoId, 100m, FormaNoBalcao.Dinheiro, "Valor combinado era R$ 250 (fictício)", Guid.NewGuid())))
            .Sucesso.Should().BeTrue();
        (await balcao.EstornarAsync(r14.RecebimentoId, "Pagou duas vezes (fictício)")).Sucesso.Should().BeTrue();
        var credito = r16.Formas.Single(f => f.Forma == FormaNoBalcao.CartaoDeCredito);
        var movimentoDoCredito = await a.Banco().Set<RecebimentoNoBalcao>().Where(r => r.Id == r16.RecebimentoId).SelectMany(r => r.Partes)
            .Where(p => p.Forma == FormaNoBalcao.CartaoDeCredito).Select(p => p.MovimentoId).SingleAsync();
        credito.Valor.Should().Be(200m);
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(movimentoDoCredito, "Cartão recusado depois (fictício)")).Sucesso.Should().BeTrue();

        var esperado = new Dictionary<FormaNoBalcao, decimal>
        {
            [FormaNoBalcao.Dinheiro] = 50m, [FormaNoBalcao.Pix] = 700m, [FormaNoBalcao.CartaoDeDebito] = 300m, [FormaNoBalcao.CartaoDeCredito] = 0m,
        };

        // 1. Entradas e saídas (a tela do balcão).
        var es = await a.Servico<IServicoDasEntradasESaidas>().DiaAsync(new FiltroDoDia(Hoje));
        es.PorForma.ToDictionary(f => f.Forma, f => f.Entrou).Should().BeEquivalentTo(esperado);
        es.Entrou.Should().Be(1050m);

        // 2. Hoje no particular.
        var hoje = await a.Servico<ILeiturasDoParticular>().RecebidoAsync(Hoje, Hoje);
        (hoje.Dinheiro, hoje.Pix, hoje.CartaoDeDebito, hoje.CartaoDeCredito, hoje.Total).Should().Be((50m, 700m, 300m, 0m, 1050m));

        // 3. RDO do dia: o Recebido, cada forma e a ponte das antecipações.
        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        Numero(rdo, "Recebido").Should().Be(1050m);
        var formas = Tabela(rdo, "Recebimentos por forma");
        (Dia(formas, "Dinheiro"), Dia(formas, "PIX"), Dia(formas, "Cartão de débito"), Dia(formas, "Cartão de crédito"))
            .Should().Be((50m, 700m, 300m, 0m), "as mesmas formas da tela Entradas e saídas");
        Dia(formas, "Outras formas").Should().Be(0m, "nada do balcão cai em outras formas nem conta duas vezes");
        Dia(Tabela(rdo, "Recebimentos × antecipações"), "Antecipado: pago ao marcar").Should().Be(350m);
        // A ponte (o caso do dono: "Faturado × Recebido" não batia; a diferença era quem pagou e ainda não finalizou).
        rdo.Ponte.Should().Be("Recebido R$ 1.050,00 = Faturado R$ 0,00 − faturado sem entrada no período R$ 0,00 + pago de quem ainda não finalizou R$ 700,00"
            + " + recebido de dias anteriores R$ 0,00 + antecipado (ao marcar e pacotes) R$ 350,00 (estornos e devoluções do período, R$ 650,00, já descontados).", "estornos: 100 devolvidos + 350 do comprovante inteiro + 200 do crédito");

        // 4. Painel (o mês só tem este dia) e o RDO do mês.
        (await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync()).EntradasNoMes.Should().Be(1050m);
        var mes = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        Numero(mes, "Recebido").Should().Be(1050m);

        // 4b. v122 (A3/A30, regra 13): o "Recebido no mês" é UMA leitura. Indicadores (e a receita sobre a meta), Resultado da Gestão,
        // RDO e Metas da clínica dão o mesmo número; nenhuma tabela do RDO precisa de linha de ajuste quando o caixa e o balcão batem.
        var novembro = (Inicio: new DateOnly(2026, 11, 1), Fim: new DateOnly(2026, 11, 30));
        (await a.Servico<ILeiturasDoPainel>().SerieAsync(novembro.Inicio, novembro.Fim)).TotalRecebido.Should().Be(1050m, "o Entrou dos Indicadores e da meta");
        (await a.Servico<IResultadoEProjecao>().ResultadoAsync(novembro.Inicio, novembro.Fim)).Atual.Recebido.Should().Be(1050m, "o Recebido do Resultado da Gestão");
        var metas = await a.Servico<IMetasDaClinica>().PainelAsync();
        metas.Linhas.Single(l => l.Indicador == IndicadorDaMeta.Receita).Atual.Should().Be(1050m, "as Metas da clínica leem o Recebido do RDO");
        mes.Tabelas.SelectMany(t => t.Linhas).Select(l => l[0] as string).Should().NotContain(s => s != null && s.StartsWith("Ajustes do caixa"));

        // 5. O dinheiro nas contas: a gaveta mexeu 50 (o saldo do dinheiro na tela); o banco, o PIX e os cartões.
        var banco = a.Banco();
        (await banco.Set<Movimento>().Where(m => m.ContaFinanceiraId == c.Gaveta).SumAsync(m => m.Valor)).Should().Be(es.PorForma.Single(f => f.Forma == FormaNoBalcao.Dinheiro).Saldo);
        (await banco.Set<Movimento>().Where(m => m.ContaFinanceiraId == c.Banco).SumAsync(m => m.Valor)).Should().Be(1000m);

        // 6. Contas a receber: o baixado das contas dos atendimentos é o recebido líquido; o crédito estornado volta a ficar a receber.
        var baixado = await banco.Set<Titulo>().Where(t => t.ChaveDeOrigem != null && t.ChaveDeOrigem.StartsWith("atendimento:") && t.CanceladoEm == null)
            .SelectMany(t => t.Parcelas).SumAsync(p => p.ValorBaixado);
        baixado.Should().Be(1050m);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        (await balcao.CobrancaAsync(ag16))!.EmAberto.Should().Be(200m);
        (await balcao.CobrancaAsync(ag14))!.EmAberto.Should().Be(350m);

        // 7. Prova negativa (A3/A30): o caixa registra o débito em outro dia que o comprovante. O Recebido continua o do caixa (o dos
        // Indicadores) e a diferença aparece com nome em cada tabela, que fecha com o total; antes, o RDO somava o comprovante.
        a.Usuario.EntrarComoGestor();
        var doDebito = await banco.Set<RecebimentoNoBalcao>().SelectMany(r => r.Partes).Where(p => p.Forma == FormaNoBalcao.CartaoDeDebito).Select(p => p.MovimentoId).SingleAsync();
        await banco.Set<Movimento>().Where(m => m.Id == doDebito).ExecuteUpdateAsync(u => u.SetProperty(m => m.Data, Hoje.AddDays(-1)));
        var torto = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        Numero(torto, "Recebido").Should().Be(750m, "o caixa não registrou o débito hoje");
        torto.Numeros.Single(n => n.Rotulo == "Recebido").Apoio.Should().EndWith("− R$ 300,00 de ajustes do caixa");
        foreach (var titulo in new[] { "Recebimentos por forma", "Recebimentos × antecipações" })
        {
            var t = Tabela(torto, titulo);
            Dia(t, "Ajustes do caixa").Should().Be(-300m, titulo);
        }

        torto.Ponte.Should().Contain("− ajustes do caixa R$ 300,00");
    }

    private static decimal? Numero(RelatorioPronto r, string rotulo) =>
        r.Numeros.Single(n => n.Rotulo == rotulo || n.Rotulo.StartsWith(rotulo + " (", StringComparison.Ordinal)).Valor switch
        {
            null => null,
            decimal d => d,
            int i => i,
            var o => decimal.Parse(o.ToString()!, System.Globalization.CultureInfo.InvariantCulture),
        };

    private static TabelaDoRelatorio Tabela(RelatorioPronto r, string titulo) => r.Tabelas.Single(t => t.Titulo == titulo);

    private static decimal? Dia(TabelaDoRelatorio t, string item)
    {
        var coluna = t.Colunas.Select((c, n) => (c, n)).First(x => x.c.Rotulo == "Dia").n;
        var linha = t.Linhas.Single(l => l[0] is string s && (s == item || s.StartsWith(item + " (", StringComparison.Ordinal)));
        return (linha[coluna] is CelulaTipada c ? c.Valor : linha[coluna]) switch
        {
            null => null,
            decimal d => d,
            int i => i,
            _ => null,
        };
    }
}
