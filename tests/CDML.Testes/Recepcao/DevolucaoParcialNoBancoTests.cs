using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v106 (dono, 02/12/2026: "estorno parcial para evitar ficar tendo que relançar e ajustar o valor total"), num PostgreSQL de
/// verdade com dados fictícios. Cenário de <see cref="BalcaoNoBancoTests"/>: consulta da profissional R$ 350; gaveta com R$ 100;
/// PIX e cartões caem no banco. Devolver parte: o dinheiro sai na forma escolhida, a baixa e o valor da conta descem juntos e o
/// comprovante vale pelo resto, sem estornar tudo e lançar de novo.
/// </summary>
public class DevolucaoParcialNoBancoTests
{
    private static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Financeiro(AmbienteComBanco a) => a.Usuario.Entrar("Fernanda Financeiro", [.. DaRecepcao, PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente], Guid.NewGuid());

    private static async Task<Titulo> PrincipalAsync(AmbienteComBanco a, Guid ag) =>
        await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(ag) && t.CanceladoEm == null);

    /// <summary>O que entrou menos o que saiu da conta (sem o saldo inicial).</summary>
    private static Task<decimal> MovimentadoAsync(AmbienteComBanco a, Guid conta) =>
        a.Banco().Set<Movimento>().Where(m => m.ContaFinanceiraId == conta).SumAsync(m => m.Valor);

    /// <summary>O caso do dono: pagou R$ 350 no PIX, a conta combinada era R$ 250; devolve R$ 100 em dinheiro, da gaveta.</summary>
    [FatoComBanco]
    public async Task Pix_recebido_devolve_parte_em_dinheiro_a_conta_desce_junto_e_o_comprovante_vale_pelo_resto()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var recebido = (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        var balcao = a.Servico<IServicoDoBalcao>();

        // A recepção sem a permissão de estornar não devolve; o financeiro devolve.
        var pedido = new DevolucaoParcial(recebido.RecebimentoId, 100m, FormaNoBalcao.Dinheiro, "Valor combinado era R$ 250 (fictício)", Guid.NewGuid());
        (await balcao.DevolverParteAsync(pedido)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Financeiro(a);
        (await balcao.DevolverParteAsync(pedido with { Motivo = " " })).Campo.Should().Be("motivo");
        (await balcao.DevolverParteAsync(pedido with { Valor = 350.01m })).Campo.Should().Be("valor");
        (await balcao.DevolverParteAsync(pedido with { Valor = 0m })).Campo.Should().Be("valor");
        var possivel = (await balcao.DevolucaoPossivelAsync(recebido.RecebimentoId))!;
        (possivel.Total, possivel.JaDevolvido, possivel.Resta).Should().Be((350m, 0m, 350m));
        possivel.FormasDoRecebimento.Should().Equal(FormaNoBalcao.Pix);

        var feita = await balcao.DevolverParteAsync(pedido);
        feita.Sucesso.Should().BeTrue(feita.Mensagem);
        feita.Valor.Should().Be(250m);
        (await balcao.DevolverParteAsync(pedido)).Valor.Should().Be(250m, "duplo clique: a mesma chave não devolve duas vezes");
        (await a.Banco().Set<DevolucaoNoBalcao>().CountAsync()).Should().Be(1);

        // O dinheiro: o PIX entrou inteiro no banco; os 100 saíram da gaveta, ligados ao dia e à forma dinheiro.
        (await MovimentadoAsync(a, c.Banco)).Should().Be(350m);
        (await MovimentadoAsync(a, c.Gaveta)).Should().Be(-100m);
        var saida = await a.Banco().Set<Movimento>().SingleAsync(m => m.ContaFinanceiraId == c.Gaveta);
        (saida.Valor, saida.Tipo, saida.EstornoDeId, saida.SessaoDeCaixaId is null).Should().Be((-100m, TipoDeMovimento.Estorno, null, false));
        saida.Observacao.Should().Be(Movimento.ObservacaoDaDevolucaoParcial);

        // A conta do atendimento: 250, quitada (sem saldo a cobrar de novo), com o ajuste na trilha.
        var conta = await PrincipalAsync(a, c.Agendamento);
        (conta.ValorTotal, conta.Parcelas.Single().ValorBaixado).Should().Be((250m, 250m));
        (await a.Banco().Set<AjusteDeValorDoTitulo>().SingleAsync(x => x.TituloId == conta.Id)).Should()
            .Match<AjusteDeValorDoTitulo>(x => x.Valor == -100m && x.Origem == ServicoDoBalcao.OrigemDaDevolucaoParcial);
        Recepcao(a);
        (await balcao.CobrancaAsync(c.Agendamento))!.Impedimento.Should().Be("Este atendimento já foi recebido.");
        (await ExtraDoAtendimentoNoBancoTests.FinalizarAsync(a, c.Agendamento)).Should().BeNull("a devolução é o novo valor combinado: a finalização não cobra a diferença");

        // O comprovante segue válido pelo resto e mostra a devolução.
        Financeiro(a);
        var comprovante = (await balcao.ComprovanteAsync(recebido.RecebimentoId))!;
        (comprovante.Estornado, comprovante.Total, comprovante.Devolvido, comprovante.Liquido).Should().Be((false, 350m, 100m, 250m));
        comprovante.Devolucoes.Single().Forma.Should().Be(FormaNoBalcao.Dinheiro);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "balcao.devolvido-parte")).Should().Be(1);

        // O recibo de IR e os indicadores do particular contam o que o comprovante vale (não o que entrou antes da devolução).
        (await a.Servico<CDML.Aplicacao.Recepcao.Recibos.ILeituraDosPagamentosDoParticular>().DoPacienteNoAnoAsync(c.Paciente, 2026)).Single().Valor.Should().Be(250m);
        (await a.Servico<CDML.Aplicacao.Financeiro.Particular.ILeiturasDoParticular>().IndicadoresAsync(comprovante.Data, comprovante.Data)).Recebido.Should().Be(250m);

        // Com parte devolvida, "devolver tudo" não estorna as formas inteiras de novo (devolveria 450 de 350).
        (await balcao.EstornarAsync(recebido.RecebimentoId, "Tudo")).Campo.Should().Be("recebimento");

        // Nem pelo outro caminho (revisão da Qualidade): o estorno do movimento do PIX por Contas a receber é recusado, e o domínio,
        // como rede, não desfaz mais do que a parcela tem baixado. A conta e o dinheiro ficam como estavam.
        var pix = await a.Banco().Set<Movimento>().SingleAsync(m => m.ContaFinanceiraId == c.Banco && m.Valor == 350m);
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(pix.Id, "Estorno do PIX inteiro (fictício)")).Campo.Should().Be("movimento");
        var titulo = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == conta.Id);
        var aoEstornar = () => titulo.EstornarBaixa(pix, "Rede do domínio", new DateOnly(2026, 11, 12), null, new Autor(Guid.NewGuid(), "Teste"), DateTimeOffset.UtcNow);
        aoEstornar.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("movimento");
        (await MovimentadoAsync(a, c.Banco), await MovimentadoAsync(a, c.Gaveta)).Should().Be((350m, -100m));
        (await PrincipalAsync(a, c.Agendamento)).Parcelas.Single().ValorBaixado.Should().Be(250m);
    }

    /// <summary>Duas devoluções no PIX até zerar: o comprovante vale R$ 0, a conta fica em R$ 0 quitada e nada passa do recebido.</summary>
    /// <summary>
    /// v117 (Q7 e Q2 do teste intensivo de pagamentos): no cartão só volta o que entrou nele (a maquininha não estorna mais do que
    /// passou); e o pedido de devolução da recepção não tira o "Devolver parte" de quem pode devolver: a devolução de parte o atende.
    /// </summary>
    [FatoComBanco]
    public async Task No_cartao_devolve_so_o_que_entrou_nele_e_a_devolucao_de_parte_atende_o_pedido_da_recepcao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var joana = Guid.NewGuid();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, joana);
        var recebido = (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 250m),
            new ParteInformada(FormaNoBalcao.CartaoDeCredito, 100m, Parcelas: 2, Autorizacao: "AB1234")))).Valor!;
        (await a.Servico<IServicoDoBalcao>().PedirEstornoAsync(recebido.RecebimentoId, "Cobrado a mais (fictício)")).Sucesso.Should().BeTrue();
        (await a.Banco().Set<RecebimentoNoBalcao>().SingleAsync(r => r.Id == recebido.RecebimentoId)).EstornoPedido.Should().BeTrue();

        Financeiro(a);
        var balcao = a.Servico<IServicoDoBalcao>();
        var noCredito = await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 150m, FormaNoBalcao.CartaoDeCredito, "Crédito a mais (fictício)", Guid.NewGuid()));
        noCredito.Campo.Should().Be("valor", "no crédito entraram R$ 100: não voltam R$ 150 nele");
        noCredito.Mensagem.Should().Contain("R$ 100,00");
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 60m, FormaNoBalcao.CartaoDeDebito, "Débito (fictício)", Guid.NewGuid())))
            .Campo.Should().Be("valor", "nada entrou no débito");
        (await a.Banco().Set<DevolucaoNoBalcao>().CountAsync()).Should().Be(0, "recusado, nada saiu");

        var feita = await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 100m, FormaNoBalcao.CartaoDeCredito, "Pedido da recepção atendido (fictício)", Guid.NewGuid()));
        feita.Sucesso.Should().BeTrue(feita.Mensagem);
        feita.Valor.Should().Be(250m);
        var r = await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(x => x.Id == recebido.RecebimentoId);
        (r.EstornoPedido, r.Estornado).Should().Be((false, false), "a devolução de parte atendeu o pedido; o comprovante vale pelo resto");
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 0.01m, FormaNoBalcao.CartaoDeCredito, "x", Guid.NewGuid())))
            .Campo.Should().Be("valor", "o crédito já voltou inteiro");
    }

    [FatoComBanco]
    public async Task Devolucoes_somadas_nao_passam_do_recebido_e_podem_zerar_o_comprovante()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var recebido = (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(c.Agendamento,
            new ParteInformada(FormaNoBalcao.Dinheiro, 50m), new ParteInformada(FormaNoBalcao.Pix, 300m)))).Valor!;
        Financeiro(a);
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 100m, FormaNoBalcao.Pix, "PIX lançado a mais", Guid.NewGuid()))).Valor.Should().Be(250m);
        // A forma em dinheiro (50, dentro do que a conta ainda tem baixado) também não se estorna por Contas a receber: o comprovante
        // já teve parte devolvida; o que sobra se devolve por "Devolver parte".
        var dinheiro = await a.Banco().Set<Movimento>().SingleAsync(m => m.ContaFinanceiraId == c.Gaveta && m.Valor == 50m);
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(dinheiro.Id, "Estorno do dinheiro (fictício)")).Campo.Should().Be("movimento");
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 250.01m, FormaNoBalcao.Pix, "x", Guid.NewGuid()))).Campo.Should().Be("valor");
        (await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 250m, FormaNoBalcao.Pix, "Atendimento não feito", Guid.NewGuid()))).Valor.Should().Be(0m);

        (await MovimentadoAsync(a, c.Banco)).Should().Be(-50m, "300 recebidos no PIX − 350 devolvidos no PIX");
        (await MovimentadoAsync(a, c.Gaveta)).Should().Be(50m, "os 50 em dinheiro ficaram na gaveta (a devolução saiu pelo PIX)");
        var conta = await PrincipalAsync(a, c.Agendamento);
        (conta.ValorTotal, conta.Parcelas.Single().ValorBaixado).Should().Be((0m, 0m));
        (await balcao.DevolucaoPossivelAsync(recebido.RecebimentoId))!.Resta.Should().Be(0m);
    }
}
