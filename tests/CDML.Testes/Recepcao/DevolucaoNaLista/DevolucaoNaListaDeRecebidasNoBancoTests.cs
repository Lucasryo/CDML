using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao.DevolucaoNaLista;

/// <summary>
/// v116 (achado da Qualidade): depois de "Devolver parte", a linha de Contas a receber › Recebidas pegava o movimento da DEVOLUÇÃO
/// como se fosse o recebimento. O Recibo não montava e o Desfazer apontava para a devolução. A linha segue sendo o recebimento, com
/// a devolução mostrada ao lado, e o Desfazer de 1 clique recusa de forma explícita quando a conta já teve devolução. Dados fictícios.
/// </summary>
public class DevolucaoNaListaDeRecebidasNoBancoTests
{
    private static readonly Guid FernandaId = Guid.NewGuid();

    private static void Financeiro(AmbienteComBanco a) =>
        a.Usuario.Entrar("Fernanda Financeiro", [.. DaRecepcao, PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Receber, PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente], FernandaId);

    [FatoComBanco]
    public async Task Depois_de_devolver_parte_a_linha_segue_sendo_o_recebimento_com_o_recibo_e_sem_desfazer_por_engano()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Financeiro(a);
        var balcao = a.Servico<IServicoDoBalcao>();
        var contas = a.Servico<IServicoDasContasSimples>();
        var recebido = (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Valor!;

        var antes = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas))).Linhas.Single();
        antes.Devolvido.Should().Be(0m);
        var movimentoDoRecebimento = antes.MovimentoId!.Value;
        (await a.Banco().Set<Movimento>().SingleAsync(m => m.Id == movimentoDoRecebimento)).Tipo.Should().Be(TipoDeMovimento.Recebimento);

        a.Relogio.Hora = new TimeOnly(10, 3); // a devolução vem depois do recebimento: é o "último" movimento da parcela
        var devolvido = await balcao.DevolverParteAsync(new DevolucaoParcial(recebido.RecebimentoId, 100m, FormaNoBalcao.Dinheiro, "Valor combinado era R$ 250 (fictício)", Guid.NewGuid()));
        devolvido.Sucesso.Should().BeTrue(devolvido.Mensagem);

        var linha = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas))).Linhas.Single();
        linha.MovimentoId.Should().Be(movimentoDoRecebimento, "a linha continua sendo o recebimento, não o movimento da devolução");
        (await a.Banco().Set<Movimento>().SingleAsync(m => m.Id == linha.MovimentoId)).Tipo.Should().Be(TipoDeMovimento.Recebimento);
        linha.Devolvido.Should().Be(100m, "a devolução aparece ao lado");
        linha.PodeDesfazer.Should().BeFalse("o 1 clique não desfaz um recebimento que já teve devolução");

        // O recibo monta pelo movimento da linha (o valor recebido).
        var recibo = await a.Servico<IServicoDeRecibos>().EmitirAsync(linha.MovimentoId!.Value);
        recibo.Sucesso.Should().BeTrue(recibo.Mensagem);

        // O Desfazer, chamado de qualquer jeito, recusa e diz o caminho; nada muda.
        var recusa = await contas.DesfazerAsync(linha.MovimentoId!.Value);
        recusa.Sucesso.Should().BeFalse();
        recusa.Mensagem.Should().Contain("devolução de parte").And.Contain("Estornar");
        (await a.Banco().Set<Movimento>().CountAsync(m => m.EstornoDeId != null)).Should().Be(0, "nenhum estorno por engano");
    }
}
