using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Notas;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Rodada v84 na prévia: as contas simples e as notas usam o motor sobre os dados fictícios (semente em BalcaoDaPrevia).</summary>
public class ContasENotasDaPreviaTests : ContextoDasTelas
{
    [Fact]
    public async Task A_previa_tem_contas_em_cada_aba_paga_em_um_clique_e_a_nota_ja_importada()
    {
        var contas = Services.GetRequiredService<IContasSimplesNaTela>();
        var pagar = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar));
        pagar.Abas.Should().OnlyContain(a => a.Quantidade >= 6, "a tela precisa de umas 6 contas em cada aba");
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber))).Abas.Should().OnlyContain(a => a.Quantidade >= 6);
        pagar.Linhas.Should().Contain(l => l.TemNota, "a conta da NF-e 123 tem a nota importada");

        var linha = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.Vencidas))).Linhas[0];
        var pago = await contas.PagarAsync(linha.ParcelaId, Guid.NewGuid());
        pago.Ok.Should().BeTrue(pago.Mensagem);
        (await contas.DesfazerAsync(pago.Id!.Value)).Ok.Should().BeTrue();

        var notas = Services.GetRequiredService<INotasFiscaisNaTela>();
        var previa = await notas.PreverAsync([new ArquivoEnviado("nfe-123.xml", NotasDeExemplo.Bytes(NotasDeExemplo.NFe(NotasDeExemplo.Fornecedor, NotasDeExemplo.Clinica, 123, 90m)))]);
        previa.Resultado.Ok.Should().BeTrue(previa.Resultado.Mensagem);
        previa.Previa!.Notas.Single().Acao.Should().Be(AcaoDaImportacao.JaImportada);
        NotasDeExemplo.ChaveNFe(NotasDeExemplo.Fornecedor, 123).Should().Be("35261144555666000181550010000001231000000010", "a chave semeada em BalcaoDaPrevia");
    }
}
