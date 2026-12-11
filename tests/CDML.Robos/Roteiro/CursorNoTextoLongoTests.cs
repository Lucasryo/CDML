using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v119 (defeito da produção, relato do médico do ultrassom, 10/12/2026): ao digitar o laudo, o cursor pulava sozinho para o fim do
/// texto no meio da frase. O robô digita rápido no MEIO de um texto longo, com a rede lenta de clínica (atraso nas duas mãos da
/// conexão do Blazor), e confere que o texto entra onde o cursor estava e que o cursor fica logo depois dele. Pelo menu, como o
/// médico: Consultório › Documentos › Novo documento › Laudo; a evolução do atendimento (Consultório › Meu dia); e o laudo
/// dentro do atendimento (aba Exames e laudos). Também conta quantas vezes o servidor regravou o campo em foco: tem de ser zero.
/// </summary>
public sealed class CursorNoTextoLongoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Fluxo = "[data-fluxo=novo-documento]";

    /// <summary>O atraso de rede de clínica em cada mão (ida e volta), em milissegundos.</summary>
    private const int Atraso = 300;

    /// <summary>
    /// O atraso na conexão do Blazor (WebSocket), na ida e na volta, na ordem: o throttling do DevTools não atrasa WebSocket.
    /// Cada mensagem sai (e chega) <c>window.__atraso</c> ms depois, sem trocar a ordem.
    /// </summary>
    private const string RedeLenta = """
        (() => {
          const Nativo = window.WebSocket;
          window.__atraso = window.__atraso || 0;
          window.__recebidas = 0;
          class Lento extends Nativo {
            constructor(...a) {
              super(...a);
              const enviar = super.send.bind(this);
              this.send = d => { const t = window.__atraso; if (!t) return enviar(d); setTimeout(() => { if (this.readyState === 1) enviar(d); }, t); };
              let dono = null;
              super.onmessage = ev => { const t = window.__atraso; if (!dono) return; const entregar = () => { window.__recebidas++; dono.call(this, ev); }; if (!t) entregar(); else setTimeout(entregar, t); };
              Object.defineProperty(this, 'onmessage', { get: () => dono, set: f => { dono = f; }, configurable: true });
            }
          }
          window.WebSocket = Lento;
          // A prova da causa: cada vez que alguém (o Blazor) regrava o valor do campo em foco enquanto a rede está lenta.
          window.__regravacoes = 0;
          const d = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value');
          Object.defineProperty(HTMLTextAreaElement.prototype, 'value', { get() { return d.get.call(this); }, set(v) {
            if (window.__atraso && document.activeElement === this) window.__regravacoes++;
            d.set.call(this, v); }, configurable: true });
        })();
        """;

    private const string TextoLongo =
        "FÍGADO: dimensões normais, contornos regulares e ecotextura homogênea.\n" +
        "VESÍCULA BILIAR: normodistendida, paredes finas, sem cálculos no interior.\n" +
        "VIAS BILIARES: sem dilatação intra ou extra-hepática.\n" +
        "PÂNCREAS: visualizado parcialmente, sem alterações nas porções vistas.\n" +
        "BAÇO: dimensões normais e ecotextura homogênea.\n" +
        "RINS: tópicos, de forma e dimensões normais, boa diferenciação corticomedular.\n" +
        "IMPRESSÃO: exame dentro da normalidade (texto fictício do robô).";

    private const string Inserido = "e bordas finas, ";

    [FatoDoRoteiro]
    public Task Laudo_pelo_menu_com_rede_lenta() => RodarAsync("Cursor · laudo com rede lenta", async s =>
    {
        var p = s.Pagina;
        await p.AddInitScriptAsync(RedeLenta);
        await s.IrParaAsync("/previa/ver-como?perfil=profissional");
        await s.IrParaAsync("/");
        await Menu.IrAsync(s, "Consultório", "Documentos");

        s.Passo("Novo documento › paciente de hoje › Laudo");
        await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
        await Expect(p.Locator(Fluxo)).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await p.Locator($"{Fluxo} [data-lista-de-escolha=nd-hoje] button[data-valor]").First.ClickAsync();
        await s.EsperarAsync();
        await ProximoAsync(s);
        await p.Locator($"{Fluxo} [data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
        await ProximoAsync(s);

        await DigitarNoMeioAsync(s, p.Locator($"{Fluxo} #nd-texto"), "laudo");
    });

    [FatoDoRoteiro]
    public Task Evolucao_pelo_menu_com_rede_lenta() => RodarAsync("Cursor · evolução com rede lenta", async s =>
    {
        var p = s.Pagina;
        await p.AddInitScriptAsync(RedeLenta);
        await s.IrParaAsync("/previa/ver-como?perfil=profissional");
        await s.IrParaAsync("/");
        await AbrirUmAtendimentoAsync(s);

        await DigitarNoMeioAsync(s, p.Locator("#at-texto"), "evolução");
    });

    [FatoDoRoteiro]
    public Task Laudo_do_atendimento_com_rede_lenta() => RodarAsync("Cursor · laudo do atendimento com rede lenta", async s =>
    {
        var p = s.Pagina;
        await p.AddInitScriptAsync(RedeLenta);
        await s.IrParaAsync("/previa/ver-como?perfil=profissional");
        await s.IrParaAsync("/");
        await AbrirUmAtendimentoAsync(s);

        s.Passo("Aba Exames e laudos › Laudo");
        await p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Exames e laudos" }).ClickAsync();
        await p.Locator("main [data-documentos-v8] [data-tipo-doc=Laudo]").ClickAsync();
        await s.EsperarAsync();

        await DigitarNoMeioAsync(s, p.Locator("main #doc-texto"), "laudo do atendimento");
    });

    private static async Task AbrirUmAtendimentoAsync(Sessao s)
    {
        var p = s.Pagina;
        await Menu.IrAsync(s, "Consultório", "Meu dia");
        await Ajuda.MeuDiaLidoAsync(p);
        var abrir = p.Locator("main [data-acao=continuar], main [data-acao=atender]:not([disabled])");
        if (await abrir.CountAsync() == 0 && await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").CountAsync() > 0)
        {
            await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").First.ClickAsync();
            await s.EsperarAsync();
        }
        if (await abrir.CountAsync() == 0) abrir = p.Locator("main [data-acao=atender-sem-chegada]:not([disabled])");
        (await abrir.CountAsync()).Should().BeGreaterThan(0, "a prévia tem paciente para atender");
        await Ajuda.AbrirAtendimentoAsync(p, abrir.First);
        await s.EsperarAsync();
    }

    /// <summary>
    /// Escreve o texto longo, põe o cursor no meio de uma linha e digita rápido com a rede lenta. Reprova se o texto digitado não
    /// ficou onde o cursor estava (pulou para o fim), se alguma letra sumiu, ou se o cursor saiu de logo depois do que entrou.
    /// </summary>
    private static async Task DigitarNoMeioAsync(Sessao s, ILocator campo, string onde)
    {
        var p = s.Pagina;
        await Expect(campo).ToBeVisibleAsync(new() { Timeout = 15_000 });
        s.Passo($"{onde}: o texto longo, sem pressa");
        var recebidas = await p.EvaluateAsync<int>("() => window.__recebidas");
        await campo.FillAsync(TextoLongo);
        await Expect(campo).ToHaveValueAsync(TextoLongo);
        // A resposta do servidor ao texto colado chega antes de a rede ficar lenta (senão o desenho dela contaria como regravação).
        await p.WaitForFunctionAsync("n => window.__recebidas > n", recebidas, new() { Timeout = 10_000 });

        s.Passo($"{onde}: rede lenta ({Atraso} ms em cada mão), cursor no meio da linha da vesícula, digitar rápido");
        await p.EvaluateAsync($"() => {{ window.__atraso = {Atraso}; }}");
        var meio = TextoLongo.IndexOf("sem cálculos", StringComparison.Ordinal);
        await campo.ClickAsync();
        await campo.EvaluateAsync("(el, i) => { el.focus(); el.setSelectionRange(i, i); }", meio);
        // Anota, a cada letra, onde o cursor estava (para dizer em que letra ele pulou).
        await campo.EvaluateAsync("el => { window.__cursores = []; el.addEventListener('input', () => window.__cursores.push(el.selectionStart)); }");
        await p.Keyboard.TypeAsync(Inserido, new() { Delay = 45 });
        // O robô mede o que o servidor faz DEPOIS da última letra (regravar o campo, mexer no cursor): não há estado na tela que
        // diga "nada mais vai chegar". Espera o atraso das duas mãos, com folga, e só então lê.
        // espera-fixa-justificada: medir o eco atrasado do servidor, que por definição não muda nada na tela quando está certo.
        await p.WaitForTimeoutAsync(Atraso * 4 + 1_500);

        var esperado = string.Concat(TextoLongo.AsSpan(0, meio), Inserido, TextoLongo.AsSpan(meio));
        var valor = await campo.InputValueAsync();
        var cursor = await campo.EvaluateAsync<int>("el => el.selectionStart");
        var cursores = await p.EvaluateAsync<int[]>("() => window.__cursores");
        await p.EvaluateAsync("() => { window.__atraso = 0; }");
        await s.ConferirAsync($"{onde} depois de digitar com rede lenta");

        var problemas = new List<string>();
        var regravacoes = await p.EvaluateAsync<int>("() => window.__regravacoes");
        if (regravacoes > 0)
            problemas.Add($"o servidor regravou o campo {regravacoes} vez(es) enquanto a pessoa digitava (o eco atrasado de cada tecla)");
        if (valor != esperado)
            problemas.Add($"o texto digitado não ficou onde o cursor estava. Fim do campo: \"{Fim(valor)}\"; trecho do meio: \"{Trecho(valor, meio)}\"");
        if (cursor != meio + Inserido.Length)
            problemas.Add($"o cursor saiu do lugar: está em {cursor}, devia estar em {meio + Inserido.Length} (cursores a cada letra: {string.Join(",", cursores)})");
        problemas.Should().BeEmpty($"{onde}: digitar no meio de um texto longo com rede lenta");
    }

    private static string Fim(string v) => v.Length <= 40 ? v : v[^40..];

    private static string Trecho(string v, int i) => v.Substring(Math.Max(0, i - 10), Math.Min(50, v.Length - Math.Max(0, i - 10)));

    private static async Task ProximoAsync(Sessao s)
    {
        var p = s.Pagina;
        var antes = await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync();
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p.Locator($"{Fluxo} [data-fluxo-onde]")).Not.ToHaveTextAsync(antes, new() { Timeout = 10_000 });
        await s.EsperarAsync();
    }
}
