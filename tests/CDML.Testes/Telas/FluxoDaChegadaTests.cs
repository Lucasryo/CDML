using AngleSharp.Dom;
using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// Chegada + receber + recibo (catálogo de fluxos, onda 1), sobre a prévia: o "Chegou" da linha abre o fluxo guiado. Conferir os
/// dados, receber (o particular a receber) e pronto, com o que foi feito, o recibo e o próximo a chegar. Clicar na linha
/// continua abrindo o detalhe com tudo.
/// </summary>
public class FluxoDaChegadaTests : ContextoDasTelas
{
    private IRenderedComponent<RecepcaoDoDia> Recepcao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static IElement LinhaACaminho(IRenderedFragment t, bool aReceber) =>
        t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=chegada]") is not null
            && (l.QuerySelector("[data-pagamento]")?.GetAttribute("data-pagamento")?.StartsWith("A receber", StringComparison.Ordinal) ?? false) == aReceber
            && l.TextContent.Contains(aReceber ? "Particular" : "Convênio", StringComparison.Ordinal) == aReceber);

    private static IElement Fluxo(IRenderedFragment t) => t.Find("[data-fluxo=fluxo-chegada]");

    [Fact]
    public void Chegou_do_particular_a_receber_abre_o_fluxo_em_3_passos_e_voltar_volta_a_conferencia()
    {
        var t = Recepcao();
        var linha = LinhaACaminho(t, aReceber: true);
        var nome = linha.QuerySelector("[data-paciente]")!.TextContent.Trim();
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada] [data-chegada]").Count == 1);

        Fluxo(t).GetAttribute("data-total").Should().Be("3");
        Fluxo(t).GetAttribute("data-passo").Should().Be("1");
        t.Find("#fluxo-chegada-t").TextContent.Should().Be($"Chegada de {nome}");
        t.FindAll("[data-detalhe-grande]").Should().BeEmpty("um pop-out por vez: o fluxo abre no lugar do detalhe");
        t.Find("[data-fluxo-lado] [data-resumo-acao]").TextContent.Should().Contain(nome).And.Contain("A receber");
        t.Find("[data-acao=fluxo-principal]").TextContent.Trim().Should().Be("Próximo: receber");
        t.Find("[data-fluxo-quem]").TextContent.Should().Contain("No passo 2");

        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-receber-no-fluxo] [data-pe-do-receber]").Count == 1);
        Fluxo(t).GetAttribute("data-passo").Should().Be("2");
        t.Find("[data-receber-no-fluxo] [data-pe-do-receber]").TextContent.Should().Contain("e registrar chegada").And.Contain("Só registrar a chegada");
        t.FindAll("[data-acao=fluxo-principal]").Should().BeEmpty("no passo 2 a ação é a do recebimento: uma só cheia");

        NaFila(t, () => t.Find("[data-acao=fluxo-voltar]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada] [data-chegada]").Count == 1);
        Fluxo(t).GetAttribute("data-passo").Should().Be("1");
    }

    [Fact]
    public void So_registrar_a_chegada_termina_com_o_que_foi_feito_e_o_a_receber_dito()
    {
        var t = Recepcao();
        var linha = LinhaACaminho(t, aReceber: true);
        var nome = linha.QuerySelector("[data-paciente]")!.TextContent.Trim();
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-acao=fluxo-principal]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-receber-no-fluxo] [data-pe-do-receber] button").Any(b => b.TextContent.Trim() == "Só registrar a chegada"));
        NaFila(t, () => t.FindAll("[data-receber-no-fluxo] [data-pe-do-receber] button").First(b => b.TextContent.Trim() == "Só registrar a chegada").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada][data-concluido]").Count == 1);

        t.Find("#fluxo-chegada-t").TextContent.Should().Be($"Pronto: {nome} na sala de espera");
        var feitos = t.FindAll("[data-fluxo-conferidos] .fluxo-conferidos__item");
        feitos[0].TextContent.Should().Contain("Dados conferidos");
        feitos.Should().Contain(i => i.GetAttribute("data-ok") == "false" && i.TextContent.Contains("A receber", StringComparison.Ordinal), "a tela diz a verdade: ficou a receber");
        feitos.Should().Contain(i => i.TextContent.Contains("Na sala de espera de", StringComparison.Ordinal));
        t.FindAll("[data-recibo-da-chegada]").Should().BeEmpty("sem recebimento, não há recibo");
        t.FindAll("[data-acao=fluxo-voltar]").Should().BeEmpty();
        t.Find("[data-acao=fluxo-desfazer]").TextContent.Trim().Should().Be("Desfazer a chegada (até 5 min)");
        t.Find("[data-fluxo-lado]").TextContent.Should().Contain("Próximo a chegar");
        t.Find($"tr[data-linha]:not([data-concluida])").Should().NotBeNull();
        t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(nome, StringComparison.Ordinal)).QuerySelector("[data-acao-rapida=chegada]")
            .Should().BeNull("a linha já mostra a chegada");

        NaFila(t, () => t.Find("[data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada]").Count == 0);
    }

    [Fact]
    public void Desfazer_no_fim_volta_o_paciente_para_a_lista_com_o_chegou()
    {
        var t = Recepcao();
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=chegada]") is not null && l.QuerySelector("[data-acao-rapida=receber]") is null);
        var nome = linha.QuerySelector("[data-paciente]")!.TextContent.Trim();
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-acao=fluxo-principal]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-acao=fluxo-desfazer]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=fluxo-desfazer]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada]").Count == 0);
        Esperar(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(nome, StringComparison.Ordinal)).QuerySelector("[data-acao-rapida=chegada]") is not null);
    }

    [Fact]
    public void Receber_no_fluxo_termina_com_o_valor_a_forma_e_o_recibo_para_imprimir()
    {
        var t = Recepcao();
        // A consulta particular da semente dos pacotes tem preço na tabela: o valor vem preenchido e o recebimento sai com um clique.
        var linha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(CDML.Web.Previa.RecepcaoDaPrevia.PacienteSemPacote, StringComparison.Ordinal));
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-acao=fluxo-principal]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-receber-no-fluxo] #aba-dinheiro").Count == 1);
        NaFila(t, () => t.Find("[data-receber-no-fluxo] #aba-dinheiro").Click());
        Esperar(t, () => t.FindAll("[data-receber-no-fluxo] [data-acao=receber]:not([disabled])").Count == 1);
        NaFila(t, () => t.Find("[data-receber-no-fluxo] [data-acao=receber]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada][data-concluido]").Count == 1);

        Fluxo(t).GetAttribute("data-passo").Should().Be("3");
        var feitos = t.FindAll("[data-fluxo-conferidos] .fluxo-conferidos__item").Select(i => i.TextContent).ToList();
        feitos.Should().Contain(x => x.Contains("recebido", StringComparison.Ordinal) && x.Contains("dinheiro", StringComparison.Ordinal));
        feitos.Should().Contain(x => x.Contains("Recibo ", StringComparison.Ordinal));
        t.Find("[data-acao=imprimir-recibo]").GetAttribute("href").Should().StartWith("recepcao/comprovante/");
        t.Find("[data-fluxo-lado]").TextContent.Should().Contain("Recebido agora");
    }

    [Fact]
    public void Chegou_de_quem_nao_paga_na_chegada_tem_2_passos_e_registra_na_hora()
    {
        var t = Recepcao();
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=chegada]") is not null && l.QuerySelector("[data-acao-rapida=receber]") is null);
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada] [data-chegada]").Count == 1);
        Fluxo(t).GetAttribute("data-total").Should().Be("2");
        t.Find("[data-acao=fluxo-principal]").TextContent.Trim().Should().Be("Registrar chegada");

        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada][data-concluido]").Count == 1);
        Fluxo(t).GetAttribute("data-passo").Should().Be("2");
        t.FindAll(".passos--largo .passos__passo--feito").Should().HaveCount(2);
    }

    [Fact]
    public void Esc_fecha_o_fluxo_sem_registrar_e_a_linha_continua_abrindo_o_detalhe()
    {
        var t = Recepcao();
        var linha = LinhaACaminho(t, aReceber: true);
        var nome = linha.QuerySelector("[data-paciente]")!.TextContent.Trim();
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada]").Count == 1);
        NaFila(t, () => t.Find("[data-fluxo=fluxo-chegada]").ParentElement!.KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada]").Count == 0);
        var deNovo = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(nome, StringComparison.Ordinal));
        deNovo.QuerySelector("[data-acao-rapida=chegada]").Should().NotBeNull("fechar no meio não registra nada");

        NaFila(t, () => deNovo.Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-chegada]").Count == 1);
        t.FindAll("[data-fluxo=fluxo-chegada]").Should().BeEmpty();
    }

    /// <summary>
    /// v117 (Qualidade, LQ3): a chegada com pagamento pelo DETALHE da linha (clicar no nome) também oferece "Imprimir recibo"; antes só
    /// o fluxo do Chegou oferecia, e pelo detalhe o recibo ficava só em Entradas e saídas.
    /// </summary>
    [Fact]
    public void Receber_na_chegada_pelo_detalhe_oferece_imprimir_o_recibo()
    {
        var t = Recepcao();
        var linha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(CDML.Web.Previa.RecepcaoDaPrevia.PacienteSemPacote, StringComparison.Ordinal));
        NaFila(t, () => linha.QuerySelector("[data-paciente]")!.Click());
        Esperar(t, () => t.FindAll("[data-receber-na-chegada] #aba-dinheiro").Count == 1);
        t.FindAll("[data-recibo-da-chegada]").Should().BeEmpty("antes de receber, nada de recibo");
        NaFila(t, () => t.Find("[data-receber-na-chegada] #aba-dinheiro").Click());
        Esperar(t, () => t.FindAll("[data-receber-na-chegada] [data-acao=receber]:not([disabled])").Count == 1);
        NaFila(t, () => t.Find("[data-receber-na-chegada] [data-acao=receber]").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=imprimir-recibo]").Count == 1);

        t.Find("[data-detalhe-grande] [data-acao=imprimir-recibo]").GetAttribute("href").Should().StartWith("recepcao/comprovante/");
        t.Find("[data-detalhe-grande] [data-acao=imprimir-recibo]").TextContent.Trim().Should().Be("Imprimir recibo");
    }
}
