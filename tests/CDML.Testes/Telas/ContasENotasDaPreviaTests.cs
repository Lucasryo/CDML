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
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber))).Abas.Where(a => a.Aba != AbaDasContas.Vencidas).Should().OnlyContain(a => a.Quantidade >= 6, "v115: não há conta de paciente vencida; a aba Vencidas é só de convênio");
        pagar.Linhas.Should().Contain(l => l.TemNota, "a conta da NF-e 123 tem a nota importada");
        // v123 (R3-11): na demonstração, o mesmo total nas três abas parecia contagem errada; cada aba tem o seu.
        pagar.Abas.Select(a => a.Soma).Should().OnlyHaveUniqueItems("A vencer, Vencidas e Pagas não somam o mesmo");
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber))).Abas.Where(a => a.Quantidade > 0).Select(a => a.Soma).Should().OnlyHaveUniqueItems();
        pagar.Linhas.Should().NotContain(l => l.Quem.Contains("Exemplo", StringComparison.Ordinal), "dado fictício sem \"Exemplo\" no nome");

        var linha = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.Vencidas))).Linhas[0];
        var pago = await contas.PagarAsync(linha.ParcelaId, Guid.NewGuid());
        pago.Ok.Should().BeTrue(pago.Mensagem);
        (await contas.DesfazerAsync(pago.Id!.Value)).Ok.Should().BeTrue();

        var notas = Services.GetRequiredService<INotasFiscaisNaTela>();
        var previa = await notas.PreverAsync([new ArquivoEnviado("nfe-123.xml", NotasDeExemplo.Bytes(NotasDeExemplo.NFe(NotasDeExemplo.Fornecedor, NotasDeExemplo.Clinica, 123, 90m)))]);
        previa.Resultado.Ok.Should().BeTrue(previa.Resultado.Mensagem);
        previa.Previa!.Notas.Single().Acao.Should().Be(AcaoDaImportacao.JaImportada);
        // As notas de exemplo (Shared/CDML/rodada-v84/notas-de-exemplo) têm o destinatário = o CNPJ da clínica da prévia: entram como compra.
        const string ClinicaDaPrevia = "00123456000149";
        var nova = await notas.PreverAsync([new ArquivoEnviado("nfe-200.xml", NotasDeExemplo.Bytes(NotasDeExemplo.NFe(NotasDeExemplo.Fornecedor, ClinicaDaPrevia, 200, 600m,
            [("2026-12-20", 300m), ("2027-01-20", 300m)])))]);
        nova.Previa!.Notas.Single().Acao.Should().Be(AcaoDaImportacao.CriarContaAPagar, nova.Previa.Notas.Single().Motivo);
        var deOutro = await notas.PreverAsync([new ArquivoEnviado("x.xml", NotasDeExemplo.Bytes(NotasDeExemplo.NFe(NotasDeExemplo.Fornecedor, NotasDeExemplo.Outra, 201, 10m)))]);
        deOutro.Previa!.Notas.Single().Motivo.Should().Contain("é o CNPJ da clínica (00.123.456/0001-49");
        NotasDeExemplo.ChaveNFe(NotasDeExemplo.Fornecedor, 123).Should().Be("35261144555666000181550010000001231000000010", "a chave semeada em BalcaoDaPrevia");
    }

    [Fact]
    public async Task O_recibo_formal_sai_da_parcela_recebida_e_da_em_aberto_na_previa()
    {
        var contas = Services.GetRequiredService<IContasSimplesNaTela>();
        var recibos = Services.GetRequiredService<IReciboDaConta>();
        var recebida = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas))).Linhas[0];
        recebida.MovimentoId.Should().NotBeNull("a semente recebe a conta por um movimento");
        var recibo = await recibos.ReciboDoRecebimentoAsync(recebida.MovimentoId!.Value);
        recibo.Should().NotBeNull("a parcela recebida tem o recibo do último recebimento");
        recibo!.Pagador.Should().Be(recebida.Quem);

        var abertas = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber));
        var aberta = abertas.Linhas[0];
        // TOP5 item 5 (v117): o receber não adivinha a forma; sem ela, recusa e não grava nada.
        (aberta.FormaSugeridaId, aberta.FormaSugerida).Should().Be(((Guid?)null, (string?)null));
        var semForma = await contas.PagarAsync(aberta.ParcelaId, Guid.NewGuid());
        (semForma.Ok, semForma.Erro("Forma")).Should().Be((false, "Escolha como o paciente pagou (a forma): nada foi recebido."));
        abertas.Formas.Should().NotBeEmpty("a tela pergunta \"Como pagou?\" com as formas ativas");
        var pago = await contas.PagarAsync(aberta.ParcelaId, Guid.NewGuid(), abertas.Formas[0].Id);
        pago.Ok.Should().BeTrue(pago.Mensagem);
        var naRecebida = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, TamanhoDaPagina: 200))).Linhas.Single(l => l.ParcelaId == aberta.ParcelaId);
        (naRecebida.FormaPaga, naRecebida.ContaPaga is not null, naRecebida.PagoPor is not null).Should().Be((abertas.Formas[0].Nome, true, true),
            "o detalhe da recebida diz a forma, a conta e quem recebeu (D13)");
        (await recibos.ReciboDoRecebimentoAsync(pago.Id!.Value)).Should().NotBeNull("logo depois do 1 clique o recibo já sai");
    }
}
