using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>Os componentes que a v6 trouxe com o Painel: cartão em destaque, "O sistema notou" e o "?" da tela.</summary>
public class ComponentesDaV6Tests : ContextoDasTelas
{
    // ---------- Cartão em destaque ----------
    [Fact]
    public void Cartao_em_destaque_mostra_rotulo_valor_com_RS_separado_apoio_variacao_e_tendencia()
    {
        var c = RenderComponent<CartaoEmDestaque>(p => p
            .Add(x => x.Rotulo, "Recebido em novembro").Add(x => x.Quantia, 4776.28m).Add(x => x.Apoio, "de R$ 21.955,47 previstos")
            .Add(x => x.Variacao, "R$ 1.194,07 abaixo do previsto").Add(x => x.TomDaVariacao, "ruim")
            .Add(x => x.Tendencia, [0m, 100m, 250m]).Add(x => x.TendenciaPrevista, [50m, 200m, 400m, 500m])
            .Add(x => x.DescricaoDaTendencia, "Recebido R$ 250,00 até hoje.")
            .Add(x => x.Acoes, "<a href=\"fluxo\">Ver fluxo</a>"));

        var secao = c.Find("section.destaque");
        c.Find("#" + secao.GetAttribute("aria-labelledby")).TextContent.Should().Be("Recebido em novembro");
        c.Find(".valor--destaque .valor__moeda").TextContent.Should().Be("R$", "o R$ é um trecho à parte, em cinza");
        c.Find(".valor--destaque .valor__int").TextContent.Should().Be("4.776");
        c.Find(".destaque__apoio").TextContent.Should().Be("de R$ 21.955,47 previstos");
        c.Find("[data-destaque-variacao] .variacao--ruim").TextContent.Should().Contain("abaixo do previsto");
        c.Find("[data-destaque-tendencia]").GetAttribute("aria-label").Should().Be("Recebido R$ 250,00 até hoje.");
        c.FindAll("polyline.destaque__linha").Should().HaveCount(2, "a prevista tracejada e a realizada");
        c.Find("polyline.destaque__linha--realizada").GetAttribute("points")!.Split(' ').Should().HaveCount(3, "um ponto por valor realizado");
        c.Find("polyline.destaque__linha--prevista").GetAttribute("points").Should().EndWith("160,4", "o maior valor previsto toca o topo, no fim do período");
        c.Find(".destaque__lado a").TextContent.Should().Be("Ver fluxo");
    }

    [Fact]
    public void Cartao_em_destaque_sem_variacao_e_sem_serie_deixa_o_lugar_vazio()
    {
        var c = RenderComponent<CartaoEmDestaque>(p => p.Add(x => x.Rotulo, "Recebido hoje").Add(x => x.Quantia, 0m).Add(x => x.Tendencia, [10m]));

        c.FindAll("[data-destaque-variacao]").Should().BeEmpty("variação que o motor não deu não aparece");
        c.FindAll("[data-destaque-tendencia]").Should().BeEmpty("um ponto só não é tendência");
        c.FindAll(".destaque__apoio").Should().BeEmpty();
        c.Find(".valor--destaque").TextContent.Should().Contain("0,00");
    }

