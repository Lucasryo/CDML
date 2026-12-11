using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dmed;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao.DivisaoDasFormas;

/// <summary>
/// v118 (dono: "corrigir a divisão"), num PostgreSQL de verdade com dados fictícios. Cenário do balcão: consulta a R$ 350;
/// PIX e cartões caem no banco. No fim de cada caminho conferem as contas, a gaveta, o RDO, a DMED e a conta do atendimento.
/// </summary>
public class DivisaoNoBancoTests
{
    private static ValorNaForma Em(FormaNoBalcao forma, decimal valor) => new(forma, valor);
    private static ValorNaForma Dinheiro(decimal v) => Em(FormaNoBalcao.Dinheiro, v);
    private static ValorNaForma Pix(decimal v) => Em(FormaNoBalcao.Pix, v);

    private static void Financeiro(AmbienteComBanco a) => a.Usuario.Entrar("Fernanda Financeiro",
        [.. DaRecepcao, PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente, PermissoesDoFinanceiro.CorrigirFormaDePagamento], Guid.NewGuid());

    private static async Task<(decimal Banco, decimal Gaveta)> ContasAsync(Cenario c) =>
        (await c.A.Banco().Set<Movimento>().Where(m => m.ContaFinanceiraId == c.Banco).SumAsync(m => m.Valor),
            await c.A.Banco().Set<Movimento>().Where(m => m.ContaFinanceiraId == c.Gaveta).SumAsync(m => m.Valor));

