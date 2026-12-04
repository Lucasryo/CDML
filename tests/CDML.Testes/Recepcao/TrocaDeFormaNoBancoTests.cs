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
/// v112 (ação sem volta do financeiro, item 1), num PostgreSQL de verdade com dados fictícios. Cenário de
/// <see cref="BalcaoNoBancoTests"/>: consulta a R$ 350; gaveta com R$ 100; PIX e cartões caem no banco. Trocar a forma: o lançamento
/// passa para a conta da forma nova, o comprovante e a conta do atendimento ficam, e a trilha guarda de qual forma para qual e o motivo.
/// </summary>
public class TrocaDeFormaNoBancoTests
{
    private static void Financeiro(AmbienteComBanco a) => a.Usuario.Entrar("Fernanda Financeiro", [.. DaRecepcao, PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Estornar], Guid.NewGuid());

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
    }
}