    [Fact]
    public void Cartao_em_destaque_le_cada_dia_da_tendencia_no_cursor_e_nas_setas()
    {
        var c = RenderComponent<CartaoEmDestaque>(p => p
            .Add(x => x.Rotulo, "Recebido").Add(x => x.Quantia, 250m)
            .Add(x => x.Tendencia, [0m, 100m, 250m]).Add(x => x.TendenciaPrevista, [50m, 200m, 400m, 500m])
            .Add(x => x.LeituraDosDias, ["dia 1", "dia 2", "dia 3", "dia 4"]));

        var svg = c.Find("[data-destaque-tendencia]");
        svg.GetAttribute("tabindex").Should().Be("0", "a linha entra na ordem do Tab para ser lida pelo teclado");
        svg.GetAttribute("aria-label").Should().EndWith("Setas esquerda e direita leem cada dia.");
        c.Find("[data-destaque-leitura]").GetAttribute("role").Should().Be("status");
        c.Find("[data-destaque-leitura]").TextContent.Should().BeEmpty();
        c.FindAll(".destaque__alvo").Should().HaveCount(4);

        c.FindAll(".destaque__alvo")[1].TriggerEvent("onmouseenter", new MouseEventArgs());
        c.Find("[data-destaque-leitura]").TextContent.Should().Be("dia 2");
        c.FindAll(".destaque__cursor").Should().ContainSingle();
        c.Find("[data-destaque-tendencia]").TriggerEvent("onmouseleave", new MouseEventArgs());
        c.Find("[data-destaque-leitura]").TextContent.Should().BeEmpty();

        c.Find("[data-destaque-tendencia]").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        c.Find("[data-destaque-leitura]").TextContent.Should().Be("dia 3", "a primeira seta começa em hoje: o último ponto realizado");
        c.Find("[data-destaque-tendencia]").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        c.Find("[data-destaque-leitura]").TextContent.Should().Be("dia 2");
        c.Find("[data-destaque-tendencia]").KeyDown(new KeyboardEventArgs { Key = "End" });
        c.Find("[data-destaque-leitura]").TextContent.Should().Be("dia 4");
        c.Find("[data-destaque-tendencia]").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        c.Find("[data-destaque-leitura]").TextContent.Should().Be("dia 4", "não passa do fim");
        c.Find("[data-destaque-tendencia]").KeyDown(new KeyboardEventArgs { Key = "Home" });
        c.Find("[data-destaque-leitura]").TextContent.Should().Be("dia 1");
        c.Find("[data-destaque-tendencia]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        c.Find("[data-destaque-leitura]").TextContent.Should().BeEmpty();
    }

    [Fact]
    public void Cartao_em_destaque_sem_leitura_dos_dias_a_linha_e_so_desenho()
    {
        var c = RenderComponent<CartaoEmDestaque>(p => p.Add(x => x.Rotulo, "Recebido").Add(x => x.Quantia, 1m).Add(x => x.Tendencia, [0m, 1m]));

        c.Find("[data-destaque-tendencia]").HasAttribute("tabindex").Should().BeFalse();
        c.FindAll(".destaque__alvo, [data-destaque-leitura]").Should().BeEmpty();
    }

    // ---------- Detalhe no lugar (o gatilho de um pop-out de número) ----------
    private sealed class Casca : ComponentBase
    {
        public bool Aberto { get; private set; }
        public int Alternou { get; private set; }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b)
        {
            b.OpenComponent<DetalheNoLugar>(0);
            b.AddAttribute(1, nameof(DetalheNoLugar.Aberto), Aberto);
            b.AddAttribute(2, nameof(DetalheNoLugar.AoAlternar), EventCallback.Factory.Create(this, () => { Aberto = !Aberto; Alternou++; }));
            b.AddAttribute(3, nameof(DetalheNoLugar.Rotulo), "Títulos vencidos");
            b.AddAttribute(4, nameof(DetalheNoLugar.RotuloDoGatilho), "R$ 80,00 vencidos: ver os títulos");
            b.AddAttribute(5, nameof(DetalheNoLugar.Chave), "vencido");
            b.AddAttribute(6, nameof(DetalheNoLugar.Gatilho), (RenderFragment)(g => g.AddContent(0, "R$ 80,00")));
            b.AddAttribute(7, nameof(DetalheNoLugar.ChildContent), (RenderFragment)(g => g.AddMarkupContent(0, "<a href=\"receber\">Abrir</a>")));
            b.CloseComponent();
        }
    }

    [Fact]
    public void Detalhe_no_lugar_abre_no_clique_com_rotulos_e_aria_expanded()
    {
        var c = RenderComponent<Casca>();
        var gatilho = c.Find("button.detalhe-lugar__gatilho");
        gatilho.GetAttribute("aria-expanded").Should().Be("false");
        gatilho.GetAttribute("aria-haspopup").Should().Be("dialog");
        gatilho.GetAttribute("aria-label").Should().Be("R$ 80,00 vencidos: ver os títulos");
        c.FindAll("[data-popout-detalhe], [data-clique-fora]").Should().BeEmpty();

        gatilho.Click();

        c.Find("button.detalhe-lugar__gatilho").GetAttribute("aria-expanded").Should().Be("true");
        var pop = c.Find("[data-popout-detalhe=vencido]");
        pop.GetAttribute("role").Should().Be("dialog");
        pop.GetAttribute("aria-label").Should().Be("Títulos vencidos");
        pop.QuerySelector("a")!.TextContent.Should().Be("Abrir");
        pop.QuerySelector("button.popout__fechar").Should().NotBeNull();
        c.Find("[data-clique-fora]").GetAttribute("tabindex").Should().Be("-1");
    }

