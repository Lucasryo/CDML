using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v112 (ação sem volta do financeiro, item 1), num PostgreSQL de verdade com dados fictícios. Cenário de
/// <see cref="BalcaoNoBancoTests"/>: consulta a R$ 350; gaveta com R$ 100; PIX e cartões caem no banco. Trocar a forma: o lançamento
/// passa para a conta da forma nova, o comprovante e a conta do atendimento ficam, e a trilha guarda de qual forma para qual e o motivo.
/// </summary>
public class TrocaDeFormaNoBancoTests
{
    private static void Financeiro(AmbienteComBanco a) => a.Usuario.Entrar("Fernanda Financeiro", [.. DaRecepcao, PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente, PermissoesDoFinanceiro.CorrigirFormaDePagamento], Guid.NewGuid());

    private static Task<decimal> MovimentadoAsync(AmbienteComBanco a, Guid conta) =>
        a.Banco().Set<Movimento>().Where(m => m.ContaFinanceiraId == conta).SumAsync(m => m.Valor);

    private static Task<RecebimentoNoBalcao> RecebimentoAsync(AmbienteComBanco a, Guid id) =>
        a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.Id == id);

    /// <summary>Lançado como PIX, o paciente pagou em dinheiro: o valor sai do banco e entra na gaveta do dia, sem devolver nada.</summary>
    [FatoComBanco]
    public async Task Pix_que_era_dinheiro_troca_a_forma_o_lancamento_muda_de_conta_e_o_comprovante_fica()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        var pedido = new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Lançado como PIX; pagou em dinheiro (fictício)");

        // Provas negativas: a recepção sem a permissão não troca; sem motivo, a mesma forma e uma forma que o comprovante não tem são recusadas.
        (await balcao.TrocarFormaAsync(pedido)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Financeiro(a);
        (await balcao.TrocarFormaAsync(pedido with { Motivo = " " })).Campo.Should().Be("motivo");
        (await balcao.TrocarFormaAsync(pedido with { Para = FormaNoBalcao.Pix })).Campo.Should().Be("forma");
        (await balcao.TrocarFormaAsync(pedido with { De = FormaNoBalcao.CartaoDeCredito })).Campo.Should().Be("forma");
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((350m, 0m), "recusada, nada mudou");
        (await RecebimentoAsync(a, recebido.RecebimentoId)).Partes.Single().Forma.Should().Be(FormaNoBalcao.Pix);

        var feita = await balcao.TrocarFormaAsync(pedido);
        feita.Sucesso.Should().BeTrue(feita.Mensagem);

        // O dinheiro: o mesmo lançamento (nenhum novo), agora na gaveta, ligado ao dia do recebimento.
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((0m, 350m));
        var r = await RecebimentoAsync(a, recebido.RecebimentoId);
        var parte = r.Partes.Single();
        (parte.Forma, parte.Valor, r.Total, r.Estornado).Should().Be((FormaNoBalcao.Dinheiro, 350m, 350m, false));
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(1, "troca não é devolução: não nasce lançamento novo");
        var movimento = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == parte.MovimentoId);
        (movimento.ContaFinanceiraId, movimento.Valor, movimento.SessaoDeCaixaId, movimento.Vivo).Should().Be((c.Gaveta, 350m, r.SessaoDeCaixaId, true));

        // A conta do atendimento continua quitada e a trilha guarda a troca com o motivo.
        var conta = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).AsNoTracking().SingleAsync(t => t.Id == r.TituloId);
        (conta.ValorTotal, conta.Parcelas.Single().ValorBaixado).Should().Be((350m, 350m));
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "balcao.forma-trocada");
        trilha.Resumo.Should().Contain("de PIX para dinheiro").And.Contain(r.NumeroFormatado);
        trilha.Motivo.Should().Be("Lançado como PIX; pagou em dinheiro (fictício)");

        // v118 (D3): quem reabre o comprovante vê o que mudou, quem e por quê.
        var correcao = (await balcao.ComprovanteAsync(r.Id))!.Correcoes.Should().ContainSingle().Subject;
        correcao.Frase.Should().StartWith("Forma de pagamento trocada de PIX para dinheiro");
        (correcao.Quem, correcao.Motivo).Should().Be((trilha.UsuarioNome, "Lançado como PIX; pagou em dinheiro (fictício)"));

        // O comprovante mostra a forma nova; e a troca pode ser desfeita com outra troca (ida e volta).
        (await balcao.TrocarFormaAsync(pedido)).Campo.Should().Be("forma", "o comprovante não tem mais nada em PIX");
        (await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Dinheiro, FormaNoBalcao.CartaoDeDebito, "Era débito (fictício)"))).Sucesso.Should().BeTrue();
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((350m, 0m));
        (await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync()).SessaoDeCaixaId.Should().BeNull("cartão não é da gaveta");
    }

    [FatoComBanco]
    public async Task Comprovante_com_parte_devolvida_ou_devolvido_inteiro_nao_troca_a_forma()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 100m, FormaNoBalcao.Pix, "Valor combinado era R$ 250 (fictício)", Guid.NewGuid()))).Sucesso.Should().BeTrue();

        var troca = new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, "Era débito (fictício)");
        var recusada = await balcao.TrocarFormaAsync(troca);
        (recusada.Sucesso, recusada.Campo).Should().Be((false, "forma"));
        recusada.Mensagem.Should().Contain("já teve parte devolvida");
        (await RecebimentoAsync(a, recebido.RecebimentoId)).Partes.Single().Forma.Should().Be(FormaNoBalcao.Pix);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "balcao.forma-trocada")).Should().Be(0);
        // v117 (LQ1): a lista do dia marca o comprovante, e a tela deixa de oferecer "Trocar a forma" (que só traria a recusa).
        var dia = await a.Servico<IServicoDasEntradasESaidas>().DiaAsync(new FiltroDoDia(a.Relogio.Hoje));
        dia.Lancamentos.Where(l => l.RecebimentoId == recebido.RecebimentoId && l.Tipo == TipoDoLancamentoDoDia.Entrada)
            .Should().NotBeEmpty().And.OnlyContain(l => l.TeveParteDevolvida);
    }

    /// <summary>Revisão da Qualidade: cada forma entra uma vez no comprovante. O dividido que já tem a forma de destino não troca.</summary>
    [FatoComBanco]
    public async Task Comprovante_dividido_nao_fica_com_duas_partes_na_mesma_forma_e_a_outra_parte_nao_e_tocada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 100m), new ParteInformada(FormaNoBalcao.Pix, 250m)))).Valor!;
        Financeiro(a);

        var recusada = await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Era tudo em dinheiro (fictício)"));
        (recusada.Sucesso, recusada.Campo).Should().Be((false, "forma"));
        recusada.Mensagem.Should().Contain("já tem valor em dinheiro");
        (await RecebimentoAsync(a, recebido.RecebimentoId)).Partes.OrderBy(p => p.Valor).Select(p => (p.Forma, p.Valor)).Should()
            .Equal((FormaNoBalcao.Dinheiro, 100m), (FormaNoBalcao.Pix, 250m));
        (await MovimentadoAsync(a, c.Gaveta), await MovimentadoAsync(a, c.Banco)).Should().Be((100m, 250m));

        // PIX para débito é aceita; a parte do dinheiro e o lançamento dela ficam como estavam.
        (await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, "Era débito (fictício)"))).Sucesso.Should().BeTrue();
        var r = await RecebimentoAsync(a, recebido.RecebimentoId);
        r.Partes.OrderBy(p => p.Valor).Select(p => (p.Forma, p.Valor)).Should().Equal((FormaNoBalcao.Dinheiro, 100m), (FormaNoBalcao.CartaoDeDebito, 250m));
        var idDoDinheiro = r.Partes.Single(p => p.Forma == FormaNoBalcao.Dinheiro).MovimentoId;
        var doDinheiro = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == idDoDinheiro);
        (doDinheiro.ContaFinanceiraId, doDinheiro.Valor, doDinheiro.SessaoDeCaixaId).Should().Be((c.Gaveta, 100m, r.SessaoDeCaixaId));
        (await MovimentadoAsync(a, c.Gaveta), await MovimentadoAsync(a, c.Banco)).Should().Be((100m, 250m));
    }

    /// <summary>
    /// Revisão da Qualidade: a recusa não deixa nada mudado, nem depois de outra ação bem-sucedida no MESMO serviço (a parte não
    /// pode trocar de forma sozinha, sem o lançamento e sem a trilha).
    /// </summary>
    [FatoComBanco]
    public async Task Lancamento_conciliado_com_o_extrato_nao_troca_e_nada_fica_mudado_depois_de_outra_acao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);
        var banco = a.Banco();
        var lancamento = await banco.Set<Movimento>().SingleAsync();
        var formaAntes = lancamento.FormaDePagamentoId;
        lancamento.Conciliar(Guid.NewGuid(), new Autor(Guid.NewGuid(), "Fernanda Financeiro"), new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3)));
        await banco.SaveChangesAsync();

        var recusada = await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Era dinheiro (fictício)"));
        (recusada.Sucesso, recusada.Campo).Should().Be((false, "forma"));
        recusada.Mensagem.Should().Contain("conciliado com o extrato");

        // Outra ação que grava, no mesmo serviço: a devolução de parte. Depois dela, a forma e a conta continuam as antigas.
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 50m, FormaNoBalcao.Pix, "Valor a mais (fictício)", Guid.NewGuid()))).Sucesso.Should().BeTrue();
        (await RecebimentoAsync(a, recebido.RecebimentoId)).Partes.Single().Forma.Should().Be(FormaNoBalcao.Pix);
        var depois = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == lancamento.Id);
        (depois.ContaFinanceiraId, depois.FormaDePagamentoId, depois.SessaoDeCaixaId).Should().Be((c.Banco, formaAntes, null));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "balcao.forma-trocada")).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Recebimento_de_mes_fechado_nao_troca_a_forma()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);
        var banco = a.Banco();
        banco.Add(FechamentoDeMes.Fechar(2026, 11, new DateOnly(2026, 12, 1), new Autor(Guid.NewGuid(), "Renata Gestora"), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-3))));
        await banco.SaveChangesAsync();

        // Outro escopo, como na tela (uma operação, um serviço): o serviço lê os meses fechados uma vez por vida.
        using var escopo = a.Escopos.CreateScope();
        var recusada = await escopo.ServiceProvider.GetRequiredService<IServicoDoBalcao>()
            .TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Era dinheiro (fictício)"));
        (recusada.Sucesso, recusada.Motivo).Should().Be((false, MotivoDaFalha.PeriodoFechado));
        (await RecebimentoAsync(a, recebido.RecebimentoId)).Partes.Single().Forma.Should().Be(FormaNoBalcao.Pix);
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((350m, 0m));
    }

    /// <summary>
    /// Duas gravações ao mesmo tempo no mesmo lançamento (dois contextos): quem grava depois é recusado. Aqui a devolução do
    /// comprovante chega primeiro e a troca, que tinha lido o lançamento antes, não leva o original para a conta dos cartões.
    /// </summary>
    [FatoComBanco]
    public async Task Troca_que_leu_o_lancamento_antes_de_uma_devolucao_e_recusada_e_nada_fica_em_conta_errada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);

        // O outro contexto lê o lançamento (como a troca faria) antes de a devolução gravar.
        using var escopo = a.Escopos.CreateScope();
        var outro = escopo.ServiceProvider.GetRequiredService<CDML.Infraestrutura.Persistencia.BancoCdml>();
        var lido = await outro.Set<Movimento>().SingleAsync();
        var contaAntes = lido.ContaFinanceiraId;

        (await balcao.EstornarAsync(recebido.RecebimentoId, "Cobrança indevida (fictício)")).Sucesso.Should().BeTrue();

        lido.CorrigirFormaEConta(c.Gaveta, lido.FormaDePagamentoId, null);
        var gravar = () => outro.SaveChangesAsync();
        await gravar.Should().ThrowAsync<DbUpdateConcurrencyException>("o lançamento mudou depois de lido: a segunda gravação não passa");

        var original = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == lido.Id);
        (original.ContaFinanceiraId, original.Vivo).Should().Be((contaAntes, false));
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((0m, 0m), "a devolução zera a conta do PIX e nada foi parar na gaveta");
    }

    /// <summary>E o contrário: a troca grava primeiro; a conciliação que tinha lido o lançamento antes é recusada.</summary>
    [FatoComBanco]
    public async Task Conciliacao_que_leu_o_lancamento_antes_da_troca_e_recusada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);
        using var escopo = a.Escopos.CreateScope();
        var outro = escopo.ServiceProvider.GetRequiredService<CDML.Infraestrutura.Persistencia.BancoCdml>();
        var lido = await outro.Set<Movimento>().SingleAsync();

        var feita = await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Era dinheiro (fictício)"));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);

        lido.Conciliar(Guid.NewGuid(), new Autor(Guid.NewGuid(), "Fernanda Financeiro"), new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3)));
        var gravar = () => outro.SaveChangesAsync();
        await gravar.Should().ThrowAsync<DbUpdateConcurrencyException>();
        var depois = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == lido.Id);
        (depois.ContaFinanceiraId, depois.Conciliado).Should().Be((c.Gaveta, false));
        depois.Observacao.Should().Contain("Forma trocada");
    }

    [FatoComBanco]
    public async Task Dinheiro_de_caixa_fechado_vira_pix_saindo_da_gaveta_de_hoje()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 350m, 350m)))).Valor!;
        Financeiro(a);
        var r = await RecebimentoAsync(a, recebido.RecebimentoId);
        var banco = a.Banco();
        (await banco.Set<SessaoDeCaixa>().SingleAsync(s => s.Id == r.SessaoDeCaixaId))
            .FecharAutomaticamente(450m, new DateTimeOffset(2026, 11, 13, 0, 5, 0, TimeSpan.FromHours(-3)));
        await banco.SaveChangesAsync();
        a.Relogio.Hoje = r.Data.AddDays(2);

        var feita = await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Dinheiro, FormaNoBalcao.Pix, "Era PIX (fictício)"));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((350m, 0m));
        var hoje = a.Relogio.Hoje;
        var anulacao = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Valor == -350m);
        (anulacao.Data, anulacao.SessaoDeCaixaId == r.SessaoDeCaixaId).Should().Be((hoje, false));
        (await RecebimentoAsync(a, recebido.RecebimentoId)).Partes.Single().Forma.Should().Be(FormaNoBalcao.Pix);
    }

    /// <summary>Revisão da Qualidade: o ajuste feito no ano seguinte não leva o pagamento para a DMED do ano seguinte.</summary>
    [FatoComBanco]
    public async Task Troca_com_caixa_fechado_no_ano_seguinte_mantem_a_dmed_no_ano_do_pagamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);
        var r = await RecebimentoAsync(a, recebido.RecebimentoId);
        var banco = a.Banco();
        (await banco.Set<SessaoDeCaixa>().SingleAsync(s => s.Id == r.SessaoDeCaixaId))
            .FecharAutomaticamente(100m, new DateTimeOffset(2026, 11, 13, 0, 5, 0, TimeSpan.FromHours(-3)));
        await banco.SaveChangesAsync();
        a.Relogio.Hoje = new DateOnly(2027, 1, 5);

        var feita = await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Era dinheiro (fictício)"));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);

        a.Usuario.Entrar("Fernanda Financeiro", [.. UsuarioFalso.TodasAsPermissoes], Guid.NewGuid());
        var dmed = a.Servico<CDML.Aplicacao.Financeiro.Dmed.IServicoDaDmed>();
        ((await dmed.ConferirAsync(2026)).Total, (await dmed.ConferirAsync(2027)).Total).Should().Be((350m, 0m));
    }

    /// <summary>v114: caixa do dia fechado não recusa; o fechamento fica como está e o ajuste entra com a data de hoje.</summary>
    [FatoComBanco]
    public async Task Caixa_ja_fechado_troca_com_ajuste_na_data_de_hoje_e_o_dia_do_recebimento_conta_uma_vez()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        Financeiro(a);
        var banco = a.Banco();
        var r = await RecebimentoAsync(a, recebido.RecebimentoId);
        var sessao = await banco.Set<SessaoDeCaixa>().SingleAsync(s => s.Id == r.SessaoDeCaixaId);
        sessao.FecharAutomaticamente(100m, new DateTimeOffset(2026, 11, 13, 0, 5, 0, TimeSpan.FromHours(-3))).Should().BeTrue();
        await banco.SaveChangesAsync();
        a.Relogio.Hoje = r.Data.AddDays(2);

        var feita = await balcao.TrocarFormaAsync(new TrocaDeForma(recebido.RecebimentoId, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Era dinheiro (fictício)"));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);
        var depois = await RecebimentoAsync(a, recebido.RecebimentoId);
        depois.Partes.Single().Forma.Should().Be(FormaNoBalcao.Dinheiro);
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((0m, 350m));
        var movimentos = await a.Banco().Set<Movimento>().AsNoTracking().ToListAsync();
        movimentos.Should().HaveCount(3).And.OnlyContain(m => m.Observacao!.StartsWith(Movimento.ObservacaoDoAjusteDeForma));
        movimentos.Single(m => m.Id == depois.Partes.Single().MovimentoId).SessaoDeCaixaId.Should().NotBe(r.SessaoDeCaixaId);

        // O RDO do dia do recebimento segue com os R$ 350, agora em dinheiro; o do dia do ajuste não ganha entrada.
        async Task<object?> RecebidoAsync(DateOnly dia) => (await a.Servico<CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios>()
                .GerarAsync(new CDML.Aplicacao.Analise.Relatorios.PedidoDeRelatorio(CDML.Aplicacao.Analise.Relatorios.TipoDeRelatorio.Rdo, dia, dia)))
            .Tabelas.Single(x => x.Titulo == "Recebimentos por forma").Total![1];
        (await RecebidoAsync(r.Data), await RecebidoAsync(a.Relogio.Hoje)).Should().Be(((object?)350m, (object?)0m));

        // Devolver depois continua funcionando: o dinheiro sai da gaveta, onde ele passou a estar.
        var devolvida = await balcao.EstornarAsync(recebido.RecebimentoId, "Desistiu (fictício)");
        devolvida.Sucesso.Should().BeTrue(devolvida.Mensagem);
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((0m, 0m));
    }
}
