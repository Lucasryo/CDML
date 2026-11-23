using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>O item pedido não está no menu do perfil (ou está só como fase 2). A mensagem diz o que o menu tem.</summary>
public sealed class ItemForaDoMenuException(string mensagem) : PlaywrightException(mensagem);

/// <summary>
/// Chegar a uma tela PELO MENU, como a pessoa: a seção na barra lateral (abre a gaveta) e o item; com a barra recolhida, abre e
/// recolhe de volta. Uma regra para os robôs e para a captura (tools/capturar-pelo-menu.sh).
/// </summary>
public static class Menu
{
    /// <summary>Para o robô: anota o passo, clica e espera a tela assentar.</summary>
    public static async Task IrAsync(Sessao s, string modulo, string item)
    {
        ArgumentNullException.ThrowIfNull(s);
        s.Passo($"menu {modulo} › {item}");
        await s.Pagina.Locator("[data-menu-do-sistema] .nav__secao[data-secao]").First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 }); // em 390 o menu mora na gaveta fechada
        await ClicarAsync(s.Pagina, $"{modulo} > {item}");
        await s.EsperarAsync();
    }

    /// <summary>
    /// "Módulo &gt; Item" como uma pessoa, na sidebar única (rumo v7): o grupo do módulo, aberto se estiver fechado, e o item
    /// dentro dele. Com a sidebar recolhida (1024 nasce assim), abre pelo botão do pé, clica e recolhe de novo, para a captura
    /// sair como a pessoa vê.
    /// </summary>
    public static async Task<string> ClicarAsync(IPage pagina, string caminho)
    {
        var partes = caminho.Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length is < 1 or > 2)
        {
            throw new ItemForaDoMenuException($"caminho inválido: use \"Módulo > Item\" (veio \"{caminho}\")");
        }

        // Abaixo de 1024 o menu é a gaveta (botão "Menu" da barra do topo): abre a gaveta e escolhe dentro dela, como a pessoa
        // faz no celular e no tablet (dossiê onda 4: a captura pelo menu falhava em 390, 428 e 768).
        var abrirGaveta = pagina.Locator("[data-acao=abrir-gaveta]");
        var naGaveta = await abrirGaveta.CountAsync() > 0 && await abrirGaveta.First.IsVisibleAsync();
        if (naGaveta)
        {
            if (await pagina.Locator("[data-menu-do-sistema][data-gaveta=\"aberta\"]").CountAsync() == 0)
            {
                await abrirGaveta.First.ClickAsync();
                await pagina.Locator("[data-menu-do-sistema][data-gaveta=\"aberta\"]").WaitForAsync(new() { Timeout = 15_000 });
                await pagina.WaitForTimeoutAsync(250);   // a gaveta entra em 200 ms
            }
        }

        var recolhido = !naGaveta && await ProntoNoComputadorAsync(pagina);

        await EscolherAsync(pagina, partes);
        if (recolhido)
        {
            await pagina.Locator("#botao-do-menu").ClickAsync();
            await pagina.Locator("#botao-do-menu[aria-expanded=\"false\"]").WaitForAsync(new() { Timeout = 15_000 });
        }

        return new Uri(pagina.Url).PathAndQuery;
    }

    /// <summary>Do computador (1024 para cima): espera o estado do menu assentar e abre o menu recolhido.</summary>
    private static async Task<bool> ProntoNoComputadorAsync(IPage pagina)
    {
        // Até o primeiro OnAfterRender do circuito, abaixo de 1152 px e sem escolha gravada, o servidor desenha o menu "aberto"
        // (aria-expanded=true) enquanto o CSS já mostra o trilho de 80 px: o estado e a tela discordam. Espera concordarem
        // (defeito D7 em Shared/CDML/v11/defeitos.md; achado na captura da recepção em 1024).
        await pagina.WaitForFunctionAsync(
            """
            () => {
              const app = document.querySelector('.app'), nav = document.querySelector('[data-menu-do-sistema]');
              if (!app || !nav) return false;
              return app.classList.contains('app--recolhida') === (nav.getBoundingClientRect().width < 160);
            }
            """, null, new() { Timeout = 30_000 });
        var botao = pagina.Locator("#botao-do-menu");
        var recolhido = await pagina.Locator(".app--recolhida").CountAsync() > 0;
        if (recolhido)
        {
            await botao.ClickAsync();
            await pagina.Locator("#botao-do-menu[aria-expanded=\"true\"]").WaitForAsync(new() { Timeout = 15_000 });
        }

        return recolhido;
    }

    /// <summary>Com o menu à vista (aberto no computador ou a gaveta no celular): escolhe o módulo e o item e clica.</summary>
    private static async Task EscolherAsync(IPage pagina, string[] partes)
    {
        var secoes = pagina.Locator("[data-menu-do-sistema] .nav__secao[data-secao]");
        var modulos = new List<string>();
        for (var i = 0; i < await secoes.CountAsync(); i++)
        {
            modulos.Add(await secoes.Nth(i).GetAttributeAsync("data-secao") ?? "");
        }

        if (!modulos.Contains(partes[0]))
        {
            throw new ItemForaDoMenuException($"o módulo \"{partes[0]}\" não está no menu. Módulos no menu: {string.Join(", ", modulos)}");
        }

        var secao = pagina.Locator($"[data-menu-do-sistema] .nav__secao[data-secao=\"{partes[0]}\"]");
        var cabecalho = secao.Locator(".nav__secao-cab").First;
        var solto = await secao.Locator(".nav__secao-cab--solto").CountAsync() > 0;
        ILocator alvo;
        if (partes.Length == 1)
        {
            alvo = cabecalho;
        }
        else if (solto)
        {
            // Seção de itens soltos (cada item é um link no próprio cabeçalho, como em Cadastros): o link é o do item pedido.
            var soltos = secao.Locator($".nav__secao-cab--solto[data-solto=\"{partes[1]}\"]");
            if (await soltos.CountAsync() == 0 && await secao.Locator(".nav__secao-cab--solto").CountAsync() > 1)
            {
                var itens = new List<string>();
                var todos = secao.Locator(".nav__secao-cab--solto");
                for (var i = 0; i < await todos.CountAsync(); i++)
                {
                    itens.Add(await todos.Nth(i).GetAttributeAsync("data-solto") ?? "");
                }

                throw new ItemForaDoMenuException($"\"{partes[1]}\" não está no menu de {partes[0]}. Itens no menu: {string.Join(", ", itens)}");
            }

            // Grupo de um item só vira item solto: o cabeçalho já é o link do item.
            alvo = await soltos.CountAsync() > 0 ? soltos.First : cabecalho;
        }
        else
        {
            if (await cabecalho.GetAttributeAsync("aria-expanded") == "false")
            {
                await cabecalho.ClickAsync();
                await secao.Locator(".nav__gaveta[data-aberta=\"true\"]").WaitForAsync(new() { Timeout = 15_000 });
            }

            var gaveta = secao.Locator(".nav__gaveta");
            var itens = (await gaveta.Locator(".nav__item > span:first-child").AllTextContentsAsync())
                .Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
            var item = gaveta.Locator("a.nav__item").Filter(new() { Has = pagina.Locator("span", new() { HasTextRegex = new($"^{Regex.Escape(partes[1])}$") }) });
            if (await item.CountAsync() == 0)
            {
                var desabilitado = await gaveta.Locator("[data-fase2]").Filter(new() { HasText = partes[1] }).CountAsync() > 0;
                throw new ItemForaDoMenuException(desabilitado
                    ? $"\"{partes[1]}\" está no menu de {partes[0]} só como fase 2 (desabilitado, sem link)"
                    : $"\"{partes[1]}\" não está no menu de {partes[0]}. Itens no menu: {string.Join(", ", itens)}");
            }

            alvo = item.First;
            await alvo.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15_000 });
        }

        await alvo.ClickAsync();
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

}

/// <summary>Os itens do menu como a pessoa logada os vê: "Módulo &gt; Item" e o endereço do link, para a varredura passar por todos.</summary>
public static class ItensDoMenu
{
    public static async Task<IReadOnlyList<(string Caminho, string Endereco)>> ListarAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var itens = await pagina.EvaluateAsync<string[][]>(
            """
            () => {
              const r = [];
              for (const s of document.querySelectorAll('[data-menu-do-sistema] .nav__secao[data-secao]')) {
                const m = s.getAttribute('data-secao');
                for (const a of s.querySelectorAll('a[href]')) {
                  const rotulo = a.getAttribute('data-solto') || (a.querySelector('span') || a).textContent.trim();
                  if (rotulo) r.push([m + ' > ' + rotulo, new URL(a.href).pathname + new URL(a.href).search]);
                }
              }
              return r;
            }
            """);
        return itens.Select(i => (i[0], i[1])).DistinctBy(i => i.Item2).ToList();
    }
}
