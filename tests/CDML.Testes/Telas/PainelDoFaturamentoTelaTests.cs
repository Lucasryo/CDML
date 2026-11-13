using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Tela = CDML.Web.Telas.Faturamento.PainelDoFaturamento;

namespace CDML.Testes.Telas;

/// <summary>O Painel do faturamento sobre a prévia (os totais de dados-f1.md): herói, ciclo, rosca, chips e a lista "Hoje".</summary>
public class PainelDoFaturamentoTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-heroi-faturamento]").Count == 1);
        return t;
    }

    [Fact]
    public void Heroi_mostra_o_que_falta_baixar_com_a_barra_do_ciclo_e_baixar_em_lote()
    {
        var t = Abrir();

        var heroi = t.Find("[data-heroi-faturamento]");
        heroi.TextContent.Should().Contain("Falta baixar");
        t.Find("[data-guias-prontas]").TextContent.Should().Be("5 guias");
        heroi.QuerySelector(".valor")!.TextContent.Should().Contain("443").And.Contain(",94");
        t.FindAll(".barra-ciclo__trecho").Select(s => s.GetAttribute("data-situacao")).Should().Equal("rascunho", "pronta", "baixada", "paga");
        t.Find("[data-legenda-ciclo]").TextContent.Should().Contain("Pronta para baixar 5").And.Contain("Baixada · aguardando pagamento 5");
        t.Find("[data-acao=baixar-em-lote]").GetAttribute("href").Should().Be("faturamento/guias?lote=1");
    }

    [Fact]
    public void Rosca_das_guias_por_convenio_com_o_total_no_centro()
    {
        var t = Abrir();

        t.Find("[data-rosca-centro]").TextContent.Should().Contain("1.808").And.Contain("18 guias");
        t.FindAll(".rosca__fatia").Should().HaveCount(4);
        var a = t.FindAll("[data-fatia]")[0];
        a.TextContent.Should().Contain("Convênio Fictício A").And.Contain(Formato.Dinheiro(692.82m)).And.Contain("6 guias");
        a.GetAttribute("href").Should().StartWith("faturamento/guias?convenio=");
    }

    [Fact]
    public void Chips_de_pendencia_prazo_e_a_receber_de_convenio_levam_as_telas_certas()
    {
        var t = Abrir();

        var pendencia = t.Find("[data-chip-faturamento=pendencia]");
        pendencia.TextContent.Should().Contain("Rascunhos com pendência").And.Contain("3 guias · 4 pendências");
        t.Find("[data-chip-faturamento=prazo]").TextContent.Should().Contain("Prazo de envio vencido").And.Contain("1 guia");
        var receber = t.Find("[data-chip-faturamento=receber]");
        receber.TextContent.Should().Contain("A receber de convênio").And.Contain("26.107").And.Contain("Ver contas a receber");
        receber.GetAttribute("href").Should().Be("receber?origem=Convenio");
    }

    [Fact]
    public void Hoje_lista_as_guias_que_pedem_acao_com_a_primeira_pendencia_e_Resolver_na_tela_de_guias()
    {
        var t = Abrir();

        t.Find("[data-hoje-contagem]").TextContent.Should().Be("3");
        var primeira = t.Find("[data-hoje-guia='1231']");
        primeira.TextContent.Should().Contain("José Roberto Alves").And.Contain("Convênio Fictício A · Consulta")
            .And.Contain("A carteirinha venceu em 31/10/2026, antes do atendimento");
        primeira.QuerySelector("[data-acao=resolver]")!.GetAttribute("href").Should().StartWith("faturamento/guias?guia=");
        t.Find("[data-hoje-guia='1236']").TextContent.Should().Contain("SP/SADT").And.Contain("2 pendências");
    }

    [Fact]
    public void Abas_trocam_o_periodo_do_ciclo_e_da_rosca_e_o_que_pede_acao_fica()
    {
        var t = Abrir();
        t.Find("[role=tab][aria-selected=true]").TextContent.Should().NotBe("Hoje", "o painel abre no mês corrente");
        t.Find("[data-baixadas-periodo]").TextContent.Should().Contain("Baixadas em ").And.Contain("7 guias");

        t.Find("#aba-Hoje").Click();
        Esperar(t, () => t.Find("[data-guias-prontas]").TextContent == "1 guia");

        t.Find("#aba-Hoje").GetAttribute("aria-selected").Should().Be("true");
        t.Find("[data-baixadas-periodo]").TextContent.Should().Be("Nenhuma guia baixada hoje");
        t.FindAll("[data-fatia]").Should().HaveCount(2);
        t.Find("[data-chip-faturamento=pendencia]").TextContent.Should().Contain("3 guias · 4 pendências", "o que pede ação não depende da aba");

        t.Find("#aba-Trinta").Click();
        Esperar(t, () => t.Find("[data-baixadas-periodo]").TextContent.Contains("14 guias", StringComparison.Ordinal));
        t.Find("[data-periodo]").TextContent.Should().Contain(" a ");
    }

    [Fact]
    public void Rascunho_mostra_o_valor_na_lista_Hoje()
    {
        var t = Abrir();
        t.Find("[data-hoje-guia='1236'] .hoje-v5__valor").TextContent.Should().Contain("71,20");
        t.FindAll("[data-hoje-guia] .hoje-v5__valor").Select(v => v.TextContent).Should().NotContain(v => v.Contains('—', StringComparison.Ordinal));
    }
}
