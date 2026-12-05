using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Tela = CDML.Web.Telas.Financeiro.Estoque;

namespace CDML.Testes.Telas;

/// <summary>
/// v113: a edição direto na célula como componente (CelulaEditavel). O componente sozinho (dinheiro e texto: abre, Enter grava ao
/// soltar a tecla, Esc cancela, o erro em role=alert, quem não pode vê o botão desligado, o foco pedido de volta ao botão) e a
/// primeira tabela que ganhou a célula fora de Serviços e preços: o mínimo do Estoque.
/// </summary>
public class CelulaEditavelTests : ContextoDasTelas
{
    private sealed class Estado { public bool Aberta; public string? Erro; public decimal? Gravado; public string? TextoGravado; public int Gravacoes; }

    private IRenderedComponent<CelulaEditavel> Dinheiro(Estado e, decimal? valor = 120m, bool pode = true)
    {
        IRenderedComponent<CelulaEditavel>? c = null;
        void Repor() => c!.SetParametersAndRender(p => p.Add(x => x.Aberta, e.Aberta).Add(x => x.Erro, e.Erro));
        c = RenderComponent<CelulaEditavel>(p => p
            .Add(x => x.Nome, "preco").Add(x => x.Id, "cel").Add(x => x.Chave, "linha-1|particular").Add(x => x.Rotulo, "Preço da consulta fictícia")
            .Add(x => x.RotuloDoBotao, "Consulta fictícia: R$ 120,00. Mudar").Add(x => x.Valor, valor).Add(x => x.Vazia, valor is null).Add(x => x.Pode, pode)
            .Add(x => x.OnAbrir, EventCallback.Factory.Create(this, () => { e.Aberta = true; e.Erro = null; Repor(); }))
            .Add(x => x.OnFechar, EventCallback.Factory.Create(this, () => { e.Aberta = false; Repor(); }))
            .Add(x => x.OnSalvar, EventCallback.Factory.Create<decimal?>(this, v =>
            {
                e.Gravacoes++;
                if (v is > 1000m) e.Erro = "O preço não passa de R$ 1.000,00."; else { e.Gravado = v; e.Aberta = false; }
                Repor();
            }))
            .AddChildContent("<span>120,00</span>"));
        return c;
    }

    [Fact]
    public void Fechada_e_um_botao_com_o_valor_e_o_nome_para_o_leitor_de_tela()
    {
        var c = Dinheiro(new Estado());
        var botao = c.Find("button.preco-celula");
        botao.GetAttribute("data-acao").Should().Be("editar-preco");
        botao.GetAttribute("aria-label").Should().Be("Consulta fictícia: R$ 120,00. Mudar");
        botao.GetAttribute("data-celula-editavel").Should().Be("linha-1|particular");
        botao.TextContent.Should().Be("120,00");
        botao.HasAttribute("disabled").Should().BeFalse();
        c.FindAll("#cel").Should().BeEmpty("o campo só existe com a célula aberta");
    }

    [Fact]
    public void Sem_permissao_o_botao_fica_desligado_e_nao_abre()
    {
        var e = new Estado();
        var c = Dinheiro(e, pode: false);
        c.Find("button.preco-celula").HasAttribute("disabled").Should().BeTrue();
        // O navegador não entrega clique de botão desligado; se entregasse (ou por script), a célula também não abre.
        c.Find("button.preco-celula").Click();
        e.Aberta.Should().BeFalse();
        c.FindAll("#cel").Should().BeEmpty();
    }

    [Fact]
    public void O_soltar_do_Enter_que_abriu_a_celula_nao_grava()
    {
        // Enter no botão abre a célula; o foco vai para o campo e o "soltar" da mesma tecla cai lá dentro. Não é um "gravar".
        var e = new Estado();
        var c = Dinheiro(e);
        c.Find("button.preco-celula").Click();
        c.Find(".preco-edicao").KeyUp("Enter");
        e.Gravacoes.Should().Be(0, "o Enter foi apertado no botão, fora da edição");
        e.Aberta.Should().BeTrue("a célula continua aberta, com o campo");
        c.Find(".preco-edicao").KeyDown("Enter");
        c.Find(".preco-edicao").KeyUp("Enter");
        e.Gravacoes.Should().Be(1, "Enter apertado e solto dentro da edição grava");
    }

    [Fact]
    public void Vazia_mostra_a_classe_de_sem_valor()
    {
        var c = Dinheiro(new Estado(), valor: null);
        c.Find("button.preco-celula").ClassList.Should().Contain("preco-celula--vazia");
    }

    [Fact]
    public void Clique_abre_o_campo_com_o_valor_Esc_cancela_e_o_foco_e_pedido_de_volta_ao_botao()
    {
        var e = new Estado();
        var c = Dinheiro(e);
        c.Find("[data-acao=editar-preco]").Click();
        c.Find("#cel").GetAttribute("value").Should().Be("120,00");
        c.FindAll("[data-acao=salvar-preco], [data-acao=cancelar-preco]").Should().HaveCount(2);
        c.FindAll("button.preco-celula").Should().BeEmpty("o campo troca o botão, na mesma célula");
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.focarNoTrecho", "o foco entra no campo");

        c.Find(".preco-edicao").KeyDown("Escape");
        c.FindAll("#cel").Should().BeEmpty();
        e.Gravacoes.Should().Be(0, "Esc não grava");
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.focarQuandoVoltar" && (string)i.Arguments[0]! == "[data-celula-editavel=\"linha-1|particular\"]");
    }

