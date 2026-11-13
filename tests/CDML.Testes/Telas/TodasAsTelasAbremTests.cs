using System.Reflection;
using AngleSharp.Dom;
using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Abre TODA tela com rota (achada por reflexão: tela nova entra sozinha) sobre os serviços da prévia e
/// clica cada botão que estiver à vista (menos a página de erro do servidor, que É a falha), descendo nos formulários que o clique abre. Reprova com exceção
/// solta, com a tela em "falha ao carregar" e com tela que não sai do "carregando".
/// </summary>
public class TodasAsTelasAbremTests
{
    // As telas da entrada (CDML.Web.Entrada) ficam de fora: dependem do cookie, do antiforgery e do banco
    // de verdade, e são abertas e percorridas por EntradaPeloNavegadorTests, pelo HTTP, sobre PostgreSQL.
    public static IEnumerable<object[]> Telas() => typeof(CDML.Web.RegistroDasTelas).Assembly.GetTypes()
        .Where(t => typeof(IComponent).IsAssignableFrom(t) && t.GetCustomAttributes<RouteAttribute>().Any() && t.Name != "Error"
                    && t.Namespace?.StartsWith("CDML.Web.Entrada", StringComparison.Ordinal) != true)
        .OrderBy(t => t.Name)
        .Select(t => new object[] { t.Name });

    private static Type Tipo(string nome) => typeof(CDML.Web.RegistroDasTelas).Assembly.GetTypes().Single(t => t.Name == nome && typeof(IComponent).IsAssignableFrom(t));

    [Theory]
    [MemberData(nameof(Telas))]
    public void Cada_tela_abre_e_cada_botao_responde_sem_quebrar(string nome)
    {
        using var ctx = new ContextoDasTelas();
        var tela = ctx.RenderComponent<DynamicComponent>(p => p.Add(x => x.Type, Tipo(nome)));
        ContextoDasTelas.Esperar(tela, () => tela.FindAll("[data-estado=carregando]").Count == 0 && !tela.Markup.Contains("role=\"status\">Carregando", StringComparison.Ordinal));
        tela.FindAll("[data-estado=falha]").Should().BeEmpty($"{nome} não pode abrir em falha com os dados da prévia");

        var rotulos = Botoes(tela).Select(Rotulo).Distinct().ToList();
        tela.FindAll("button, a.botao, a[href]").Should().NotBeEmpty($"{nome} tem ao menos uma ação ou um caminho de saída");
        foreach (var rotulo in rotulos)
        {
            if (Botoes(tela).FirstOrDefault(b => Rotulo(b) == rotulo) is not { } primeiro || primeiro.HasAttribute("disabled")) continue;
            // A tela pode redesenhar sozinha entre achar e clicar (pop-out que termina de carregar): acha de novo e tenta uma vez mais.
            var acao = () =>
            {
                try { Botoes(tela).First(b => Rotulo(b) == rotulo).Click(); }
                catch (Bunit.Rendering.UnknownEventHandlerIdException)
                {
                    Assentar(tela);
                    Botoes(tela).FirstOrDefault(b => Rotulo(b) == rotulo)?.Click();
                }
            };
            acao.Should().NotThrow($"o botão «{rotulo}» de {nome} não pode quebrar a tela");
            Assentar(tela);
            // Desce um nível: clica o que o clique abriu (formulário, diálogo) e fecha.
            foreach (var dentro in tela.FindAll(".sobreposto button, .comando button").Select(Rotulo).Distinct().ToList())
            {
                var b = tela.FindAll(".sobreposto button").FirstOrDefault(x => Rotulo(x) == dentro);
                if (b is null || b.HasAttribute("disabled")) continue;
                var acaoDentro = () => b.Click();
                acaoDentro.Should().NotThrow($"«{rotulo}» → «{dentro}» em {nome}");
                Assentar(tela);
            }
            FecharTudo(tela, ctx);
        }
        tela.FindAll("[data-estado=falha]").Should().BeEmpty($"{nome} não pode cair em falha depois dos cliques");
    }

    private static IEnumerable<IElement> Botoes(IRenderedFragment tela) => tela.FindAll("button").Where(b => b.Closest(".sobreposto") is null && b.Closest(".notificacao") is null);

    private static string Rotulo(IElement b) => (b.GetAttribute("aria-label") ?? b.TextContent).Trim();

    private static void Assentar(IRenderedFragment tela)
    {
        // Espera o que está em andamento: botão ocupado e pop-out ainda carregando a lista (esqueleto).
        try { tela.WaitForState(() => !tela.Markup.Contains("aria-busy=\"true\"", StringComparison.Ordinal) && tela.FindAll(".popout .esqueleto").Count == 0, TimeSpan.FromSeconds(3)); }
        catch (Bunit.Extensions.WaitForHelpers.WaitForFailedException) { }
    }

    private static void FecharTudo(IRenderedFragment tela, TestContext ctx)
    {
        var dialogos = ctx.Services.GetRequiredService<Dialogos>();
        if (dialogos.Atual is not null) tela.InvokeAsync(() => dialogos.Responder(false));
        for (var i = 0; i < 4; i++)
        {
            var fechar = tela.FindAll(".sobreposto button[aria-label=Fechar], .sobreposto .flutua__pe button").FirstOrDefault(b => Rotulo(b) is "Fechar" or "Cancelar" or "Voltar");
            if (fechar is null) break;
            fechar.Click();
        }
    }
}
