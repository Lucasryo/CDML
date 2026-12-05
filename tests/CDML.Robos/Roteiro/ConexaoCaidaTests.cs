using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v106 (defeito da produção, 02/12/2026): na troca azul/verde, a tela aberta da Recepção do dia perdeu o circuito, a
/// reconexão voltou 401 por ~3 min e a tela ficou "morta": a secretária clicou "Faltou" em 4 linhas e nada gravou.
/// O robô derruba o circuito da própria aba (como a troca de cor faz) e prova: (1) o aviso BLOQUEIA a tela na hora, nada atrás
/// recebe clique; (2) com a reconexão recusada (o 401 da produção) a página recarrega sozinha e a fila volta, lida de novo;
/// (3) com a sessão vencida, a recarga leva à entrada com ?voltar= da mesma tela. Em 1366, 1024, 768 e 390.
/// </summary>
public sealed partial class ConexaoCaidaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Recepcao = "/recepcao";

    [FatoDoRoteiro]
    public Task Reconexao_recusada_bloqueia_e_recarrega_em_1366() => RecusadaAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Reconexao_recusada_bloqueia_e_recarrega_em_1024() => RecusadaAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Reconexao_recusada_bloqueia_e_recarrega_em_768() => RecusadaAsync(768, 1024);

    [FatoDoRoteiro]
    public Task Reconexao_recusada_bloqueia_e_recarrega_em_390() => RecusadaAsync(390, 844);

    [FatoDoRoteiro]
    public Task Sessao_vencida_vai_a_entrada_com_a_volta_em_1366() => VencidaAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Sessao_vencida_vai_a_entrada_com_a_volta_em_390() => VencidaAsync(390, 844);

    /// <summary>
    /// Qualidade (v106, nota a): o circuito que cai logo depois de cada carga recarregaria sem fim. Com 3 recargas automáticas nos
    /// últimos 2 minutos, a tela para de recarregar, diz que a conexão não voltou e deixa o "Recarregar agora".
    /// </summary>
    [FatoDoRoteiro]
    public Task Depois_de_tres_recargas_seguidas_para_e_deixa_o_botao() => RodarAsync("Conexão caída · trava das recargas", async s =>
    {
        var p = s.Pagina;
        await AbrirARecepcaoAsync(s);
        await p.RouteAsync("**/_blazor/negotiate**", r => r.FulfillAsync(new() { Status = 401 }));
        var recargas = 0;
        p.Request += (_, r) =>
        {
            if (r.ResourceType == "document") recargas++;
        };

        await p.EvaluateAsync("() => { const t = Date.now(); sessionStorage.setItem('cdml-recargas', JSON.stringify([t, t, t])); Blazor._internal.forceCloseConnection(); }");
        await ConferirOBloqueioAsync(s, 1366, "antes-da-trava");
        var aviso = p.Locator("#components-reconnect-modal[data-parou]");
        await aviso.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });
        await Expect(p.Locator("#reconexao-titulo")).ToHaveTextAsync("A conexão caiu e não voltou.", new() { UseInnerText = true });
        await Expect(p.GetByRole(AriaRole.Button, new() { Name = "Recarregar agora" })).ToBeVisibleAsync();
        recargas.Should().Be(0, "a trava não recarrega sozinha");
        await p.UnrouteAllAsync(new() { Behavior = UnrouteBehavior.IgnoreErrors });
        await DescartarOsAvisosDaQuedaAsync(s);
    });

    private Task RecusadaAsync(int largura, int altura) => RodarAsync($"Conexão caída · recusada em {largura}", async s =>
    {
        var p = s.Pagina;
        await AbrirARecepcaoAsync(s);

        // A outra cor recusa a reconexão (401 no negotiate) até a página carregar de novo.
        var recusar = true;
        await p.RouteAsync("**/_blazor/negotiate**", async r =>
        {
            if (recusar) await r.FulfillAsync(new() { Status = 401 });
            else await r.ContinueAsync();
        });
        p.Request += (_, r) =>
        {
            if (r.ResourceType == "document") recusar = false;
        };

        var recarregou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        p.Load += (_, _) => recarregou.TrySetResult();

        s.Passo("derrubar o circuito com a reconexão recusada");
        await p.EvaluateAsync("() => { window.cdmlAntesDaQueda = true; Blazor._internal.forceCloseConnection(); }");
        await ConferirOBloqueioAsync(s, largura, "recusada");
        await recarregou.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await p.Locator("[data-fila-lida]").First.WaitForAsync(new() { State = WaitForSelectorState.Attached });
        await s.EsperarAsync(); // a recarga assenta como a primeira carga (IrParaAsync)
        (await p.EvaluateAsync<bool>("() => window.cdmlAntesDaQueda === undefined")).Should().BeTrue("a página recarregou");
        await Expect(p.Locator("#components-reconnect-modal")).ToBeHiddenAsync();
        (await p.EvaluateAsync<bool>("() => document.querySelector('[inert]') === null")).Should().BeTrue("nada fica bloqueado depois de voltar");
        await DescartarOsAvisosDaQuedaAsync(s);
    }, largura, altura, toque: largura < 1024);

    private Task VencidaAsync(int largura, int altura) => RodarAsync($"Conexão caída · sessão vencida em {largura}", async s =>
    {
        var p = s.Pagina;
        await AbrirARecepcaoAsync(s);

        // A sessão venceu (cookie que a outra cor não aceita, ou 60 min parada): o negotiate e o /sessao/viva respondem 401.
        await p.Context.ClearCookiesAsync();
        // v114 (uso real: 817 respostas 401 seguidas): a pergunta sai já na queda e a sessão vencida vai à entrada UMA vez, sem
        // recarregar a tela nem esperar as tentativas do Blazor. Por isso o aviso de queda pode nem chegar a ser visto aqui.
        var idas = 0;
        var negotiates = 0;
        p.Request += (_, r) =>
        {
            if (r.ResourceType == "document" && r.Url.Contains("/entrar", StringComparison.Ordinal)) idas++;
            if (r.Url.Contains("/_blazor/negotiate", StringComparison.Ordinal)) negotiates++;
        };
        s.Passo("derrubar o circuito com a sessão vencida");
        await p.EvaluateAsync("() => Blazor._internal.forceCloseConnection()");
        await p.WaitForURLAsync(EntradaComAVolta(), new() { Timeout = 30_000 });

        await Expect(p.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true })).ToBeVisibleAsync();
        idas.Should().Be(1, "uma ida só à entrada, sem recarga no meio");
        negotiates.Should().BeLessThanOrEqualTo(1, "a sessão vencida não fica pedindo o circuito de novo (cada pedido, um 401)");
        await DescartarOsAvisosDaQuedaAsync(s);
    }, largura, altura, toque: largura < 1024);

    private static async Task AbrirARecepcaoAsync(Sessao s)
    {
        await s.IrParaAsync(Recepcao);
        await s.Pagina.Locator("[data-fila-lida]").First.WaitForAsync(new() { State = WaitForSelectorState.Attached });
    }

    /// <summary>O aviso cobre a tela, diz o que acontece, e a fila atrás dele não recebe clique (inert + véu por cima).</summary>
    private static async Task ConferirOBloqueioAsync(Sessao s, int largura, string caso)
    {
        var p = s.Pagina;
        var aviso = p.Locator("#components-reconnect-modal");
        await Expect(aviso).ToBeVisibleAsync();
        // A entrada do aviso (opacidade, --mov-entrada) termina antes de medir e capturar; o giro é contínuo e não conta.
        await p.WaitForFunctionAsync("() => document.getAnimations().every(a => a.animationName === 'reconexao-giro' || a.playState !== 'running')");
        await Expect(p.Locator("#reconexao-titulo")).ToHaveTextAsync(new Regex("^A conexão caiu\\. Recarregando…$"), new() { UseInnerText = true });
        var bloqueada = await p.EvaluateAsync<bool>(
            """
            () => {
              const fila = document.querySelector('[data-fila-lida]');
              const r = (fila && fila.parentElement || document.body).getBoundingClientRect();
              const x = Math.min(Math.max(r.left + 8, 8), innerWidth - 8), y = Math.min(Math.max(r.top + 8, 8), innerHeight - 8);
              const emCima = document.elementFromPoint(x, y);
              const caixa = document.querySelector('.reconexao__caixa').getBoundingClientRect();
              return !!emCima && !!emCima.closest('#components-reconnect-modal') && !!fila && !!fila.closest('[inert]')
                && caixa.left >= 0 && caixa.right <= innerWidth;
            }
            """);
        bloqueada.Should().BeTrue($"o aviso cobre a fila e nada atrás recebe clique ({caso})");
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"conexao-caida-{caso}-{largura}.png") });
        }
    }

    /// <summary>A queda provocada deixa no console o 401 e o "conexão caiu" do Blazor: são deste robô, não defeito.</summary>
    private static async Task DescartarOsAvisosDaQuedaAsync(Sessao s)
    {
        var restantes = (await s.Vigia.ConferirAsync(s.Pagina))
            .Where(x => !Regex.IsMatch(x, "401|negotiat|connection|conex|WebSocket|circuit|reconnect", RegexOptions.IgnoreCase))
            .ToList();
        restantes.Should().BeEmpty();
    }

    [GeneratedRegex(@"/entrar\?voltar=%2Frecepcao")]
    private static partial Regex EntradaComAVolta();
}
