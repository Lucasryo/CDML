using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.ExtratoEContas;

public class ExtratoEContasAbertasTests
{
    [FatoComBanco]
    public async Task Oferece_a_conta_aberta_e_desfaz_o_que_a_linha_lancou_numa_acao_so()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var fornecedor = await a.ContraparteAsync("Companhia de Água Exemplo", TipoDeContraparte.Fornecedor);
        var vence = new DateOnly(2026, 11, 11);
        var (conta, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Água", null, await a.CategoriaAsync("7.01"), vence, [new ParcelaInformada(803.37m, vence)]));
        var conciliacao = a.Servico<IServicoDeConciliacao>();

        MemoryStream Arquivo() => new(Encoding.UTF8.GetBytes("2026-11-11;-803.37;PAG BOLETO AGUA;FIT1\n"));
        var previa = (await conciliacao.LerExtratoAsync(banco, Arquivo(), "extrato.ofx", FormatoDeExtrato.Ofx)).Valor!;
        (await conciliacao.ConfirmarImportacaoAsync(banco, previa.ChaveDoArquivo, "extrato.ofx", FormatoDeExtrato.Ofx)).Sucesso.Should().BeTrue();

        async Task<LinhaDaConciliacao> Linha() => (await conciliacao.ObterAsync(banco, FiltroDaConciliacao.Todas))!.Linhas.Single();
        var linha = await Linha();
        linha.ContasAbertas.Should().ContainSingle().Which.ParcelaId.Should().Be(parcela);

        // Caminho errado: lança outra despesa. O desfazer leva junto, e a conta de verdade segue em aberto.
        (await conciliacao.LancarAPartirDaLinhaAsync(new LancamentoDaLinha(linha.LinhaId, ComoLancarALinha.AVista, CategoriaId: await a.CategoriaAsync("7.01")))).Sucesso.Should().BeTrue();
        (await Linha()).Lancado!.Criou.Should().Be(OQueALinhaCriou.Lancamento);
        (await conciliacao.DesfazerOLancamentoAsync(linha.LinhaId, " ")).Campo.Should().Be("motivo");
        var desfez = await conciliacao.DesfazerOLancamentoAsync(linha.LinhaId, "Era a conta de água já lançada");
        desfez.Sucesso.Should().BeTrue(desfez.Mensagem);
        var criada = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Origem == OrigemDoTitulo.Conciliacao);
        criada.Cancelado.Should().BeTrue();
        (await a.Banco().Set<Movimento>().Where(m => m.ContaFinanceiraId == banco).SumAsync(m => m.Valor)).Should().Be(0m);
        linha = await Linha();
        linha.Situacao.Should().Be(SituacaoDaLinhaDoExtrato.SemPar);
        linha.ContasAbertas.Should().ContainSingle().Which.ParcelaId.Should().Be(parcela);

        // Caminho certo: paga a conta com a linha; desfazer devolve a conta para em aberto, sem cancelar.
        (await conciliacao.LancarAPartirDaLinhaAsync(new LancamentoDaLinha(linha.LinhaId, ComoLancarALinha.BaixarParcela, ParcelaId: parcela))).Sucesso.Should().BeTrue();
        (await Linha()).Lancado!.Criou.Should().Be(OQueALinhaCriou.BaixaDeConta);
        (await conciliacao.DesfazerOLancamentoAsync(linha.LinhaId, "Linha errada")).Sucesso.Should().BeTrue();
        var agua = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == conta);
        agua.Cancelado.Should().BeFalse();
        agua.Parcelas.Single().ValorBaixado.Should().Be(0m);

        // Quem não devolve pagamento solta o par, mas não desfaz o lançamento.
        (await conciliacao.LancarAPartirDaLinhaAsync(new LancamentoDaLinha(linha.LinhaId, ComoLancarALinha.BaixarParcela, ParcelaId: parcela))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Pessoa Sem Devolução", [PermissoesDoFinanceiro.Conciliar]);
        (await conciliacao.DesfazerOLancamentoAsync(linha.LinhaId, "Teste")).Sucesso.Should().BeFalse();
    }
}
