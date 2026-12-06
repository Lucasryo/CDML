using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Mudancas;

/// <summary>
/// v114 (nota da Qualidade sobre FotoPelaWebcam): se a tela fecha enquanto o navegador ainda pede a permissão da câmera, o fechar
/// chega antes do fluxo existir, e o abrir, quando volta, prendia a câmera no &lt;video&gt;: ela ficava ligada até a página sair.
/// Prova numa página plantada (sem servidor nem banco), com o webcam.js real e um getUserMedia falso que só responde quando o
/// teste manda: depois do fechar (ou com o &lt;video&gt; fora da página), as trilhas são desligadas e nada fica preso.
/// </summary>
public sealed class CameraQueFechaAntesDaPermissaoProvaTests : IAsyncLifetime
{
    private const string CameraFalsa = """
        window.__trilhas = [];
        window.__liberar = null;
        if (!navigator.mediaDevices) Object.defineProperty(navigator, "mediaDevices", { value: {} });   // about:blank não é contexto seguro
        navigator.mediaDevices.getUserMedia = () => new Promise((ok) => {
          window.__liberar = () => {
            const fluxo = document.createElement("canvas").captureStream();
            window.__trilhas.push(fluxo.getVideoTracks()[0]);
            ok(fluxo);
          };
        });
        """;

    private IPlaywright _playwright = null!;
    private IBrowser _navegador = null!;
    private IPage _p = null!;

    public async Task InitializeAsync()
    {
        if (!ConfiguracaoDosRobos.AlgumLigado) return;
        _playwright = await Playwright.CreateAsync();
        _navegador = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
        _p = await _navegador.NewPageAsync();
        await _p.SetContentAsync("<main><video id=\"cam\"></video></main>");
        await _p.AddScriptTagAsync(new() { Path = Path.Combine(ConfiguracaoDosRobos.RaizDoRepositorio, "src", "CDML.Web", "wwwroot", "js", "webcam.js") });
        await _p.EvaluateAsync("() => {" + CameraFalsa + "}");
    }

    public async Task DisposeAsync()
    {
        if (_navegador is not null) await _navegador.DisposeAsync();
        _playwright?.Dispose();
    }

    [FatoDaProvaDoRobo]
    public async Task Fechar_durante_o_pedido_de_permissao_desliga_a_camera_quando_ela_chega()
    {
        await _p.EvaluateAsync("() => { window.__aberto = cdmlWebcam.abrir('cam'); }");
        await _p.EvaluateAsync("() => cdmlWebcam.fechar('cam')");
        await _p.EvaluateAsync("async () => { window.__liberar(); await window.__aberto; }");
        Assert.True(await _p.EvaluateAsync<bool>("() => window.__trilhas.length === 1 && window.__trilhas[0].readyState === 'ended'"), "a câmera que chegou depois do fechar tem de ser desligada");
        Assert.True(await _p.EvaluateAsync<bool>("() => document.getElementById('cam').srcObject === null"), "o vídeo não prende a câmera de uma tela fechada");
    }

    [FatoDaProvaDoRobo]
    public async Task Video_que_saiu_da_pagina_durante_o_pedido_tambem_solta_a_camera()
    {
        await _p.EvaluateAsync("() => { document.querySelector('main').innerHTML = '<video id=\"cam2\"></video>'; }");
        await _p.EvaluateAsync("() => { window.__aberto = cdmlWebcam.abrir('cam2'); document.getElementById('cam2').remove(); }");
        await _p.EvaluateAsync("async () => { window.__liberar(); await window.__aberto; }");
        Assert.True(await _p.EvaluateAsync<bool>("() => window.__trilhas.at(-1).readyState === 'ended'"), "o circuito saiu sem fechar: o <video> fora da página basta");
    }

    [FatoDaProvaDoRobo]
    public async Task Abrir_de_novo_sem_fechar_solta_a_camera_anterior()
    {
        await _p.EvaluateAsync("async () => { const a = cdmlWebcam.abrir('cam'); window.__liberar(); await a; }");
        await _p.EvaluateAsync("async () => { const b = cdmlWebcam.abrir('cam'); window.__liberar(); await b; }");
        Assert.True(await _p.EvaluateAsync<bool>("() => window.__trilhas.length === 2 && window.__trilhas[0].readyState === 'ended' && window.__trilhas[1].readyState === 'live'"),
            "só a câmera do abrir mais novo fica ligada");
        await _p.EvaluateAsync("() => cdmlWebcam.fechar('cam')");
        Assert.True(await _p.EvaluateAsync<bool>("() => window.__trilhas[1].readyState === 'ended'"));
    }

    [FatoDaProvaDoRobo]
    public async Task Sem_fechar_a_camera_continua_ligada_no_video()
    {
        await _p.EvaluateAsync("() => { document.querySelector('main').innerHTML = '<video id=\"cam3\"></video>'; }");
        await _p.EvaluateAsync("() => { window.__aberto = cdmlWebcam.abrir('cam3'); }");
        await _p.EvaluateAsync("async () => { window.__liberar(); window.__r = await window.__aberto; }");
        Assert.True(await _p.EvaluateAsync<bool>("() => window.__r === null && window.__trilhas.at(-1).readyState === 'live'"), "o caminho normal não muda: abriu, fica ligada");
        await _p.EvaluateAsync("() => cdmlWebcam.fechar('cam3')");
        Assert.True(await _p.EvaluateAsync<bool>("() => window.__trilhas.at(-1).readyState === 'ended'"));
    }
}
