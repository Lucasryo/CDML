using Bunit;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Avaliação final (20/11), Integrações: a tela fala a língua da clínica, sem nome cru de configuração (WhatsApp__..., Email__...),
/// e as duas caixas de marcar do WhatsApp têm nome acessível. Prévia com dados fictícios.
/// </summary>
public class IntegracoesSemNomeCruTests : ContextoDasTelas
{
    [Fact]
    public void A_aba_do_WhatsApp_nao_mostra_nome_de_variavel_e_as_caixas_tem_nome()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/integracoes?aba=whatsapp");
        var t = RenderComponent<CDML.Web.Telas.Configuracao.Integracoes>();
        Esperar(t, () => t.FindAll("[data-whatsapp]").Count == 1);
        t.Find("[data-whatsapp]").TextContent.Should().NotContain("__", "nada de nome cru de configuração na tela");
        foreach (var caixa in t.FindAll("[data-confirmacao-ligada], [data-oferta-ligada]"))
        {
            caixa.GetAttribute("aria-label").Should().NotBeNullOrWhiteSpace("todo controle tem nome para o leitor de tela");
        }

        t.FindAll("[data-confirmacao-ligada], [data-oferta-ligada]").Should().HaveCount(2);
    }
}