    private static Task<RecebimentoNoBalcao> LidoAsync(AmbienteComBanco a, Guid id) => a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.Id == id);

    private static async Task<(Guid Id, IServicoDoBalcao Balcao)> ReceberAsync(Cenario c, params ParteInformada[] partes)
    {
        var balcao = c.A.Servico<IServicoDoBalcao>();
        var recebido = await balcao.ReceberAsync(Pagamento(c.Agendamento, partes));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        Financeiro(c.A);
        return (recebido.Valor!.RecebimentoId, balcao);
    }

    /// <summary>Confere o fim: o comprovante, cada lançamento vivo (valor, conta e gaveta), a conta quitada, o RDO e a DMED.</summary>
    private static async Task ConferirAsync(Cenario c, Guid id, params ValorNaForma[] certa)
    {
        var a = c.A;
        var r = await LidoAsync(a, id);
        r.Partes.OrderBy(p => p.Forma).Select(p => Em(p.Forma, p.Valor)).Should().Equal(certa.OrderBy(p => p.Forma));
        foreach (var parte in r.Partes)
        {
            var m = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(x => x.Id == parte.MovimentoId);
            (m.Valor, m.Vivo, m.ContaFinanceiraId).Should().Be((parte.Valor, true, parte.Forma == FormaNoBalcao.Dinheiro ? c.Gaveta : c.Banco));
            m.SessaoDeCaixaId.HasValue.Should().Be(parte.Forma == FormaNoBalcao.Dinheiro);
        }

        var emDinheiro = certa.Where(x => x.Forma == FormaNoBalcao.Dinheiro).Sum(x => x.Valor);
        (await ContasAsync(c)).Should().Be((350m - emDinheiro, emDinheiro));
        var conta = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).AsNoTracking().SingleAsync(t => t.Id == r.TituloId);
        (conta.ValorTotal, conta.Parcelas.Single().ValorBaixado).Should().Be((350m, 350m));
        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, r.Data, r.Data));
        rdo.Tabelas.Single(x => x.Titulo == "Recebimentos por forma").Total![1].Should().Be(350m);
        a.Usuario.Entrar("Fernanda Financeiro", [.. UsuarioFalso.TodasAsPermissoes], Guid.NewGuid());
        (await a.Servico<IServicoDaDmed>().ConferirAsync(r.Data.Year)).Total.Should().Be(350m, "a correção não conta duas vezes");
        Financeiro(a);
    }

    [FatoComBanco]
    public async Task Inverter_as_formas_so_muda_as_contas_sem_lancamento_novo_e_guarda_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 340m), new ParteInformada(FormaNoBalcao.Dinheiro, 10m)))).Valor!;
        var pedido = new DivisaoCorrigida(recebido.RecebimentoId, [Pix(340m), Dinheiro(10m)], [Dinheiro(340m), Pix(10m)], "Lancei ao contrário (fictício)");

        // Provas negativas: sem a permissão, sem motivo, com total diferente e com a tela velha, nada muda.
        (await balcao.CorrigirDivisaoAsync(pedido)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Financeiro(a);
        (await balcao.CorrigirDivisaoAsync(pedido with { Motivo = " " })).Campo.Should().Be("motivo");
        (await balcao.CorrigirDivisaoAsync(pedido with { Certa = [Dinheiro(340m), Pix(9m)] })).Mensagem.Should().Contain("Falta");
        (await balcao.CorrigirDivisaoAsync(pedido with { Vista = [Pix(300m), Dinheiro(50m)] })).Mensagem.Should().Contain("mudou enquanto");
        (await ContasAsync(c)).Should().Be((340m, 10m), "recusada, nada mudou");

        var feita = await balcao.CorrigirDivisaoAsync(pedido);
        feita.Sucesso.Should().BeTrue(feita.Mensagem);
        await ConferirAsync(c, recebido.RecebimentoId, Dinheiro(340m), Pix(10m));
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(2, "inverter não cria lançamento");
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "balcao.divisao-corrigida");
        trilha.Resumo.Should().Contain("Antes: dinheiro R$").And.Contain("Depois: dinheiro R$").And.Contain("340,00");
        trilha.Motivo.Should().Be("Lancei ao contrário (fictício)");
        (await balcao.ComprovanteAsync(recebido.RecebimentoId))!.Correcoes.Should().ContainSingle()
            .Which.Frase.Should().StartWith("Divisão corrigida").And.Contain("Antes:");
        var lido = await balcao.DivisaoAsync(recebido.RecebimentoId);
        lido!.Partes.Should().HaveCount(2);
        (lido.Total, lido.CaixaFechado, lido.Impedimento).Should().Be((350m, false, (string?)null));
    }

    [FatoComBanco]
    public async Task Mudar_os_valores_juntar_e_separar_fecham_contas_rdo_e_dmed()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (id, balcao) = await ReceberAsync(c, new ParteInformada(FormaNoBalcao.Dinheiro, 200m, Entregue: 250m), new ParteInformada(FormaNoBalcao.Pix, 150m));

        async Task CorrigirAsync(ValorNaForma[] vista, ValorNaForma[] certa)
        {
            var feita = await balcao.CorrigirDivisaoAsync(new DivisaoCorrigida(id, vista, certa, "Valores errados (fictício)"));
            feita.Sucesso.Should().BeTrue(feita.Mensagem);
            await ConferirAsync(c, id, certa);
        }

        await CorrigirAsync([Dinheiro(200m), Pix(150m)], [Dinheiro(340m), Pix(10m)]);
        (await LidoAsync(a, id)).Partes.Should().OnlyContain(p => p.Entregue == null && p.Troco == null);
        // Juntar numa forma só e separar de novo, em três.
        await CorrigirAsync([Dinheiro(340m), Pix(10m)], [Em(FormaNoBalcao.CartaoDeDebito, 350m)]);
        await CorrigirAsync([Em(FormaNoBalcao.CartaoDeDebito, 350m)], [Dinheiro(100m), Pix(50m), Em(FormaNoBalcao.CartaoDeCredito, 200m)]);

        // Os lançamentos refeitos ficam marcados como ajuste, e devolver depois continua fechando em zero.
        (await a.Banco().Set<Movimento>().AsNoTracking().Where(m => m.EstornoDeId != null).ToListAsync())
            .Should().NotBeEmpty().And.OnlyContain(m => m.Observacao!.StartsWith(Movimento.PrefixoDoAjusteDeForma));
        var devolvida = await balcao.EstornarAsync(id, "Desistiu (fictício)");
        devolvida.Sucesso.Should().BeTrue(devolvida.Mensagem);
        (await ContasAsync(c)).Should().Be((0m, 0m));
        (await balcao.CorrigirDivisaoAsync(new DivisaoCorrigida(id, [Dinheiro(100m), Pix(50m), Em(FormaNoBalcao.CartaoDeCredito, 200m)], [Pix(350m)], "x")))
            .Sucesso.Should().BeFalse("devolvido não se corrige");
    }

    [FatoComBanco]
    public async Task Parte_devolvida_recusa_sem_mudar_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (id, balcao) = await ReceberAsync(c, new ParteInformada(FormaNoBalcao.Pix, 340m), new ParteInformada(FormaNoBalcao.Dinheiro, 10m));
        var devolvida = await balcao.DevolverParteAsync(new DevolucaoParcial(id, 5m, FormaNoBalcao.Pix, "Parte (fictício)", Guid.NewGuid()));
        devolvida.Sucesso.Should().BeTrue(devolvida.Mensagem);
        var antes = await ContasAsync(c);

        var recusa = await balcao.CorrigirDivisaoAsync(new DivisaoCorrigida(id, [Pix(340m), Dinheiro(10m)], [Dinheiro(340m), Pix(10m)], "Ao contrário (fictício)"));
        recusa.Mensagem.Should().Contain("parte devolvida");
        (await balcao.DivisaoAsync(id))!.Impedimento.Should().Contain("parte devolvida");
        (await ContasAsync(c)).Should().Be(antes);
    }

    [FatoComBanco]
    public async Task Conciliado_e_mes_fechado_recusam_sem_mudar_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (id, balcao) = await ReceberAsync(c, new ParteInformada(FormaNoBalcao.Pix, 340m), new ParteInformada(FormaNoBalcao.Dinheiro, 10m));
        var pedido = new DivisaoCorrigida(id, [Pix(340m), Dinheiro(10m)], [Dinheiro(340m), Pix(10m)], "Ao contrário (fictício)");
        var banco = a.Banco();
        var doPix = await banco.Set<Movimento>().SingleAsync(m => m.ContaFinanceiraId == c.Banco);
        doPix.Conciliar(Guid.NewGuid(), new Autor(Guid.NewGuid(), "Fernanda Financeiro"), new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3)));
        await banco.SaveChangesAsync();
        (await balcao.CorrigirDivisaoAsync(pedido)).Mensagem.Should().Contain("conciliado com o extrato");
        (await ContasAsync(c)).Should().Be((340m, 10m));

        banco.Add(FechamentoDeMes.Fechar(2026, 11, new DateOnly(2026, 12, 1), new Autor(Guid.NewGuid(), "Renata Gestora"), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-3))));
        doPix.DesfazerConciliacao();
        await banco.SaveChangesAsync();
        using var escopo = a.Escopos.CreateScope();
        var recusada = await escopo.ServiceProvider.GetRequiredService<IServicoDoBalcao>().CorrigirDivisaoAsync(pedido);
        recusada.Motivo.Should().Be(MotivoDaFalha.PeriodoFechado);
        (await ContasAsync(c)).Should().Be((340m, 10m));
    }

    /// <summary>v114: caixa do dia fechado; o fechamento fica como está e o ajuste entra com a data de hoje.</summary>
    [FatoComBanco]
    public async Task Caixa_ja_fechado_anula_e_relanca_hoje_sem_mexer_no_dia_do_recebimento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (id, balcao) = await ReceberAsync(c, new ParteInformada(FormaNoBalcao.Pix, 340m), new ParteInformada(FormaNoBalcao.Dinheiro, 10m));
        var banco = a.Banco();
        var r = await LidoAsync(a, id);
        var sessao = await banco.Set<SessaoDeCaixa>().SingleAsync(s => s.Id == r.SessaoDeCaixaId);
        sessao.FecharAutomaticamente(110m, new DateTimeOffset(2026, 11, 13, 0, 5, 0, TimeSpan.FromHours(-3))).Should().BeTrue();
        await banco.SaveChangesAsync();
        a.Relogio.Hoje = r.Data.AddDays(2);
        (await balcao.DivisaoAsync(id))!.CaixaFechado.Should().BeTrue();
        var doDia = await a.Banco().Set<Movimento>().Where(m => m.SessaoDeCaixaId == r.SessaoDeCaixaId).SumAsync(m => m.Valor);

        var feita = await balcao.CorrigirDivisaoAsync(new DivisaoCorrigida(id, [Pix(340m), Dinheiro(10m)], [Dinheiro(340m), Pix(10m)], "Ao contrário (fictício)"));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);

        await ConferirAsync(c, id, Dinheiro(340m), Pix(10m));
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(6, "dois originais, duas anulações e dois novos");
        (await a.Banco().Set<Movimento>().Where(m => m.SessaoDeCaixaId == r.SessaoDeCaixaId).SumAsync(m => m.Valor)).Should().Be(doDia, "o caixa fechado não se mexe");
        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, a.Relogio.Hoje, a.Relogio.Hoje));
        rdo.Tabelas.Single(x => x.Titulo == "Recebimentos por forma").Total![1].Should().Be(0m, "o ajuste não é entrada de hoje");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "balcao.divisao-corrigida")).Resumo.Should().Contain("já fechado");
    }

    [FatoComBanco]
    public async Task Desconto_do_comprovante_segue_na_conta_quando_os_lancamentos_sao_refeitos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDaRecepcao.DarDesconto], Guid.NewGuid());
        var recebido = await balcao.ReceberAsync(new PagamentoNoBalcao(c.Agendamento, null, 50m, "Combinado (fictício)",
            [new ParteInformada(FormaNoBalcao.Dinheiro, 200m), new ParteInformada(FormaNoBalcao.Pix, 100m)], true, Guid.NewGuid()));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        Financeiro(a);
        var id = recebido.Valor!.RecebimentoId;

        var feita = await balcao.CorrigirDivisaoAsync(new DivisaoCorrigida(id, [Dinheiro(200m), Pix(100m)], [Em(FormaNoBalcao.CartaoDeDebito, 300m)], "Foi tudo no débito (fictício)"));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);

        var r = await LidoAsync(a, id);
        var conta = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).AsNoTracking().SingleAsync(t => t.Id == r.TituloId);
        (r.Total, conta.Parcelas.Single().ValorBaixado).Should().Be((300m, 350m));
        var novo = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == r.Partes.Single().MovimentoId);
        (novo.Valor, novo.Desconto, novo.ValorPrincipal).Should().Be((300m, 50m, 350m));
    }
}
