using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Faturamento.PainelDoFaturamento;

namespace CDML.Testes.Telas;

/// <summary>O Painel do faturamento sobre a prévia (os totais de dados-f1.md), no desenho da v6: destaque, faixas de
/// indicadores com fio, a lista "Hoje", os números por situação e a tabela por convênio.</summary>
public class PainelDoFaturamentoTelaTests : ContextoDasTelas
{
    private const string Prontas = "[data-heroi-faturamento] .destaque__apoio";

    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-heroi-faturamento]").Count == 1);
        return t;
    }

    /// <summary>v117: sem guia pronta não há o que registrar em lote; o botão cheio não aparece.</summary>
    [Fact]
    public void Sem_guia_pronta_o_registrar_em_lote_nao_aparece()
    {
        var original = Services.Last(d => d.ServiceType == typeof(CDML.Web.Contratos.IPainelDoFaturamento));
        Services.AddScoped<CDML.Web.Contratos.IPainelDoFaturamento>(sp => new SemProntas((CDML.Web.Contratos.IPainelDoFaturamento)(original.ImplementationFactory?.Invoke(sp)
            ?? original.ImplementationInstance ?? Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance(sp, original.ImplementationType!))));
        var t = Abrir();
        t.Find(Prontas).TextContent.Should().StartWith("0 ");
        t.FindAll("[data-acao=baixar-em-lote]").Should().BeEmpty();
    }

    private sealed class SemProntas(CDML.Web.Contratos.IPainelDoFaturamento motor) : CDML.Web.Contratos.IPainelDoFaturamento
    {
        public async Task<CDML.Web.Contratos.PainelDoFaturamento> LerAsync(CDML.Web.Contratos.AbaDoPainel aba, CancellationToken ct = default)
        {
            var p = await motor.LerAsync(aba, ct);
            return p with { Ciclo = p.Ciclo.Select(c => c.Situacao == CDML.Dominio.Faturamento.SituacaoDaGuia.Pronta ? c with { Quantidade = 0, Valor = 0m } : c).ToList() };
        }
    }

    [Fact]
    public void Destaque_mostra_o_que_falta_baixar_os_numeros_por_situacao_e_baixar_em_lote()
    {
        var t = Abrir();

        var heroi = t.Find("[data-heroi-faturamento]");
        heroi.ClassList.Should().Contain("destaque", "o que falta baixar é o cartão em destaque da v6");
        heroi.TextContent.Should().Contain("Falta registrar");
        t.Find(Prontas).TextContent.Should().Be("5 guias prontas para registrar");
        heroi.QuerySelector(".valor")!.TextContent.Should().Contain("443").And.Contain(",94");
        heroi.QuerySelector("[data-acao=ver-prontas]")!.GetAttribute("href").Should().Be("faturamento/guias?situacao=pronta");

        // Os quatro totais por situação são números com fio (contagem e valor), cada um com a porta para as guias dele.
        t.FindAll(".barra-ciclo__trecho").Should().BeEmpty("a barra segmentada saiu: a v6 mostra os totais em números");
        var ciclo = t.FindAll("[data-por-situacao] .indicador[data-ciclo]");
        ciclo.Select(s => s.GetAttribute("data-ciclo")).Should().Equal("rascunho", "pronta", "baixada", "paga");
        ciclo[1].TextContent.Should().Contain("Pronta para registrar");
        ciclo[1].QuerySelector("[data-ciclo-conta]")!.TextContent.Should().Be("5");
        ciclo[1].QuerySelector("[data-ciclo-valor]")!.TextContent.Should().Be(Formato.Dinheiro(443.94m));
        ciclo[1].QuerySelector("a")!.GetAttribute("href").Should().Be("faturamento/guias?situacao=pronta");
        ciclo[2].TextContent.Should().Contain("Registrada · aguardando pagamento");
        ciclo[2].QuerySelector("[data-ciclo-conta]")!.TextContent.Should().Be("5");

        t.Find("[data-acao=baixar-em-lote]").GetAttribute("href").Should().Be("faturamento/guias?lote=1");
    }

    [Fact]
    public void Uma_acao_principal_na_tela_Baixar_em_lote_no_cabecalho()
    {
        var t = Abrir();

        var principais = t.FindAll(".botao--principal");
        principais.Should().ContainSingle("uma ação principal por vista");
        principais[0].GetAttribute("data-acao").Should().Be("baixar-em-lote");
        t.Find("header.painel-cab [data-acao=baixar-em-lote]").Should().NotBeNull();
        t.Find("header.painel-cab [data-ajuda-da-tela]").Should().NotBeNull();
        t.Find("header.painel-cab [role=tablist]").ClassList.Should().NotContain("segmentado--abas", "o período é seletor em pílulas");
    }

    [Fact]
    public void Guias_por_convenio_em_tabela_com_o_total_que_fecha()
    {
        var t = Abrir();

        t.FindAll(".rosca__fatia, .rosca-v5__svg").Should().BeEmpty("guias por convênio é tabela, não rosca");
        t.Find("[data-convenio-total]").TextContent.Should().Contain("1.808").And.Contain("18");
        var linhas = t.FindAll("[data-por-convenio] tr[data-convenio]");
        linhas.Should().HaveCount(4);
        linhas[0].TextContent.Should().Contain("Convênio Fictício A").And.Contain("692").And.Contain(",82");
        linhas[0].QuerySelectorAll("td")[1].TextContent.Should().Be("6");
        linhas[0].QuerySelector("a")!.GetAttribute("href").Should().StartWith("faturamento/guias?convenio=");
    }

    [Fact]
    public void Indicadores_de_pendencia_prazo_e_a_receber_de_convenio_levam_as_telas_certas()
    {
        var t = Abrir();

        var pendencia = t.Find("[data-chip-faturamento=pendencia]");
        pendencia.ClassList.Should().Contain("indicador");
        pendencia.TextContent.Should().Contain("Rascunhos com pendência").And.Contain("3 guias · 4 pendências");
        pendencia.QuerySelector(".indicador--vencido .valor").Should().NotBeNull("o número que é problema leva a cor de erro");
        pendencia.QuerySelector("a")!.GetAttribute("href").Should().Be("faturamento/guias?situacao=rascunho&pendencia=1");
        var prazo = t.Find("[data-chip-faturamento=prazo]");
        prazo.TextContent.Should().Contain("Prazo de envio vencido").And.Contain("1 guia");
        prazo.QuerySelector("a")!.GetAttribute("href").Should().Be("faturamento/guias?prazo=vencido");
        var receber = t.Find("[data-chip-faturamento=receber]");
        receber.TextContent.Should().Contain("A receber de convênio").And.Contain("26.107").And.Contain("Ver contas a receber");
        receber.QuerySelector(".indicador--vencido").Should().BeNull("a receber não é problema: fica na cor do texto");
        receber.QuerySelector("a")!.GetAttribute("href").Should().Be("receber?origem=Convenio");
        t.FindAll("[class*=estado-v5__icone], .quadrado-icone").Should().BeEmpty("a v6 tirou o quadrado de ícone colorido");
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
        t.Find("[data-hoje]").ClassList.Should().Contain("tabela-caixa", "a lista Hoje fica numa caixa só, com fio");
    }

    [Fact]
    public void Abas_trocam_o_periodo_do_ciclo_e_dos_convenios_e_o_que_pede_acao_fica()
    {
        var t = Abrir();
        t.Find("[role=tab][aria-selected=true]").TextContent.Should().NotBe("Hoje", "o painel abre no mês corrente");
        t.Find("[data-baixadas-periodo]").TextContent.Should().Contain("Registradas em ").And.Contain("7 guias");

        t.Find("#aba-Hoje").Click();
        Esperar(t, () => t.Find(Prontas).TextContent == "1 guia pronta para registrar");

        t.Find("#aba-Hoje").GetAttribute("aria-selected").Should().Be("true");
        t.Find("[data-baixadas-periodo]").TextContent.Should().Contain("Registradas hoje").And.Contain("Nenhuma guia registrada hoje");
        t.FindAll("tr[data-convenio]").Should().HaveCount(2);
        t.Find("[data-chip-faturamento=pendencia]").TextContent.Should().Contain("3 guias · 4 pendências", "o que pede ação não depende da aba");

        t.Find("#aba-Trinta").Click();
        Esperar(t, () => t.Find("[data-baixadas-periodo]").TextContent.Contains("14 guias", StringComparison.Ordinal));
        t.Find("[data-periodo]").TextContent.Should().Contain(" a ");
    }

    [Fact]
    public void Rascunho_mostra_o_valor_na_lista_Hoje()
    {
        var t = Abrir();
        t.Find("[data-hoje-guia='1236'] .hoje-guias__valor").TextContent.Should().Contain("71,20");
        t.FindAll("[data-hoje-guia] .hoje-guias__valor").Select(v => v.TextContent).Should().NotContain(v => v.Contains('—', StringComparison.Ordinal));
    }
}
