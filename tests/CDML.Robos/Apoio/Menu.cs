using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>O item pedido não está no menu do perfil. A mensagem diz o que o menu tem.</summary>
public sealed class ItemForaDoMenuException(string mensagem) : PlaywrightException(mensagem);

/// <summary>
/// Chegar a uma tela PELO MENU, como a pessoa, na navegação por setor (dono, 25/11/2026): o setor no trilho (no celular, na barra
/// flutuante ou na gaveta "Setores") e a função na barra do setor (em "Mais", se não coube). Uma regra para os robôs e para a
/// captura (tools/capturar-pelo-menu.sh).
/// </summary>
public static class Menu
{
    /// <summary>Para o robô: anota o passo, clica e espera a tela assentar.</summary>
    public static async Task IrAsync(Sessao s, string modulo, string item)
    {
        ArgumentNullException.ThrowIfNull(s);
        s.Passo($"menu {modulo} › {item}");
        await ClicarAsync(s.Pagina, $"{modulo} > {item}");
        await s.EsperarAsync();
    }

    /// <summary>
    /// Os nomes de antes da navegação por setor continuam valendo nos roteiros: o Particular entrou na Recepção, Cadastros virou
    /// Configuração, os dois caixas viraram um "Caixa" (e o Caixa, "Entradas e saídas"), e Usuários e acessos foi para a Gestão.
    /// </summary>
    public static (string Setor, string? Funcao) Traduzir(string setor, string? funcao)
    {
        var f = funcao switch
        {
            // Caixa simples (26/11/2026): o Caixa virou "Entradas e saídas" (a mesma rota /recepcao/caixa).
            "Caixa do balcão" or "Caixa do dia" or "Caixa" => "Entradas e saídas",
            _ => funcao,
        };
        var s = setor switch
        {
            "Particular" => "Recepção",
            "Cadastros" => f == "Usuários e acessos" ? "Gestão" : "Configuração",
            "Configuração" when f == "Usuários e acessos" => "Gestão",
            _ => setor,
        };
        return (s, f);
    }

