using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Mudancas;

/// <summary>
/// A prova das tolerâncias do robô das mudanças (v98b, financeiro ffd2eaec; pedido do Chefe, 30/11/2026): uma página PLANTADA, sem
/// servidor nem banco, mostra que a tolerância tira os 2 falsos positivos de /pagar e NÃO esconde defeito de verdade:
/// <list type="bullet">
/// <item>o foco na linha que contém o alvo vale; o foco em OUTRA linha, perdido (body) ou no pai de um alvo que recebe foco, não;</item>
/// <item>a janela que sai durante a animação vale; a janela que fica aberta continua sendo "nada aconteceu".</item>
/// </list>
/// </summary>
public sealed class ToleranciasDoRoboTests : IAsyncLifetime
{
    private const string Pagina = """
        <table>
          <tr id="linha1" tabindex="0"><td><span id="valor1" data-robo-mudanca>−R$ 327,50</span></td></tr>
          <tr id="linha2" tabindex="0"><td><span id="valor2">R$ 10,00</span></td></tr>
          <tr id="linha3" tabindex="0"><td><button id="botao3">Abrir</button></td></tr>
        </table>
        <div role="dialog" id="janela">Pagar R$ 327,50</div>
        <button id="configurar" data-menu-da-linha="configurar-pendencias" aria-controls="menu-x">Configurar</button>
        <div role="menu" id="menu-x"><button role="menuitem" id="prazos">Prazos de retorno</button></div>
        <button id="outro">Outro</button>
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
        await _p.SetContentAsync(Pagina);
    }

    public async Task DisposeAsync()
    {
        if (_navegador is not null) await _navegador.DisposeAsync();
        _playwright?.Dispose();
    }

    [FatoDaProvaDoRobo]
    public async Task Foco_na_linha_que_contem_o_alvo_vale_e_o_foco_errado_ou_perdido_continua_acusado()
    {
        await _p.FocusAsync("#linha1");
        Assert.True(await ToleranciasDoRobo.FocoVoltouAsync(_p), "o foco na linha que contém o número (o falso positivo de /pagar) vale");

        await _p.FocusAsync("#linha2");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: o foco na linha ERRADA continua acusado");

        await _p.EvaluateAsync("() => document.activeElement && document.activeElement.blur()");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: o foco PERDIDO (body) continua acusado");

        // Alvo que recebe foco (um botão): só ele vale; o foco no pai (a linha) continua acusado, como antes da tolerância.
        await _p.EvaluateAsync("() => { document.querySelector('[data-robo-mudanca]').removeAttribute('data-robo-mudanca'); document.querySelector('#botao3').setAttribute('data-robo-mudanca', ''); }");
        await _p.FocusAsync("#linha3");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: alvo focável, foco no pai, continua acusado");
        await _p.FocusAsync("#botao3");
        Assert.True(await ToleranciasDoRobo.FocoVoltouAsync(_p), "o próprio alvo focável vale");
    }

    [FatoDaProvaDoRobo]
    public async Task Linha_redesenhada_acha_o_mesmo_alvo_e_alvo_sumido_com_foco_perdido_continua_acusado()
    {
        // Como o robô marca: o alvo e a sua identidade (tag, data-valor, data-acao e texto).
        await _p.EvaluateAsync("() => { const e = document.querySelector('#valor1'); window.__roboMudanca = { tag: e.tagName, valor: e.getAttribute('data-valor'), acao: '', texto: e.innerText.trim() }; }");

        // A tela redesenha a linha: o elemento marcado sai do DOM e volta um igual, sem a marca. O foco na linha nova vale.
        await _p.EvaluateAsync("() => { const v = document.querySelector('#valor1'); const novo = document.createElement('span'); novo.id = 'valor1b'; novo.textContent = v.textContent; v.replaceWith(novo); }");
        await _p.FocusAsync("#linha1");
        Assert.True(await ToleranciasDoRobo.FocoVoltouAsync(_p), "linha redesenhada: o mesmo alvo é achado de novo e o foco na linha dele vale");

        // Linha redesenhada, mas o foco foi para outra linha: acusado.
        await _p.FocusAsync("#linha2");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: alvo achado de novo, foco na linha errada, acusado");

        // O alvo sumiu de vez e o foco caiu no body: acusado (antes da revisão, "marcador desconectado" passava qualquer foco).
        await _p.EvaluateAsync("() => { document.querySelector('#valor1b').remove(); document.activeElement && document.activeElement.blur(); }");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: alvo sumido e foco perdido no body continuam acusados");
    }

    [FatoDaProvaDoRobo]
    public async Task Item_de_menu_que_sumiu_vale_pelo_botao_que_abriu_o_menu_e_o_body_continua_acusado()
    {
        // Como o robô marca o item de um menu aberto: guarda o dono (o data-menu-da-linha do botão que abriu o menu).
        await _p.EvaluateAsync("() => { document.querySelector('[data-robo-mudanca]')?.removeAttribute('data-robo-mudanca'); const e = document.querySelector('#prazos'); e.setAttribute('data-robo-mudanca', ''); " +
                               "window.__roboMudanca = { tag: e.tagName, valor: null, acao: '', texto: 'Prazos de retorno', dono: 'configurar-pendencias' }; }");
        // O menu fecha ao abrir o pop-out: o item sai do DOM.
        await _p.EvaluateAsync("() => document.querySelector('#menu-x').remove()");
        await _p.FocusAsync("#configurar");
        Assert.True(await ToleranciasDoRobo.FocoVoltouAsync(_p), "o item do menu sumiu: o foco no botão que abriu o menu vale");

        await _p.FocusAsync("#outro");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: foco em outro botão continua acusado");
        await _p.EvaluateAsync("() => document.activeElement && document.activeElement.blur()");
        Assert.False(await ToleranciasDoRobo.FocoVoltouAsync(_p), "prova negativa: foco perdido no body continua acusado");
    }

    [FatoDaProvaDoRobo]
    public async Task Janela_que_sai_na_animacao_vale_e_janela_que_fica_continua_acusada()
    {
        // A janela fica: "nada aconteceu" continua acusado (SaiuAsync falso depois de 1,5 s).
        Assert.False(await ToleranciasDoRobo.SaiuAsync(_p.Locator("#janela")), "prova negativa: a janela que fica aberta continua acusada");

        // A janela sai durante a animação (160 ms, como o "Pagar" de 1 clique): vale.
        await _p.EvaluateAsync("() => setTimeout(() => document.querySelector('#janela').remove(), 160)");
        Assert.True(await ToleranciasDoRobo.SaiuAsync(_p.Locator("#janela")), "a janela que sai na animação não é \"nada aconteceu\"");
    }
}

/// <summary>A prova das tolerâncias: só precisa do Chromium (página plantada), não do servidor nem do banco. Liga com qualquer CDML_ROBOS.</summary>
public sealed class FatoDaProvaDoRoboAttribute : FactAttribute
{
    public FatoDaProvaDoRoboAttribute()
    {
        Skip = ConfiguracaoDosRobos.AlgumLigado ? null : "Prova do robô desligada: defina CDML_ROBOS (roteiro, mudancas ou todos).";
    }
}
