using System.Globalization;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>Pequenas leituras de tela que os roteiros repetem.</summary>
internal static partial class Ajuda
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// O "hoje" da clínica (fuso de Brasília, o mesmo do RelogioDaClinica), não o da máquina: o CI e os servidores rodam em
    /// UTC, e depois das 21h o DateTime.Today do robô já é amanhã enquanto a tela mostra hoje.
    /// </summary>
    public static DateTime Hoje => TimeZoneInfo.ConvertTime(ConfiguracaoDosRobos.AgoraDaClinica, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).Date;

    /// <summary>A hora da clínica agora (Brasília), a mesma da tela: o relógio de verdade ou o fixado (CDML_RELOGIO, Previa__Agora).</summary>
    public static DateTimeOffset Agora => TimeZoneInfo.ConvertTime(ConfiguracaoDosRobos.AgoraDaClinica, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));

    /// <summary>
    /// Agenda (visão do dia ou da semana): anda para a frente, um dia (ou semana) por vez, até <paramref name="alvo"/> aparecer na
    /// grade, até <paramref name="dias"/> passos. A cada passo espera a GRADE chegar ao dia do cabeçalho (o marcador escondido
    /// data-grade-lida): a grade anterior fica à vista enquanto o próximo dia é lido, e contar nela pulava o dia certo no CI lento
    /// (v86, sexta 17h). Devolve se achou.
    /// </summary>
    public static Task<bool> NaAgendaAteAcharAsync(IPage pagina, ILocator alvo, int dias = 7) =>
        AndarAteAcharAsync(pagina, alvo, dias, "main [data-acao=proximo]",
            "() => { const h = document.querySelector('h2.pagina__nav-dia[data-dia]'); const g = document.querySelector('[data-grade-lida]');"
            + " return !!h && !!g && g.dataset.gradeLida <= h.dataset.dia && h.dataset.dia <= g.dataset.gradeAte; }");

    /// <summary>
    /// Recepção do dia: anda para o dia seguinte até <paramref name="alvo"/> aparecer na fila (o paciente marcado no próximo dia útil
    /// com vaga, quando hoje a clínica não atende), esperando a fila chegar ao dia do cabeçalho (data-fila-lida). Devolve se achou.
    /// </summary>
    public static Task<bool> NaRecepcaoAteAcharAsync(IPage pagina, ILocator alvo, int dias = 14) =>
        AndarAteAcharAsync(pagina, alvo, dias, "main [data-acao=dia-seguinte]",
            "() => { const h = document.querySelector('h2.pagina__nav-dia[data-dia]'); const f = document.querySelector('[data-fila-lida]');"
            + " return !!h && !!f && f.dataset.filaLida === h.dataset.dia; }");

    private static async Task<bool> AndarAteAcharAsync(IPage pagina, ILocator alvo, int passos, string proximo, string telaNoDia)
    {
        for (var passo = 0; ; passo++)
        {
            await pagina.WaitForFunctionAsync(telaNoDia, null, new() { Timeout = 20_000 });
            if (await alvo.CountAsync() > 0) return true;
            if (passo == passos) return false;
            var antes = await pagina.Locator("h2.pagina__nav-dia").First.GetAttributeAsync("data-dia");
            await pagina.Locator(proximo).First.ClickAsync();
            await Assertions.Expect(pagina.Locator("h2.pagina__nav-dia").First).Not.ToHaveAttributeAsync("data-dia", antes ?? string.Empty, new() { Timeout = 10_000 });
        }
    }

    /// <summary>A Recepção do dia está no dia de hoje (sem o botão "Hoje", que só aparece em outro dia).</summary>
    /// <summary>
    /// Abre o atendimento pelo Meu dia. M5 (v118): "Atender" quem ainda não chegou pergunta antes ("X ainda não chegou.
    /// Atender assim mesmo?"); aqui o robô responde Sim quando a pergunta aparece e termina com a tela do atendimento aberta.
    /// Espera o estado (a pergunta ou o endereço do atendimento), nunca o tempo.
    /// </summary>
    public static async Task AbrirAtendimentoAsync(IPage pagina, ILocator botao)
    {
        await botao.ClickAsync();
        await pagina.WaitForFunctionAsync(
            "() => location.pathname.includes('/consultorio/atendimento/') || !!document.querySelector('[data-flutuante=confirmacao] [data-sim]')",
            null, new() { Timeout = 15_000 });
        var sim = pagina.Locator("[data-flutuante=confirmacao] [data-sim]");
        if (await sim.CountAsync() > 0) await sim.ClickAsync();
        await pagina.WaitForURLAsync("**/consultorio/atendimento/**", new() { Timeout = 15_000 });
    }

    /// <summary>
    /// Espera o Meu dia terminar de ler (o marcador oculto <c>data-meu-dia-lido</c>, v97: só existe com a leitura pronta ou falha).
    /// Sem isso, o robô contava os botões de atender com a tela ainda carregando e concluía "sem paciente" (CI do #300, Kits em 1024).
    /// </summary>
    public static Task MeuDiaLidoAsync(IPage pagina) =>
        Assertions.Expect(pagina.Locator("main [data-meu-dia-lido]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });

    public static async Task<bool> RecepcaoEstaEmHojeAsync(IPage pagina) => await pagina.Locator("main [data-acao=dia-hoje]").CountAsync() == 0;

    /// <summary>O número de uma aba ("A chegar 12" → 12).</summary>
    public static async Task<int> ContagemDaAbaAsync(IPage pagina, string idDaAba)
    {
        var texto = await pagina.Locator("#" + idDaAba).InnerTextAsync();
        var achado = UltimoNumero().Match(texto);
        return achado.Success ? int.Parse(achado.Value, PtBr) : throw new InvalidOperationException($"A aba {idDaAba} não mostrou contagem: \"{texto}\".");
    }

    /// <summary>Dinheiro como a tela mostra ("R$ 1.234,56", "−R$ 10,00") em decimal.</summary>
    public static decimal Dinheiro(string texto)
    {
        var achado = Regex.Match(texto, @"(−|-)?\s*R\$\s*([\d.]+,\d{2})");
        if (!achado.Success) throw new InvalidOperationException($"Não achei valor em dinheiro em \"{texto}\".");
        var valor = decimal.Parse(achado.Groups[2].Value, NumberStyles.Number, PtBr);
        return achado.Groups[1].Success ? -valor : valor;
    }

    /// <summary>Dinheiro como a tela escreve, para digitar e para conferir ("1.234,56").</summary>
    public static string ParaDigitar(decimal valor) => valor.ToString("N2", PtBr);

    /// <summary>Escolhe a opção de um menu de chip (MenuDeChip) pelo texto: abre o chip e clica a opção.</summary>
    public static async Task EscolherNoChipAsync(IPage pagina, string idDoChip, string? texto = null)
    {
        await pagina.Locator("#" + idDoChip).ClickAsync();
        var opcoes = pagina.Locator($"[id^='{idDoChip}-op-']");
        await (texto is null ? opcoes.First : opcoes.Filter(new() { HasText = texto }).First).ClickAsync();
    }

    /// <summary>Um sufixo para o dado inventado de cada rodada não colidir com o da rodada anterior.</summary>
    public static string Sufixo() => Random.Shared.Next(1000, 9999).ToString(PtBr);

    /// <summary>
    /// Agenda aberta num feriado (dossiê 7): o Agendar do topo fica desligado e o atalho leva ao próximo dia útil. Quem precisa
    /// marcar usa o atalho, como a recepção faria; em dia que atende, não faz nada.
    /// </summary>
    public static async Task SairDoFeriadoNaAgendaAsync(IPage pagina)
    {
        var atalho = pagina.Locator("[data-acao=proximo-dia-util]");
        if (await atalho.CountAsync() == 0) return;
        await atalho.First.ClickAsync();
        await Assertions.Expect(pagina.Locator("[data-acoes-da-pagina] [data-acao=agendar]")).ToBeEnabledAsync();
    }

    /// <summary>
    /// ADENDO v88: telas juntadas numa porta (PortasDaClinica): o menu tem um item só e a tela, as abas-link. Abre pelo primeiro item
    /// do menu que existir (o nome novo da porta ou o de hoje) e clica a aba da porta, como uma pessoa.
    /// </summary>
    public static async Task PelaPortaAsync(IPage pagina, string setor, string[] itensDoMenu, string porta, string aba)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        ArgumentNullException.ThrowIfNull(itensDoMenu);
        for (var i = 0; ; i++)
        {
            try
            {
                await Menu.ClicarAsync(pagina, $"{setor} > {itensDoMenu[i]}");
                break;
            }
            catch (ItemForaDoMenuException) when (i < itensDoMenu.Length - 1)
            {
                // o menu ainda não tem este nome: tenta o próximo
            }
        }

        // CI v122 (lição 126): o clique do setor (/receber) e o do item (/repasses) saem 130 ms um do outro e a porta ainda volta 1,2 s
        // depois da aba. Antes da aba, o endereço fica parado 1,5 s (a pessoa olha a tela antes de escolher a aba).
        await EnderecoParadoAsync(pagina, 1_500);
        var link = pagina.Locator($"[data-porta={porta}] a", new() { HasText = aba });
        // CI v122 (lição 125): a navegação do menu pode terminar DEPOIS do clique na aba e devolver à porta; confere que a aba ficou e clica de novo.
        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            await link.First.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15_000 });
            if (await link.First.GetAttributeAsync("aria-current") == "page") return;
            var destino = await link.First.EvaluateAsync<string>("a => new URL(a.href, location.href).pathname.replace(/\\/$/, '')");
            await pagina.EvaluateAsync("() => { window.__cdmlAba = null; }");
            await link.First.ClickAsync();
            await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
            try
            {
                // o endereço da aba por 2 s seguidos (sem espera fixa: a contagem recomeça se a porta voltar)
                await pagina.WaitForFunctionAsync(
                    "d => { if (location.pathname.replace(/\\/$/, '') !== d) { window.__cdmlAba = null; return false; } window.__cdmlAba ??= performance.now(); return performance.now() - window.__cdmlAba > 2000; }",
                    destino, new() { Timeout = 10_000, PollingInterval = 100 });
                return;
            }
            catch (TimeoutException)
            {
                // voltou à porta: clica de novo
            }
        }
    }

    /// <summary>Espera o endereço ficar o mesmo por <paramref name="ms"/> seguidos (até 10 s; sem falhar: quem chama confere onde está).</summary>
    private static async Task EnderecoParadoAsync(IPage pagina, int ms)
    {
        await pagina.EvaluateAsync("() => { window.__cdmlParado = null; }");
        try
        {
            await pagina.WaitForFunctionAsync(
                "ms => { const u = location.pathname + location.search; const p = window.__cdmlParado; if (!p || p.u !== u) { window.__cdmlParado = { u, t: performance.now() }; return false; } return performance.now() - p.t > ms; }",
                ms, new() { Timeout = 10_000, PollingInterval = 100 });
        }
        catch (TimeoutException)
        {
            // o endereço não parou em 10 s: a aba confere de novo
        }
    }

    /// <summary>v89: o guia "Paciente novo + agendar" (toda entrada de agendar abre ele: Agenda, livre da grade, Recepção do dia, retornos).</summary>
    public static ILocator GuiaDeAgendar(IPage pagina) => pagina.Locator("[data-fluxo=paciente-agendar]");

    /// <summary>
    /// v89: agenda pelo guia, como a pessoa: o paciente pela busca (se o guia ainda pede), o profissional (se dado, ou o primeiro, se o
    /// guia ainda não tem), o próximo horário livre sugerido (se nenhum veio da origem), o tipo e o convênio (se dados) e "A receber
    /// no dia" no passo 3, para não abrir o recebimento. Espera o fim (concluído) e devolve o "Quando" e o "Com" do resumo.
    /// </summary>
    public static async Task<(string Quando, string Com)> AgendarPeloGuiaAsync(IPage pagina, string? paciente, string? profissional = null, string? tipo = null,
        string? convenio = null)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var guia = GuiaDeAgendar(pagina);
        await Assertions.Expect(guia).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var principal = guia.Locator("[data-acao=fluxo-principal]");
        if (await guia.GetAttributeAsync("data-passo") == "1")
        {
            ArgumentNullException.ThrowIfNull(paciente);
            await guia.Locator("#ep-busca").FillAsync(paciente);
            await guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).Filter(new() { HasText = paciente }).First.ClickAsync();
            await Assertions.Expect(principal).ToBeEnabledAsync();
            await principal.ClickAsync();
        }

        await Assertions.Expect(guia).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });
        if (profissional is not null || string.IsNullOrEmpty(await guia.Locator("#fa-com").GetAttributeAsync("data-valor")))
        {
            await EscolherAsync(guia, "fa-com", profissional);
        }

        // Como a pessoa: o tipo e o convênio, depois o horário. O tipo muda a duração e a procura; o livre clicado na grade já vem
        // escolhido e continua se ainda couber (CI v89: trocar o tipo apagava o horário e o "Próximo" ficava desligado).
        if (tipo is not null && await guia.Locator("#fa-tipo").CountAsync() > 0) await EscolherAsync(guia, "fa-tipo", tipo);
        if (convenio is not null) await EscolherAsync(guia, "fa-convenio", convenio);
        var resumoQuando = guia.Locator("[data-resumo-do-fluxo] .resumo-acao__linha").Filter(new() { HasText = "Quando" });
        var resumoCom = guia.Locator("[data-resumo-do-fluxo] .resumo-acao__linha").Filter(new() { HasText = "Com" });
        if ((await resumoQuando.InnerTextAsync()).Contains('—', StringComparison.Ordinal) || (await resumoCom.InnerTextAsync()).Contains('—', StringComparison.Ordinal))
        {
            var usar = guia.Locator("[data-acao=fluxo-usar-horario]");
            await Assertions.Expect(usar).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await usar.ClickAsync();
            await Assertions.Expect(resumoCom).Not.ToContainTextAsync("—");
        }

        await Assertions.Expect(principal).ToBeEnabledAsync();
        await principal.ClickAsync();
        await Assertions.Expect(guia).ToHaveAttributeAsync("data-passo", "3", new() { Timeout = 15_000 });
        var aReceber = guia.Locator("#fa-pagamento [data-valor=areceber]");
        if (await aReceber.CountAsync() > 0) await aReceber.ClickAsync();
        var quando = (await resumoQuando.InnerTextAsync()).Replace("Quando", string.Empty, StringComparison.Ordinal).Trim();
        var com = (await guia.Locator("[data-resumo-do-fluxo] .resumo-acao__linha").Filter(new() { HasText = "Com" }).InnerTextAsync())
            .Replace("Com", string.Empty, StringComparison.Ordinal).Trim();
        await principal.ClickAsync();
        await Assertions.Expect(guia).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
        return (quando, com);
    }

    /// <summary>Fecha o guia (concluído ou não) e espera ele sumir.</summary>
    public static async Task FecharOGuiaAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var guia = GuiaDeAgendar(pagina);
        var fechar = guia.Locator("[data-acao=fluxo-fechar]");
        if (await fechar.CountAsync() > 0) await fechar.ClickAsync();
        else await pagina.Locator("[data-flutuante=paciente-agendar] .flutua__fechar button").ClickAsync();
        await Assertions.Expect(guia).ToHaveCountAsync(0);
    }

    /// <summary>A janela aberta (modal ou pop-out) com o título dado.</summary>
    public static ILocator Janela(IPage pagina, string titulo) =>
        pagina.Locator("[role=dialog], [role=alertdialog]").Filter(new() { Has = pagina.GetByRole(AriaRole.Heading, new() { Name = titulo }) });

    /// <summary>
    /// O detalhe grande da lista (telas-grandes.md): fica aberto depois de um ato, com as próximas ações no rodapé. Para voltar à
    /// lista (trocar de aba, abrir outra linha), fecha com Esc, como uma pessoa.
    /// </summary>
    public static async Task FecharDetalheAsync(IPage pagina)
    {
        var detalhe = pagina.Locator("[data-detalhe-grande]");
        if (await detalhe.CountAsync() == 0 || !await detalhe.First.IsVisibleAsync()) return;
        await pagina.Keyboard.PressAsync("Escape");
        await Microsoft.Playwright.Assertions.Expect(detalhe).ToHaveCountAsync(0);
    }

    /// <summary>
    /// Gera o acesso ao portal no pop-out aberto. v86: quando o paciente já tem acesso, o primeiro clique só avisa que a senha
    /// anterior deixa de valer ([data-confirmar-nova-senha]); o segundo gera. Espera o estado, nunca o tempo.
    /// </summary>
    public static async Task GerarAcessoAoPortalAsync(IPage p)
    {
        var gerar = p.Locator("[data-no-lugar=portal] [data-acao=gerar-portal], [data-flutuante=portal] [data-acao=gerar-portal]");
        await gerar.ClickAsync();
        var gerado = p.Locator("[data-acesso-gerado] [data-usuario]");
        await Assertions.Expect(p.Locator("[data-acesso-gerado] [data-usuario], [data-confirmar-nova-senha]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        if (await gerado.CountAsync() == 0) await gerar.ClickAsync();
        await Assertions.Expect(gerado).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    /// <summary>
    /// Escolhe no pop-out de escolha (CampoEscolha) como uma pessoa: clica no campo e na primeira opção disponível cujo texto
    /// contém <paramref name="contem"/> (sem <paramref name="contem"/>, a primeira disponível). Devolve o rótulo escolhido.
    /// </summary>
    public static async Task<string> EscolherAsync(ILocator janela, string id, string? contem = null)
    {
        // Uma escolha aberta sozinha (o horário, depois do profissional) fecha antes: um pop-out por vez.
        var aberta = janela.Locator("[data-escolha-popout]");
        if (await aberta.CountAsync() > 0 && await aberta.First.GetAttributeAsync("data-escolha-popout") != id)
        {
            // Pode já estar saindo (a animação de 160 ms): tenta o ×, e o que importa é não sobrar pop-out aberto.
            // No CI lento o clique no × às vezes se perde enquanto o pop-out ainda redesenha (v84): até 3 tentativas.
            for (var tentativa = 1; tentativa <= 3 && await janela.Locator("[data-escolha-popout]").CountAsync() > 0; tentativa++)
            {
                try { await janela.Locator("[data-escolha-popout]").First.Locator(".popout__fechar").ClickAsync(new() { Timeout = 2_000 }); }
                catch (TimeoutException) { }
                catch (PlaywrightException) { }
                try { await Assertions.Expect(janela.Locator("[data-escolha-popout]")).ToHaveCountAsync(0, new() { Timeout = 2_000 }); }
                catch (PlaywrightException) { }
            }
            await Assertions.Expect(janela.Locator("[data-escolha-popout]")).ToHaveCountAsync(0);
        }
        // A lista que acabou de fechar sai numa cópia animada (data-fantasma, lição 131): ela não conta como aberta nem é clicada.
        var lista = janela.Locator($"[data-escolha-popout='{id}']:not([data-fantasma])");
        if (await lista.CountAsync() == 0) await janela.Locator($"#{id}").ClickAsync();
        var opcoes = lista.Locator("[role=option]:not([aria-disabled=true])");
        var opcao = contem is null ? opcoes.First : opcoes.Filter(new() { HasText = contem }).First;
        var rotulo = (await opcao.Locator(".campo-escolha__rotulo").InnerTextAsync()).Trim();
        await opcao.ClickAsync();
        return rotulo;
    }

    /// <summary>
    /// Clica numa aba e espera ela ficar escolhida (aria-selected=true). Logo depois de a tela abrir, ela ainda se redesenha e
    /// um clique cedo se perde (achado de 19/11: Recados e Recepção do dia ficavam na aba anterior). Até 3 cliques.
    /// </summary>
    public static async Task AbaAsync(ILocator aba)
    {
        ArgumentNullException.ThrowIfNull(aba);
        for (var tentativa = 1; tentativa <= 3; tentativa++)
        {
            await aba.ClickAsync();
            var escolhida = await aba.GetAttributeAsync("aria-selected");
            if (escolhida is null || escolhida == "true") return;
            await aba.Page.WaitForTimeoutAsync(400 * tentativa);
            if (await aba.GetAttributeAsync("aria-selected") == "true") return;
        }

        await Assertions.Expect(aba).ToHaveAttributeAsync("aria-selected", "true");
    }

    /// <summary>A confirmação de ação sem volta (alertdialog), pelo começo do título.</summary>
    public static ILocator Confirmacao(IPage pagina, string comecoDoTitulo) =>
        pagina.GetByRole(AriaRole.Alertdialog).Filter(new() { Has = pagina.GetByRole(AriaRole.Heading, new() { NameRegex = new("^" + Regex.Escape(comecoDoTitulo)) }) });

    /// <summary>O número de um botão-aba ou contador ("Conciliadas 3" → 3).</summary>
    public static async Task<int> NumeroDoBotaoAsync(IPage pagina, string comecoDoNome)
    {
        var texto = await pagina.GetByRole(AriaRole.Button, new() { NameRegex = new("^" + Regex.Escape(comecoDoNome) + @"\s*\d") }).First.InnerTextAsync();
        var achado = UltimoNumero().Match(texto);
        return achado.Success ? int.Parse(achado.Value, PtBr) : throw new InvalidOperationException($"\"{comecoDoNome}\" não mostrou contagem: \"{texto}\".");
    }

    [GeneratedRegex(@"\d+(?!.*\d)")]
    private static partial Regex UltimoNumero();
}