    /// <summary>"Setor &gt; Função" (ou só "Setor") como uma pessoa. Devolve o endereço aberto.</summary>
    public static async Task<string> ClicarAsync(IPage pagina, string caminho)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var partes = caminho.Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length is < 1 or > 2)
        {
            throw new ItemForaDoMenuException($"caminho inválido: use \"Setor > Função\" (veio \"{caminho}\")");
        }

        var (setor, funcao) = Traduzir(partes[0], partes.Length == 2 ? partes[1] : null);
        await pagina.Locator("[data-menu-do-sistema] [data-setor]").First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });
        await IrAoSetorAsync(pagina, setor);
        if (funcao is not null) await EscolherFuncaoAsync(pagina, setor, funcao);
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        return new Uri(pagina.Url).PathAndQuery;
    }

    private static async Task<bool> NoCelularAsync(IPage pagina)
    {
        var setores = pagina.Locator("[data-acao=setores]");
        return await setores.CountAsync() > 0 && await setores.First.IsVisibleAsync();
    }

    /// <summary>O setor da tela aberta, pelo nome na barra do setor.</summary>
    private static async Task<string> SetorAtualAsync(IPage pagina) =>
        (await pagina.Locator("[data-setor-atual]").First.TextContentAsync() ?? string.Empty).Trim();

    private static async Task IrAoSetorAsync(IPage pagina, string setor)
    {
        var existentes = await pagina.Locator("[data-menu-do-sistema] [data-setor]").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-setor'))");
        if (!existentes.Contains(setor))
        {
            throw new ItemForaDoMenuException($"o setor \"{setor}\" não está no menu. Setores no menu: {string.Join(", ", existentes)}");
        }

        if (await SetorAtualAsync(pagina) == setor) return;

        ILocator alvo;
        if (await NoCelularAsync(pagina))
        {
            var naBarra = pagina.Locator($".barra-app [data-setor=\"{setor}\"]");
            if (await naBarra.CountAsync() > 0)
            {
                alvo = naBarra.First;
            }
            else
            {
                await pagina.Locator("[data-acao=setores]").ClickAsync();
                alvo = pagina.Locator($"[data-gaveta-setores] [data-setor=\"{setor}\"]").First;
                await alvo.WaitForAsync(new() { Timeout = 15_000 });
            }
        }
        else
        {
            alvo = pagina.Locator($"[data-menu-do-sistema] a[data-setor=\"{setor}\"]").First;
        }

        await alvo.ClickAsync();
        await pagina.WaitForFunctionAsync(
            "s => (document.querySelector('[data-setor-atual]')?.textContent || '').trim() === s", setor, new() { Timeout = 30_000 });
    }

    private static async Task EscolherFuncaoAsync(IPage pagina, string setor, string funcao) =>
        await (await FuncaoAsync(pagina, setor, funcao)).ClickAsync();

    /// <summary>
    /// A função do setor à vista, sem clicar (a captura do treinamento destaca antes de agir): leva ao setor, se preciso, e abre
    /// o "Mais" quando a função não coube na barra. Aceita os nomes de antes (Traduzir).
    /// </summary>
    public static async Task<ILocator> FuncaoAsync(IPage pagina, string setor, string? funcao)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        (setor, funcao) = Traduzir(setor, funcao);
        await pagina.Locator("[data-menu-do-sistema] [data-setor]").First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });
        if (funcao is null)
        {
            var noTrilho = pagina.Locator($"[data-menu-do-sistema] a[data-setor=\"{setor}\"]");
            if (await noTrilho.CountAsync() == 0) throw new ItemForaDoMenuException($"o setor \"{setor}\" não está no menu deste perfil");
            return await NoCelularAsync(pagina) ? pagina.Locator("[data-acao=setores]") : noTrilho.First;
        }

        await IrAoSetorAsync(pagina, setor);
        var lista = pagina.Locator(".funcoes__lista");
        var rotulos = await lista.Locator("[data-funcao]").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-funcao'))");
        if (!rotulos.Contains(funcao) && funcao == "Recados" && rotulos.Contains("Pedidos para você")) funcao = "Pedidos para você";   // com o chat da equipe
        if (!rotulos.Contains(funcao))
        {
            throw new ItemForaDoMenuException($"\"{funcao}\" não está no menu de {setor}. Funções no menu: {string.Join(", ", rotulos)}");
        }

        var celular = await NoCelularAsync(pagina);
        if (!celular)
        {
            // No computador, o navegador mede o que cabe na barra (cdml.funcoes) antes de a pílula ter lugar certo.
            await pagina.Locator("[data-funcoes][data-medido]").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
        }

        var pilula = lista.Locator($"[data-funcao=\"{funcao}\"]").First;
        if (celular || await pilula.IsVisibleAsync()) return pilula;

        await pagina.Locator("[data-acao=mais-funcoes]").ClickAsync();
        var noMais = pagina.Locator($".funcoes__mais-lista [data-funcao=\"{funcao}\"]").First;
        await noMais.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15_000 });
        return noMais;
    }
}

/// <summary>Os itens do menu como a pessoa logada os vê: "Setor &gt; Função" e o endereço do link, para a varredura passar por todos.</summary>
public static class ItensDoMenu
{
    public static async Task<IReadOnlyList<(string Caminho, string Endereco)>> ListarAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        await pagina.Locator("[data-mapa-do-menu] a").First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });
        var itens = await pagina.EvaluateAsync<string[][]>(
            """
            () => [...document.querySelectorAll('[data-mapa-do-menu] a[data-funcao]')].map(a =>
              [a.getAttribute('data-item-de') + ' > ' + a.getAttribute('data-funcao'), new URL(a.href).pathname + new URL(a.href).search])
            """);
        return itens.Select(i => (i[0], i[1])).DistinctBy(i => i.Item2).ToList();
    }
}
