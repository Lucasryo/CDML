using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Nova conta recorrente: credor e categoria com busca, o que a última conta do credor deixa preenchido e o cadastro na hora. Prévia; dados inventados.</summary>
public class RecorrenteNaHoraTests : ContextoDasTelas
{
    private IRenderedComponent<Recorrentes> AbrirNova()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recorrentes");
        var t = RenderComponent<Recorrentes>();
        Esperar(t, () => t.FindAll("[data-acao=nova-recorrente]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=nova-recorrente]").Click());
        Esperar(t, () => t.FindAll("#r-credor").Count == 1);
        return t;
    }

    [Fact]
    public void O_credor_escolhido_traz_descricao_e_categoria_da_ultima_conta()
    {
        var t = AbrirNova();
        EscolherNoChip(t, "r-credor", "Distribuidora Medilar");
        Esperar(t, () => t.Markup.Contains("Preenchido como na última conta", StringComparison.Ordinal));
        t.Find("#r-desc").GetAttribute("value").Should().NotBeNullOrEmpty();
        t.Find("#r-cat").TextContent.Should().Contain("Materiais");
    }

    [Fact]
    public void Cadastrar_credor_na_hora_volta_escolhido_e_cria_a_recorrente_com_ele()
    {
        var t = AbrirNova();
        NaFila(t, () => t.Find("#r-credor").Click());
        NaFila(t, () => t.Find("[data-escolha-busca]").Input("Imobiliária Nova Fictícia"));
        NaFila(t, () => t.Find("[data-escolha-cadastrar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora=contraparte]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=cadastrar-e-usar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora]").Count == 0);
        var novo = Services.GetRequiredService<BancoDaPrevia>().Contrapartes.Single(c => c.Nome == "Imobiliária Nova Fictícia");
        t.Find("#r-credor").GetAttribute("data-valor").Should().Be(novo.Id.ToString());

        NaFila(t, () => t.Find("#r-desc").Input("Aluguel da sala 2"));
        EscolherNoChip(t, "r-cat", "Aluguel");
        NaFila(t, () => t.Find("#r-valor").Change("1.800,00"));
        NaFila(t, () => t.Find("#r-dia").Input("10"));
        NaFila(t, () => t.Find("[data-acao=confirmar-recorrente]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=recorrente]").Count == 0);
        Services.GetRequiredService<BancoDaPrevia>().Recorrentes.Should().Contain(r => r.Credor == "Imobiliária Nova Fictícia" && r.Valor == 1800m);
    }
}