    [Theory]
    [InlineData("esc-no-gatilho")]
    [InlineData("esc-no-popout")]
    [InlineData("clique-fora")]
    [InlineData("fechar")]
    public void Detalhe_no_lugar_fecha_e_devolve_o_foco_ao_gatilho(string como)
    {
        var c = RenderComponent<Casca>();
        c.Find("button.detalhe-lugar__gatilho").Click();

        switch (como)
        {
            case "esc-no-gatilho": c.Find("button.detalhe-lugar__gatilho").KeyDown(new KeyboardEventArgs { Key = "Escape" }); break;
            case "esc-no-popout": c.Find("[data-popout-detalhe]").KeyDown(new KeyboardEventArgs { Key = "Escape" }); break;
            case "clique-fora": c.Find("[data-clique-fora]").Click(); break;
            default: c.Find(".popout__fechar").Click(); break;
        }

        c.FindAll("[data-popout-detalhe], [data-clique-fora]").Should().BeEmpty();
        c.Instance.Alternou.Should().Be(2, "abriu uma vez e fechou uma vez");
        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public void Detalhe_no_lugar_fechado_Esc_nao_faz_nada()
    {
        var c = RenderComponent<Casca>();
        c.Find("button.detalhe-lugar__gatilho").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        c.Instance.Alternou.Should().Be(0);
    }

    [Fact]
    public void Indicador_sem_detalhe_e_so_leitura_e_com_detalhe_vira_o_gatilho_inteiro()
    {
        var simples = RenderComponent<Indicador>(p => p.Add(x => x.Rotulo, "A pagar hoje").Add(x => x.Apoio, "3 contas").AddChildContent("R$ 10,00"));
        simples.FindAll("button").Should().BeEmpty();
        simples.Find(".indicador .indicador__rotulo").TextContent.Should().Be("A pagar hoje");

        var com = RenderComponent<Indicador>(p => p.Add(x => x.Rotulo, "A pagar hoje").Add(x => x.Apoio, "3 contas").AddChildContent("R$ 10,00")
            .Add(x => x.Chave, "pagar").Add(x => x.RotuloDoDetalhe, "Contas que vencem hoje").Add(x => x.Aberto, true).Add(x => x.Detalhe, "<p>lista</p>"));
        var gatilho = com.Find(".indicador button.indicador__gatilho");
        gatilho.TextContent.Should().Contain("A pagar hoje").And.Contain("R$ 10,00").And.Contain("3 contas");
        gatilho.GetAttribute("aria-expanded").Should().Be("true");
        gatilho.HasAttribute("aria-label").Should().BeFalse("o nome do botão é o próprio conteúdo: rótulo, valor e apoio");
        com.Find("[data-popout-detalhe=pagar]").GetAttribute("aria-label").Should().Be("Contas que vencem hoje");
        com.Find("[data-popout-detalhe=pagar]").TextContent.Should().Contain("lista");
    }

    // ---------- O sistema notou ----------
    [Fact]
    public void O_sistema_notou_escreve_a_frase_com_os_numeros_em_destaque()
    {
        var c = RenderComponent<OSistemaNotou>(p => p.Add(x => x.Trechos,
            [new TrechoNotado("Há ", false), new TrechoNotado("R$ 300,00", true), new TrechoNotado(" a receber em atraso, em ", false), new TrechoNotado("3 títulos", true), new TrechoNotado(".", false)]));

        c.Find("[data-notou] h2").TextContent.Should().Be("O sistema notou");
        c.Find(".notou__frase").TextContent.Should().Be("Há R$ 300,00 a receber em atraso, em 3 títulos.");
        c.FindAll(".notou__frase mark").Select(m => m.TextContent).Should().Equal("R$ 300,00", "3 títulos");
        c.Markup.Should().NotContainAny("IA", "inteligência", "previsão");
    }

    [Fact]
    public void O_sistema_notou_sem_frase_nao_desenha_nada()
    {
        RenderComponent<OSistemaNotou>().Markup.Trim().Should().BeEmpty();
        RenderComponent<OSistemaNotou>(p => p.Add(x => x.Trechos, [])).Markup.Trim().Should().BeEmpty("sem dado suficiente o bloco não aparece");
    }

    [Fact]
    public void O_sistema_notou_numera_as_marcas_para_o_marca_texto_passar_uma_por_vez()
    {
        var c = RenderComponent<OSistemaNotou>(p => p.Add(x => x.Trechos,
            [new TrechoNotado("Há ", false), new TrechoNotado("R$ 300,00", true), new TrechoNotado(" em ", false), new TrechoNotado("3 títulos", true), new TrechoNotado(".", false)]));
        c.FindAll(".notou__frase mark").Select(m => m.GetAttribute("style")).Should().Equal("--k: 0", "--k: 1");
    }

    // ---------- A linha se desenha (D5) ----------
    [Fact]
    public void Linha_de_tendencia_tem_o_ponto_de_hoje_e_pede_o_desenho_uma_vez_por_serie()
    {
        var c = RenderComponent<LinhaDeTendencia>(p => p.Add(x => x.Realizada, [0m, 100m, 250m]).Add(x => x.Prevista, [50m, 200m, 400m, 500m]).Add(x => x.Descricao, "Recebido R$ 250,00."));
        var ponto = c.Find("circle[data-anima-linha=ponto]");
        ponto.GetAttribute("cx").Should().Be(c.Find("polyline[data-anima-linha=realizado]").GetAttribute("points")!.Split(' ').Last().Split(',')[0], "o ponto fica no fim do realizado: hoje");
        c.FindAll("polyline.destaque__linha--prevista[data-anima-linha]").Should().BeEmpty("o previsto não se move");
        JSInterop.Invocations.Where(i => i.Identifier == "cdmlAnima.numeros.desenharLinha").Select(i => i.Arguments[1]).Should().Equal(["Recebido R$ 250,00."]);

        c.SetParametersAndRender(p => p.Add(x => x.Descricao, "Recebido R$ 250,00."));
        JSInterop.Invocations.Count(i => i.Identifier == "cdmlAnima.numeros.desenharLinha").Should().Be(1, "redesenhar a mesma série não pede o desenho de novo");
        c.SetParametersAndRender(p => p.Add(x => x.Realizada, [0m, 100m, 300m]).Add(x => x.Descricao, "Recebido R$ 300,00."));
        JSInterop.Invocations.Count(i => i.Identifier == "cdmlAnima.numeros.desenharLinha").Should().Be(2, "série nova: o JS decide se já desenhou nesta visita");
    }

    [Fact]
    public void Grafico_de_linha_marca_o_que_se_desenha_e_deixa_o_previsto_parado()
    {
        var g = RenderComponent<GraficoLinha>(p => p.Add(x => x.Realizado, [10m, 20m, 30m]).Add(x => x.Previsto, [10m, 25m, 40m, 55m]).Add(x => x.Marcador, 2).Add(x => x.Etiqueta, "hoje").Add(x => x.Descricao, "Saldo"));
        g.FindAll("[data-anima-linha]").Select(e => e.GetAttribute("data-anima-linha")).Should().BeEquivalentTo(["area", "realizado", "ponto", "etiqueta"]);
        g.Find(".grafico__linha--meta").HasAttribute("data-anima-linha").Should().BeFalse();
        JSInterop.Invocations.Should().ContainSingle(i => i.Identifier == "cdmlAnima.numeros.desenharLinha");
    }

    // ---------- O "?" da tela ----------
    private IRenderedComponent<AjudaDaTela> Ajuda(Action? aoAbrir = null) => RenderComponent<AjudaDaTela>(p => p
        .Add(x => x.Tela, "Painel").Add(x => x.Serve, "Mostra o que pede ação hoje.")
        .Add(x => x.Termos, [new TermoDaAjuda("Previsto", "o que vence no período."), new TermoDaAjuda("Vencido", "passou do vencimento.")])
        .Add(x => x.AoAbrir, EventCallback.Factory.Create(this, aoAbrir ?? (() => { }))));

    [Fact]
    public void Ajuda_da_tela_comeca_fechada_com_rotulo_acessivel_e_abre_no_clique()
    {
        var abriu = 0;
        var c = Ajuda(() => abriu++);
        var botao = c.Find("[data-ajuda-da-tela]");
        botao.GetAttribute("aria-label").Should().Be("Para que serve a tela Painel");
        botao.GetAttribute("aria-expanded").Should().Be("false");
        botao.GetAttribute("aria-haspopup").Should().Be("dialog");
        c.FindAll("[data-popout-ajuda]").Should().BeEmpty();

        botao.Click();

        var pop = c.Find("[data-popout-ajuda]");
        pop.GetAttribute("role").Should().Be("dialog");
        pop.GetAttribute("aria-label").Should().Be("Ajuda da tela Painel");
        pop.TextContent.Should().Contain("Mostra o que pede ação hoje.");
        c.FindAll(".ajuda-tela__termos dt").Select(d => d.TextContent).Should().Equal("Previsto", "Vencido");
        c.FindAll(".ajuda-tela__termos dd").Should().HaveCount(2);
        c.Find("[data-ajuda-da-tela]").GetAttribute("aria-expanded").Should().Be("true");
        pop.QuerySelector("button.popout__fechar").Should().NotBeNull("o teclado alcança o fechar dentro do pop-out");
        abriu.Should().Be(1, "a tela é avisada para fechar os outros pop-outs: um por vez");
    }

    [Fact]
    public void Ajuda_da_tela_fecha_com_Esc_e_devolve_o_foco_ao_botao()
    {
        var c = Ajuda();
        c.Find("[data-ajuda-da-tela]").Click();

        c.Find(".ajuda-tela").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        c.FindAll("[data-popout-ajuda]").Should().BeEmpty();
        // Ao abrir, o "?" pede o foco só se ele está livre (v96: cdml.focarSeLivre, para não roubar o foco de um pop-out que a
        // pessoa já abriu); ao fechar pelo Esc, o foco volta ao "?" direto.
        JSInterop.Invocations.Count(i => i.Identifier == "cdml.focarSeLivre").Should().Be(1);
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);
    }