    [Fact]
    public void Enter_grava_ao_soltar_a_tecla_com_o_valor_que_o_campo_entregou_no_change()
    {
        var e = new Estado();
        var c = Dinheiro(e);
        c.Find("[data-acao=editar-preco]").Click();
        // A ordem do navegador (CI da v93): keydown do Enter, o change do campo, o keyup.
        c.Find(".preco-edicao").KeyDown("Enter");
        e.Gravacoes.Should().Be(0, "no keydown o campo ainda não entregou o valor");
        c.Find("#cel").Change("149,00");
        c.Find(".preco-edicao").KeyUp("Enter");
        e.Gravado.Should().Be(149m);
        c.FindAll("#cel").Should().BeEmpty("gravou: a tela fecha a célula");
    }

    [Fact]
    public void Erro_da_gravacao_fica_embaixo_do_campo_e_a_celula_continua_aberta()
    {
        var e = new Estado();
        var c = Dinheiro(e);
        c.Find("[data-acao=editar-preco]").Click();
        c.Find("#cel").Change("1.500,00");
        c.Find("[data-acao=salvar-preco]").Click();
        var erro = c.Find("[data-erro-da-celula]");
        erro.GetAttribute("role").Should().Be("alert");
        erro.TextContent.Should().Be("O preço não passa de R$ 1.000,00.");
        c.FindAll("#cel").Should().HaveCount(1);
    }

    [Fact]
    public void O_que_o_campo_nao_leu_nao_e_gravado()
    {
        var e = new Estado();
        var c = Dinheiro(e);
        c.Find("[data-acao=editar-preco]").Click();
        c.Find("#cel").Change("abc");
        c.Find("[data-acao=salvar-preco]").Click();
        e.Gravacoes.Should().Be(0, "\"abc\" não é \"apagou\"");
        c.FindAll("#cel").Should().HaveCount(1);
    }

    [Fact]
    public void Celula_de_texto_grava_o_que_foi_digitado()
    {
        var e = new Estado();
        IRenderedComponent<CelulaEditavel>? c = null;
        c = RenderComponent<CelulaEditavel>(p => p
            .Add(x => x.Nome, "minimo").Add(x => x.Id, "cel").Add(x => x.Chave, "item-1").Add(x => x.Rotulo, "Estoque mínimo da gaze fictícia")
            .Add(x => x.Texto, true).Add(x => x.Numerico, true).Add(x => x.ValorDoTexto, "40")
            .Add(x => x.OnAbrir, EventCallback.Factory.Create(this, () => c!.SetParametersAndRender(q => q.Add(x => x.Aberta, true))))
            .Add(x => x.OnSalvarTexto, EventCallback.Factory.Create<string?>(this, v => { e.TextoGravado = v; c!.SetParametersAndRender(q => q.Add(x => x.Aberta, false)); }))
            .AddChildContent("40"));
        c.Find("button.preco-celula").GetAttribute("aria-label").Should().Be("Estoque mínimo da gaze fictícia", "sem nome próprio, o botão leva o rótulo do campo");
        c.Find("[data-acao=editar-minimo]").Click();
        c.Find(".preco-edicao").ClassList.Should().Contain("preco-edicao--texto");
        c.Find("#cel").GetAttribute("value").Should().Be("40");
        c.Find("#cel").Input("55");
        c.Find(".preco-edicao").KeyDown("Enter");
        c.Find(".preco-edicao").KeyUp("Enter");
        e.TextoGravado.Should().Be("55");
        c.FindAll("#cel").Should().BeEmpty();
    }

    // ---------- Estoque: o mínimo muda na própria lista ----------

    [Fact]
    public void Estoque_o_minimo_muda_na_celula_sem_abrir_a_janela_do_item()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-item]").Count > 0);
        var celula = () => t.Find("[data-linha-item='Gaze estéril'] td[data-minimo]");
        celula().TextContent.Trim().Should().Be("40");

        NaFila(t, () => celula().QuerySelector("[data-acao=editar-minimo]")!.Click());
        Esperar(t, () => t.FindAll("#es-minimo").Count == 1);
        t.FindAll("[data-flutuante=item]").Should().BeEmpty("o clique na célula não abre o item");

        // Vazio: a frase fica na célula.
        NaFila(t, () => t.Find("#es-minimo").Input(""));
        NaFila(t, () => t.Find("[data-acao=salvar-minimo]").Click());
        Esperar(t, () => t.FindAll("[data-erro-da-celula]").Count == 1);
        t.Find("[data-erro-da-celula]").TextContent.Should().Be("Informe o estoque mínimo.");

        NaFila(t, () => t.Find("#es-minimo").Input("15"));
        NaFila(t, () => t.Find(".preco-edicao").KeyDown("Enter"));
        NaFila(t, () => t.Find(".preco-edicao").KeyUp("Enter"));
        Esperar(t, () => t.FindAll("#es-minimo").Count == 0 && t.FindAll("[data-item]").Count > 0 && celula().TextContent.Trim() == "15");
        t.Find("[data-linha-item='Gaze estéril']").TextContent.Should().NotContain("Repor", "22 em estoque com mínimo 15 não pede reposição");
    }
}
