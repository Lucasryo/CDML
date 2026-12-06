using System.Security.Claims;
using Bunit;
using CDML.Testes.Telas;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace CDML.Testes.Acesso;

/// <summary>
/// v114 (uso real: 13 "Navigation failed /entrar?voltar=" seguidos de "Unhandled exception in circuit"): a sessão vence com a tela
/// aberta. A ida à entrada não passa mais pelo NavigationManager: a tela mostra "Entrar de novo" e o navegador vai sozinho, uma vez.
/// Com a aba sem resposta, nada falha. Prova negativa: com o NavigateTo de volta, o primeiro teste vê a navegação do servidor (e, na
/// produção, a conexão caída derrubava o circuito).
/// </summary>
public class SessaoVencidaNaTelaTests : ContextoDasTelas
{
    private static Task<AuthenticationState> SemSessao() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

    [Fact]
    public void Sessao_vencida_vai_a_entrada_pelo_navegador_com_a_volta_e_sem_navegar_pelo_servidor()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("recepcao/agenda?dia=2026-11-12");
        var antes = nav.Uri;
        var ida = JSInterop.SetupVoid("location.replace", _ => true);

        var t = RenderComponent<SemPermissao>(p => p.AddCascadingValue(SemSessao()));

        var esperado = "/entrar?voltar=" + Uri.EscapeDataString("/recepcao/agenda?dia=2026-11-12");
        ida.VerifyInvoke("location.replace").Arguments.Should().Equal(esperado);
        t.Find("[data-ir-para-a-entrada]").GetAttribute("href").Should().Be(esperado, "o caminho fica na tela, para quem clicar");
        nav.Uri.Should().Be(antes, "o servidor não navega: com a conexão caída, era isso que derrubava o circuito");
    }

    [Fact]
    public void Com_a_aba_sem_resposta_nada_falha_e_o_caminho_fica_na_tela()
    {
        JSInterop.SetupVoid("location.replace", _ => true).SetException(new TaskCanceledException("a aba fechou"));

        var t = RenderComponent<SemPermissao>(p => p.AddCascadingValue(SemSessao()));

        t.Markup.Should().Contain("Sua sessão terminou").And.Contain("Entrar de novo");
        t.FindAll("[data-sessao-vencida]").Should().ContainSingle();
    }

    [Fact]
    public void Sem_conexao_com_o_navegador_tambem_nada_falha()
    {
        JSInterop.SetupVoid("location.replace", _ => true).SetException(new JSDisconnectedException("sem conexão"));

        var acao = () => RenderComponent<SemPermissao>(p => p.AddCascadingValue(SemSessao()));

        acao.Should().NotThrow();
    }
}
