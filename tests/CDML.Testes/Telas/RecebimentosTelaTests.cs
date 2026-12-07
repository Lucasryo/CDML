using Bunit;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v93, adendo A (dono: "tudo perto um do outro"): A clínica › Recebimentos junta as contas do balcão (antes na Tabela do particular),
/// a chave PIX (antes em Integrações) e as contas do banco e do caixa (antes em Cadastros). Sobre a prévia, dados fictícios.
/// </summary>
public class RecebimentosTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Recebimentos> Abrir()
    {
        var t = RenderComponent<Recebimentos>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-formas]").Count == 1);
        return t;
    }

    [Fact]
    public void Mostra_cada_forma_com_a_conta_e_a_situacao_e_as_contas_do_banco_e_do_caixa()
    {
        var t = Abrir();
        t.FindAll("[data-forma]").Select(l => l.GetAttribute("data-forma")).Should().Equal("dinheiro", "pix", "cartoes", "categoria");
        foreach (var linha in t.FindAll("[data-forma]"))
        {
            linha.QuerySelector(".selo")!.TextContent.Trim().Should().BeOneOf(["Pronto", "Falta a conta", "Falta a chave PIX", "Falta a categoria"], "o estado nunca é só a cor");
        }

        t.FindAll("[data-contas] [data-conta]").Should().NotBeEmpty("as contas do banco e do caixa vieram de Cadastros para cá");
        t.FindAll("[data-aviso-do-pacote]").Should().HaveCount(1);
    }

    [Fact]
    public void Trocar_a_conta_dos_cartoes_grava_e_a_linha_fica_pronta()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=trocar-cartoes]").Click());
        Esperar(t, () => t.FindAll("#rc-conta-cartoes").Count == 1);
        var conta = t.FindAll("#rc-conta-cartoes option").Select(o => o.GetAttribute("value")).First(v => !string.IsNullOrEmpty(v));

        // Prova negativa: "Nenhuma" deixa a linha em "Falta a conta".
        NaFila(t, () => t.Find("#rc-conta-cartoes").Change(""));
        NaFila(t, () => t.Find("[data-acao=salvar-recebimento]").Click());
        Esperar(t, () => t.FindAll("#rc-conta-cartoes").Count == 0 && t.FindAll("[data-forma=cartoes] .selo").Count == 1);
        t.Find("[data-forma=cartoes] .selo").TextContent.Trim().Should().Be("Falta a conta");
        t.Find("[data-forma=cartoes]").TextContent.Should().Contain("a recepção não recebe por aqui");

        NaFila(t, () => t.Find("[data-acao=trocar-cartoes]").Click());
        Esperar(t, () => t.FindAll("#rc-conta-cartoes").Count == 1);
        NaFila(t, () => t.Find("#rc-conta-cartoes").Change(conta));
        NaFila(t, () => t.Find("[data-acao=salvar-recebimento]").Click());
        Esperar(t, () => t.FindAll("#rc-conta-cartoes").Count == 0 && t.FindAll("[data-forma=cartoes] .selo").Count == 1);
        t.Find("[data-forma=cartoes] .selo").TextContent.Trim().Should().Be("Pronto");
    }

    [Fact]
    public void Nova_conta_entra_na_lista_e_o_nome_vazio_e_recusado_junto_do_campo()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=nova-conta]").Click());
        Esperar(t, () => t.FindAll("#f-nome").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-conta]").Click());
        Esperar(t, () => t.Markup.Contains("Dê um nome", StringComparison.Ordinal));
        t.FindAll("#f-nome").Should().HaveCount(1, "o nome vazio é recusado junto do campo e o pop-out continua aberto");
        t.FindAll("[data-conta='Banco Fictício Recebimentos']").Should().BeEmpty();

        NaFila(t, () => t.Find("#f-nome").Input("Banco Fictício Recebimentos"));
        NaFila(t, () => t.Find("[data-acao=salvar-conta]").Click());
        Esperar(t, () => t.FindAll("[data-conta='Banco Fictício Recebimentos']").Count == 1);
    }

    [Theory]
    [InlineData("clinica", "configuracao/a-clinica")]
    [InlineData("feriados", "configuracao/a-clinica/horario")]
    [InlineData("pix", "configuracao/a-clinica/recebimentos")]
    [InlineData("whatsapp", null)]
    [InlineData(null, null)]
    public void Integracoes_leva_as_abas_que_sairam_para_A_clinica(string? aba, string? destino) =>
        CDML.Web.Telas.Configuracao.Integracoes.Destino(aba).Should().Be(destino);

    [Fact]
    public void A_alcada_vazia_diz_que_esta_desligada_e_salvar_um_valor_muda_a_frase()
    {
        // TOP 5 item 1 (v117, D11): vazio = sem aprovação, em frase; com valor, a frase diz o limite.
        var t = Abrir();
        Esperar(t, () => t.FindAll("[data-alcada]").Count == 1);
        t.Find("[data-alcada-frase]").TextContent.Should().StartWith("Desligada");
        t.Find("#rc-alcada-valor").Change("25000");
        NaFila(t, () => t.Find("[data-acao=salvar-alcada]").Click());
        Esperar(t, () => t.Find("[data-alcada-frase]").TextContent.StartsWith("Contas a pagar acima de", StringComparison.Ordinal));
        t.Find("[data-alcada-frase]").TextContent.Should().Contain("25.000,00").And.Contain("pedem aprovação");
    }

    [Fact]
    public void A_alcada_negativa_e_recusada_com_a_frase_e_o_zero_desliga_com_o_campo_em_branco()
    {
        // Notas da Qualidade sobre 9913235a: negativo não desliga em silêncio; 0 vale como desligado e o campo volta em branco.
        var t = Abrir();
        Esperar(t, () => t.FindAll("[data-alcada]").Count == 1);
        t.Find("#rc-alcada-valor").Change("25000");
        NaFila(t, () => t.Find("[data-acao=salvar-alcada]").Click());
        Esperar(t, () => t.Find("[data-alcada-frase]").TextContent.StartsWith("Contas a pagar acima de", StringComparison.Ordinal));

        t.Find("#rc-alcada-valor").Change("-5");
        NaFila(t, () => t.Find("[data-acao=salvar-alcada]").Click());
        Esperar(t, () => t.Find("[data-alcada]").TextContent.Contains("Use um valor acima de zero, ou deixe em branco para desligar.", StringComparison.Ordinal));
        t.Find("[data-alcada-frase]").TextContent.Should().Contain("25.000,00", "o negativo não muda nada");

        t.Find("#rc-alcada-valor").Change("0");
        NaFila(t, () => t.Find("[data-acao=salvar-alcada]").Click());
        Esperar(t, () => t.Find("[data-alcada-frase]").TextContent.StartsWith("Desligada", StringComparison.Ordinal));
        t.Find("#rc-alcada-valor").GetAttribute("value").Should().BeNullOrEmpty("o 0 vale como desligado: o campo volta em branco");
    }
}
