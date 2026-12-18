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
    /// v88 (dono, 28/11/2026: menu de 55 para 30 itens): a tela juntada é uma visão (aba) da porta. O nome de antes leva ao setor e
    /// ao item novo; a visão se escolhe pela aba da porta, como a pessoa (sem a aba, pelo endereço da visão).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string Setor, string Item, string Rota)> Juntadas = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
    {
        ["A fazer agora"] = ("Recepção", "Recepção do dia", "recepcao/a-fazer"),
        ["Mesa do dia"] = ("Recepção", "Recepção do dia", "recepcao/mesa"),
        ["Salas e painel"] = ("Recepção", "Recepção do dia", "recepcao/salas"),
        ["Pedidos do portal"] = ("Recepção", "Agenda", "recepcao/pedidos-do-portal"),
        ["Rodada do dia"] = ("Recepção", "Contato com pacientes", "recepcao/rodada"),
        ["Conversas"] = ("Recepção", "Contato com pacientes", "recepcao/conversas"),
        ["Pacientes para voltar"] = ("Recepção", "Contato com pacientes", "recepcao/retencao"),
        ["Minha agenda"] = ("Consultório", "Meu dia", "minha-agenda"),
        ["Documentos emitidos"] = ("Consultório", "Documentos", "consultorio/documentos/emitidos"),
        ["Conferir documento"] = ("Consultório", "Documentos", "consultorio/conferir"),
        ["Notas fiscais"] = ("Financeiro", "Contas a receber", "notas-fiscais"),
        ["Contas recorrentes"] = ("Financeiro", "Contas a pagar", "recorrentes"),
        ["Previsão de caixa"] = ("Financeiro", "Fluxo de caixa", "previsao"),
        ["Fluxo e resultado"] = ("Financeiro", "Fluxo de caixa", "fluxo"),
        ["DMED"] = ("Financeiro", "Fechamento do mês", "dmed"),
        ["Painel do faturamento"] = ("Convênios", "Convênios", "faturamento"),
        ["Guias"] = ("Convênios", "Convênios", "faturamento/guias"),
        ["Autorizações"] = ("Convênios", "Convênios", "faturamento/autorizacoes"),
        ["Auditoria e lotes"] = ("Convênios", "Convênios", "faturamento/lotes"),
        ["Glosas e recursos"] = ("Convênios", "Convênios", "faturamento/glosas"),
        ["Indicadores"] = ("Gestão", "Números e relatórios", "indicadores"),
        ["Relatórios"] = ("Gestão", "Números e relatórios", "relatorios"),
        ["Quem leu o prontuário"] = ("Gestão", "Auditoria", "gestao/leituras-do-prontuario"),
        ["Usuários e acessos"] = ("Configuração", "Equipe", "acessos"),
        ["Profissionais da clínica"] = ("Configuração", "Equipe", "configuracao/equipe"),
        ["Convênios e preços"] = ("Convênios", "Convênios", "configuracao/convenios"),
        ["Tabela do particular"] = ("Configuração", "Serviços e preços", "configuracao/servicos-e-precos"),
        ["Procedimentos e sessões"] = ("Configuração", "Serviços e preços", "configuracao/servicos-e-precos"),
        ["Especialidades e exames"] = ("Configuração", "Serviços e preços", "configuracao/servicos-e-precos"),
        ["Integrações"] = ("Configuração", "Dados e integrações", "configuracao/integracoes"),
        ["Importar planilhas"] = ("Configuração", "Dados e integrações", "configuracao/importar"),
        ["Exportar os dados"] = ("Configuração", "Dados e integrações", "configuracao/exportar"),
    };

    /// <summary>
    /// Os nomes de antes continuam valendo nos roteiros: o Particular entrou na Recepção, Cadastros virou Configuração, os dois
    /// caixas viraram "Entradas e saídas" e, na v88, as telas juntadas levam ao item da porta (<see cref="Juntadas"/>).
    /// </summary>
    public static (string Setor, string? Funcao) Traduzir(string setor, string? funcao)
    {
        var f = funcao switch
        {
            // Caixa simples (26/11/2026): o Caixa virou "Entradas e saídas" (a mesma rota /recepcao/caixa).
            "Caixa do balcão" or "Caixa do dia" or "Caixa" => "Entradas e saídas",
            // v93 (palavras simples): os nomes de antes continuam valendo nos roteiros.
            "Conciliação" => "Conferir o extrato",
            "Cadastros" => "Financeiro: cadastros",
            "Recursos" => "O que a clínica usa",
            _ => funcao,
        };
        if (f is not null && Juntadas.TryGetValue(f, out var j)) return (j.Setor, j.Item);
        var s = setor switch
        {
            "Particular" => "Recepção",
            "Cadastros" => "Configuração",
            "Análise" => "Gestão",
            "Faturamento" => "Convênios",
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
        if (partes.Length == 2 && Juntadas.TryGetValue(partes[1], out var juntada)) await VisaoAsync(pagina, juntada.Rota);
        return new Uri(pagina.Url).PathAndQuery;
    }

    /// <summary>A visão da porta juntada: pela aba (link) da porta, como a pessoa; sem a aba à vista, pelo endereço da visão.</summary>
    private static async Task VisaoAsync(IPage pagina, string rota)
    {
        if (new Uri(pagina.Url).AbsolutePath.Trim('/') == rota) return;
        var aba = pagina.Locator($"[data-porta] a[href='{rota}'], [data-porta] a[href='/{rota}']");
        if (await aba.CountAsync() > 0 && await aba.First.IsVisibleAsync()) await aba.First.ClickAsync();
        else await pagina.GotoAsync(new Uri(new Uri(pagina.Url), "/" + rota).ToString());
        await pagina.WaitForFunctionAsync("r => location.pathname.replace(/^\\/|\\/$/g, '') === r", rota, new() { Timeout = 30_000 });
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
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

    /// <summary>
    /// Clica a função e espera o endereço chegar ao do link (CI v122, lição 124): vinda de uma visão da mesma porta (/repasses/valores),
    /// a navegação para /repasses chegava depois e o robô seguia na tela velha. Espera curta e sem falhar: o item que redireciona segue.
    /// </summary>
    private static async Task EscolherFuncaoAsync(IPage pagina, string setor, string funcao)
    {
        var item = await FuncaoAsync(pagina, setor, funcao);
        var destino = await item.EvaluateAsync<string?>("a => a.href ? new URL(a.href, location.href).pathname.replace(/\\/$/, '') : null");
        await item.ClickAsync();
        if (string.IsNullOrEmpty(destino)) return;
        try
        {
            await pagina.WaitForFunctionAsync("d => location.pathname.replace(/\\/$/, '') === d", destino, new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            // o item leva a outro endereço (redireciona): a tela de chegada decide
        }
    }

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
