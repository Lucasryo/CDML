using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao.DesfazerDevolucao;

/// <summary>
/// v118 (Qualidade, A9: "devolveu a mais ou na forma errada e não há desfazer"), num PostgreSQL de verdade com dados fictícios.
/// Consulta de R$ 350 no PIX; devolução errada de R$ 100 em dinheiro. Desfazer repõe o dinheiro na gaveta, a conta e o
/// comprovante, sem apagar nada, uma vez só.
/// </summary>
public class DesfazerDevolucaoNoBancoTests
{
    private static void Financeiro(AmbienteComBanco a) => a.Usuario.Entrar("Fernanda Financeiro",
        [.. DaRecepcao, PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente,
            PermissoesDoFinanceiro.CorrigirFormaDePagamento], Guid.NewGuid());

    private static Task<decimal> MovimentadoAsync(AmbienteComBanco a, Guid conta) =>
        a.Banco().Set<Movimento>().Where(m => m.ContaFinanceiraId == conta).SumAsync(m => m.Valor);

    [FatoComBanco]
    public async Task Desfazer_a_devolucao_repoe_o_dinheiro_a_conta_e_o_comprovante_com_motivo_e_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;
        var id = recebido.RecebimentoId;
        Financeiro(a);
        (await balcao.DevolverParteAsync(new DevolucaoParcial(id, 100m, FormaNoBalcao.Dinheiro, "Valor errado (fictício)", Guid.NewGuid()))).Sucesso.Should().BeTrue();
        var devolucao = await a.Banco().Set<DevolucaoNoBalcao>().AsNoTracking().SingleAsync();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        (await balcao.DesfazerDevolucaoAsync(devolucao.Id, "x")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Financeiro(a);
        (await balcao.DesfazerDevolucaoAsync(devolucao.Id, " ")).Campo.Should().Be("motivo");

        var desfeita = await balcao.DesfazerDevolucaoAsync(devolucao.Id, "Devolvi no comprovante errado (fictício)");
        desfeita.Sucesso.Should().BeTrue(desfeita.Mensagem);
        desfeita.Valor.Should().Be(350m);
        (await balcao.DesfazerDevolucaoAsync(devolucao.Id, "De novo")).Valor.Should().Be(350m, "duplo clique não desfaz duas vezes");

        (await MovimentadoAsync(a, c.Gaveta)).Should().Be(0m);
        (await MovimentadoAsync(a, c.Banco)).Should().Be(350m);
        (await a.Banco().Set<Movimento>().CountAsync(m => m.ContaFinanceiraId == c.Gaveta)).Should().Be(2, "nada se apaga");
        var conta = await a.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas)
            .SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(c.Agendamento) && t.CanceladoEm == null);
        (conta.ValorTotal, conta.Parcelas.Single().ValorBaixado).Should().Be((350m, 350m));
        var comprovante = (await balcao.ComprovanteAsync(id))!;
        (comprovante.Devolvido, comprovante.Liquido, comprovante.Devolucoes.Count).Should().Be((0m, 350m, 0));
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(r => r.Acao == "balcao.devolucao-desfeita")).Motivo
            .Should().Be("Devolvi no comprovante errado (fictício)");

        // A tela do dia mostra as duas linhas, marcadas, e o total volta ao que era; nada mais a desfazer.
        var dia = await a.Servico<IServicoDasEntradasESaidas>().DiaAsync(new FiltroDoDia(comprovante.Data));
        (dia.Entrou, dia.Estornado).Should().Be((350m, 0m));
        var estornos = dia.Lancamentos.Where(l => l.Tipo == TipoDoLancamentoDoDia.Estorno).ToList();
        estornos.Select(l => (l.Valor, l.DevolucaoDesfeita, l.PodeDesfazerDevolucao)).Should().BeEquivalentTo([(100m, true, false), (-100m, false, false)]);
        dia.Lancamentos.Single(l => l.Tipo == TipoDoLancamentoDoDia.Entrada).TeveParteDevolvida.Should().BeFalse();

        // E o comprovante volta a aceitar o que a devolução tinha travado: trocar a forma e devolver certo.
        var troca = await balcao.TrocarFormaAsync(new TrocaDeForma(id, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, "Era débito (fictício)"));
        troca.Sucesso.Should().BeTrue(troca.Mensagem);
        (await balcao.DevolverParteAsync(new DevolucaoParcial(id, 50m, FormaNoBalcao.Dinheiro, "Agora certo (fictício)", Guid.NewGuid()))).Valor.Should().Be(300m);
    }
}
