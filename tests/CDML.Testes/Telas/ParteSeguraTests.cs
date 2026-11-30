using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (plano "páginas grandes", item 7): a parte que quebra (mapa 3D, gráfico, corpo do portal, a página) vira um aviso e o
/// resto da tela segue. Prova negativa: sem a ParteSegura, a mesma falha derruba a renderização inteira.
/// </summary>
public class ParteSeguraTests : ContextoDasTelas
{
    /// <summary>Uma parte que quebra nas primeiras <see cref="Falhas"/> vezes que desenha.</summary>
    private sealed class ParteQueQuebra : ComponentBase
    {
        [Parameter] public Contador Falhas { get; set; } = new();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Falhas.Restam-- > 0) throw new InvalidOperationException("falha fictícia do teste");
            builder.AddMarkupContent(0, "<p data-parte-ok>desenhou</p>");
        }
    }

    private sealed class Contador
    {
        public int Restam { get; set; }
    }

    private IRenderedFragment Tela(Contador falhas, object? chave = null) => Render(b =>
    {
        b.OpenElement(0, "main");
        b.AddMarkupContent(1, "<h1 data-resto>Agenda</h1>");
        b.OpenComponent<ParteSegura>(2);
        b.AddAttribute(3, nameof(ParteSegura.Nome), "O gráfico");
        b.AddAttribute(4, nameof(ParteSegura.Chave), chave);
        b.AddAttribute(5, nameof(ParteSegura.ChildContent), (RenderFragment)(c =>
        {
            c.OpenComponent<ParteQueQuebra>(0);
            c.AddAttribute(1, nameof(ParteQueQuebra.Falhas), falhas);
            c.CloseComponent();
        }));
        b.CloseComponent();
        b.CloseElement();
    });

    [Fact]
    public void A_parte_que_quebra_vira_aviso_e_o_resto_da_tela_segue()
    {
        var t = Tela(new Contador { Restam = 1 });

        t.Find("[data-resto]").TextContent.Should().Be("Agenda", "o resto da tela continua desenhado");
        var aviso = t.Find("[data-parte-quebrada]");
        aviso.GetAttribute("data-parte-quebrada").Should().Be("O gráfico");
        aviso.TextContent.Should().Contain("O gráfico deu um problema.").And.Contain("O resto da tela segue normal.");
        aviso.TextContent.Should().NotContain("falha fictícia", "a exceção vai ao log, nunca à tela");
        t.FindAll("[data-parte-ok]").Should().BeEmpty();
    }

    [Fact]
    public void Tentar_de_novo_redesenha_a_parte_e_depois_de_duas_tentativas_so_resta_recarregar()
    {
        var volta = Tela(new Contador { Restam = 1 });
        volta.Find("[data-acao=tentar-a-parte-de-novo]").Click();
        volta.FindAll("[data-parte-ok]").Should().ContainSingle("a segunda tentativa desenhou");
        volta.FindAll("[data-parte-quebrada]").Should().BeEmpty();

        var teimosa = Tela(new Contador { Restam = 10 });
        for (var i = 0; i < ParteSegura.MaximoDeTentativas; i++) teimosa.Find("[data-acao=tentar-a-parte-de-novo]").Click();
        teimosa.FindAll("[data-acao=tentar-a-parte-de-novo]").Should().BeEmpty("depois de 2 tentativas o botão some");
        teimosa.Find("[data-parte-quebrada]").TextContent.Should().Contain("Recarregue a página");
    }

    [Fact]
    public void Trocar_de_tela_faz_a_parte_quebrada_tentar_de_novo_sozinha()
    {
        var falhas = new Contador { Restam = 1 };
        var t = Render<ParteSegura>(b =>
        {
            b.OpenComponent<ParteSegura>(0);
            b.AddAttribute(1, nameof(ParteSegura.Nome), "Esta tela");
            b.AddAttribute(2, nameof(ParteSegura.Chave), "recepcao");
            b.AddAttribute(3, nameof(ParteSegura.ChildContent), (RenderFragment)(c => { c.OpenComponent<ParteQueQuebra>(0); c.AddAttribute(1, nameof(ParteQueQuebra.Falhas), falhas); c.CloseComponent(); }));
            b.CloseComponent();
        });
        t.FindAll("[data-parte-quebrada]").Should().ContainSingle();

        t.SetParametersAndRender(p => p.Add(x => x.Chave, "recepcao/agenda"));
        t.FindAll("[data-parte-quebrada]").Should().BeEmpty("o endereço mudou: a parte tenta de novo");
        t.FindAll("[data-parte-ok]").Should().ContainSingle();
    }

    [Fact]
    public void Prova_negativa_sem_a_parte_segura_a_mesma_falha_derruba_a_tela()
    {
        var derrubar = () => Render(b =>
        {
            b.OpenElement(0, "main");
            b.AddMarkupContent(1, "<h1>Agenda</h1>");
            b.OpenComponent<ParteQueQuebra>(2);
            b.AddAttribute(3, nameof(ParteQueQuebra.Falhas), new Contador { Restam = 1 });
            b.CloseComponent();
            b.CloseElement();
        });
        derrubar.Should().Throw<InvalidOperationException>().WithMessage("falha fictícia do teste");
    }
}