    [Fact]
    public void Ajuda_da_tela_fecha_com_clique_fora_com_o_fechar_e_com_o_proprio_botao()
    {
        var c = Ajuda();

        c.Find("[data-ajuda-da-tela]").Click();
        c.Find("[data-ajuda-fora]").GetAttribute("tabindex").Should().Be("-1", "a camada do clique fora não entra na ordem do Tab");
        c.Find("[data-ajuda-fora]").Click();
        c.FindAll("[data-popout-ajuda]").Should().BeEmpty("clique fora fecha");
        c.FindAll("[data-ajuda-fora]").Should().BeEmpty("fechada, a camada some: a tela volta a receber o clique");

        c.Find("[data-ajuda-da-tela]").Click();
        c.Find("[data-popout-ajuda] .popout__fechar").Click();
        c.FindAll("[data-popout-ajuda]").Should().BeEmpty("o × fecha");

        c.Find("[data-ajuda-da-tela]").Click();
        c.Find("[data-ajuda-da-tela]").Click();
        c.FindAll("[data-popout-ajuda]").Should().BeEmpty("o segundo clique no ? fecha");
    }

    [Fact]
    public void Ajuda_da_tela_fecha_quando_o_foco_sai_dela_e_fica_aberta_quando_o_foco_anda_dentro()
    {
        var c = Ajuda();
        c.Find("[data-ajuda-da-tela]").Click();

        // Tab do "?" para o "×": sai de um e entra no outro, dentro da ajuda.
        c.Find(".ajuda-tela").TriggerEvent("onfocusout", new FocusEventArgs());
        c.Find(".ajuda-tela").TriggerEvent("onfocusin", new FocusEventArgs());
        Thread.Sleep(400);
        c.FindAll("[data-popout-ajuda]").Should().ContainSingle("o foco continuou dentro");

        // Tab para o resto da tela: saiu e não voltou.
        c.Find(".ajuda-tela").TriggerEvent("onfocusout", new FocusEventArgs());
        Esperar(c, () => c.FindAll("[data-popout-ajuda]").Count == 0);
    }

    [Fact]
    public void Ajuda_da_tela_a_tela_pode_fecha_la_ao_abrir_outro_pop_out()
    {
        var c = Ajuda();
        c.Find("[data-ajuda-da-tela]").Click();
        c.Instance.Aberto.Should().BeTrue();

        c.InvokeAsync(() => c.Instance.Fechar());

        c.FindAll("[data-popout-ajuda]").Should().BeEmpty();
        c.Instance.Aberto.Should().BeFalse();
    }
}
