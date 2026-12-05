using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v114, segunda parte (dono, 05/12/2026, com a cliente): a clínica atende quase tudo por uma assistência sem ANS (particular por
/// outra tabela). Com o perfil RECEPÇÃO, pelo menu, no cenário dela (o "Cartão Fictício Mais" da prévia): na chegada o "Vai por"
/// está aberto (sem o link "É por convênio?"), a escolha muda o valor na hora, o recebimento já vem pela tabela escolhida, a marca
/// do PIX mora junto do botão Receber e o botão travado diz por quê e leva até ela; no Agendar, o valor do resumo muda na escolha.
/// O robô grava só a forma do paciente reservado dele e a devolve ao particular no fim.
/// </summary>
public sealed class VaiPorDaV114Tests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Assistencia = "Cartão Fictício Mais";

    [FatoDoRoteiro] public Task No_monitor_largo() => PassarAsync(1920, 1080);
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Vai por, valor na hora e PIX junto do botão ({largura})", async s =>
    {
        var p = s.Pagina;
        var nome = Reservados.DoVaiPor(largura);
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(p, "Recepção > Recepção do dia");
            var linha = p.Locator("[data-linha]").Filter(new() { Has = p.Locator("[data-paciente]", new() { HasTextString = nome }) });
            await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            var fluxo = p.Locator("[data-fluxo=fluxo-chegada]");
            var pagamento = fluxo.Locator("[data-pagamento-da-chegada]");

            s.Passo("Chegou: o Vai por aberto e à vista, em Particular, sem link para abrir");
            await AbrirAChegadaAsync(linha, fluxo);
            if (await fluxo.Locator("#ch-convenio").GetAttributeAsync("data-valor") != "particular")
            {
                // Sobra de uma passada anterior na mesma prévia: devolve ao particular antes de começar.
                await DevolverAoParticularAsync(p, fluxo);
                await AbrirAChegadaAsync(linha, fluxo);
            }

            await Expect(fluxo.Locator("[data-acao=por-convenio]")).ToHaveCountAsync(0);
            await Expect(fluxo.Locator("#ch-convenio")).ToBeInViewportAsync();
            await Expect(fluxo.Locator("#ch-convenio-rotulo")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^Vai por"));
            var antes = Valor(await pagamento.InnerTextAsync());
            antes.Should().NotBeEmpty("o particular tem preço na tabela");
            await s.ConferirAsync($"chegada com o Vai por aberto ({largura})");
            await CapturarAsync(p, $"{largura}-chegada-1-vai-por-aberto");

            s.Passo("escolhe a assistência sem ANS: o valor muda na hora, antes de gravar");
            await Ajuda.EscolherAsync(fluxo, "ch-convenio", Assistencia);
            await Expect(pagamento).Not.ToContainTextAsync(antes, new() { Timeout = 15_000 });
            await Expect(pagamento).ToContainTextAsync("A receber");
            var depois = Valor(await pagamento.InnerTextAsync());
            depois.Should().NotBe(antes, "a assistência tem a tabela dela");
            await Expect(fluxo.Locator("#ch-convenio-dica")).ToContainTextAsync(depois);
            await Expect(fluxo.Locator("[data-fluxo-lado] [data-resumo-acao]")).ToContainTextAsync(Assistencia);
            await CapturarAsync(p, $"{largura}-chegada-2-valor-na-hora");

            s.Passo("segue: a forma é gravada antes e o recebimento já vem pelo valor da assistência");
            await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
            var receber = fluxo.Locator("[data-receber-no-fluxo] [data-acao=receber]");
            await Expect(receber).ToContainTextAsync(depois, new() { Timeout = 15_000 });
            await Expect(receber).Not.ToContainTextAsync(antes);

            s.Passo("PIX: a marca mora junto do botão Receber; o botão travado diz por quê e leva até ela");
            await fluxo.Locator("[data-forma=pix]").ClickAsync();
            var marca = fluxo.Locator("#rb-pix-conferido");
            await Expect(marca).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(receber).ToHaveAttributeAsync("aria-disabled", "true");
            // O motivo mora na caixa da marca, em atenção, colada ao botão (uma frase só, não duas).
            await Expect(fluxo.Locator("[data-pix-conferido][data-falta=sim] [data-falta-pix]")).ToContainTextAsync("marque");
            await receber.ScrollIntoViewIfNeededAsync();
            var junto = await p.EvaluateAsync<System.Text.Json.JsonElement>("""
                () => {
                  const pe = [...document.querySelectorAll('.fluxo__pe, .flutua__pe')].map(e => e.getBoundingClientRect().top).filter(t => t > 0);
                  const chao = Math.min(innerHeight, ...pe);   // o pé fixo do guia cobre o que fica abaixo dele
                  const m = document.querySelector('[data-pix-conferido]').getBoundingClientRect(), b = document.querySelector('[data-receber-no-fluxo] [data-acao=receber]').getBoundingClientRect();
                  return { marcaAVista: m.top >= 0 && m.bottom <= chao + 1, botaoAVista: b.top >= 0 && b.bottom <= chao + 1, acima: m.bottom <= b.top + 1,
                    distancia: Math.max(0, Math.max(m.top, b.top) - Math.min(m.bottom, b.bottom)), alvo: document.querySelector('label[for=rb-pix-conferido], [data-pix-conferido]').getBoundingClientRect().height,
                    sobra: document.documentElement.scrollWidth - innerWidth };
                }
                """);
            junto.GetProperty("marcaAVista").GetBoolean().Should().BeTrue("com o botão Receber à vista, a marca do PIX também está");
            junto.GetProperty("botaoAVista").GetBoolean().Should().BeTrue();
            junto.GetProperty("acima").GetBoolean().Should().BeTrue("a marca fica logo acima do botão, em qualquer largura");
            junto.GetProperty("distancia").GetDouble().Should().BeLessThanOrEqualTo(48, "a marca fica colada ao botão, não lá em cima perto do QR");
            junto.GetProperty("alvo").GetDouble().Should().BeGreaterThanOrEqualTo(44, "a marca é alvo de toque");
            junto.GetProperty("sobra").GetInt32().Should().BeLessThanOrEqualTo(1, "nada passa da largura");
            await CapturarAsync(p, $"{largura}-receber-3-pix-junto-do-botao");
            await receber.ClickAsync(new() { Force = true });   // aria-disabled: a pessoa clica; o Playwright só clica à força
            await Expect(marca).ToBeFocusedAsync();
            await Expect(fluxo.Locator("[data-receber-no-fluxo] [data-acao=receber]")).ToHaveAttributeAsync("aria-disabled", "true");
            await s.ConferirAsync($"receber travado pelo PIX ({largura})");
            await marca.CheckAsync();
            await Expect(receber).Not.ToHaveAttributeAsync("aria-disabled", "true");
            await Expect(fluxo.Locator("[data-pix-conferido]")).Not.ToHaveAttributeAsync("data-falta", "sim");
            await CapturarAsync(p, $"{largura}-receber-4-pix-conferido");

            s.Passo("sem receber: fecha; a linha da Recepção do dia mostra o nome da assistência");
            await p.Keyboard.PressAsync("Escape");
            await Expect(fluxo).ToHaveCountAsync(0);
            await Expect(linha).ToContainTextAsync(Assistencia, new() { Timeout = 15_000 });
            await CapturarAsync(p, $"{largura}-recepcao-5-linha-com-a-assistencia");

            s.Passo("devolve o paciente ao particular (a prévia é de todos os robôs)");
            await AbrirAChegadaAsync(linha, fluxo);
            await DevolverAoParticularAsync(p, fluxo);
            await Expect(linha).Not.ToContainTextAsync(Assistencia, new() { Timeout = 15_000 });

            s.Passo("Agendar, passo 2: o Vai por à vista e o valor do resumo muda na escolha");
            if (largura < 1024) await p.Locator("[data-acao=agendar]").First.EvaluateAsync("b => b.click()");
            else await p.Locator("[data-acao=agendar]").First.ClickAsync();
            var guia = Ajuda.GuiaDeAgendar(p);
            await Expect(guia).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await guia.Locator("#ep-busca").FillAsync("Bianca");
            await guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).First.ClickAsync();
            await Expect(guia.Locator("[data-acao=fluxo-principal]")).Not.ToHaveAttributeAsync("aria-disabled", "true");
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });
            await Expect(guia.Locator("#fa-convenio")).ToBeInViewportAsync(new() { Timeout = 15_000 });
            await Ajuda.EscolherAsync(guia, "fa-com", "Dra. Lívia Moraes");
            await Ajuda.EscolherAsync(guia, "fa-convenio", "Particular");
            var valor = guia.Locator("[data-valor-do-fluxo]");
            await Expect(valor).ToContainTextAsync("R$", new() { Timeout = 15_000 });
            var particular = Valor(await valor.InnerTextAsync());
            await Expect(guia.Locator("[data-escolha-popout]")).ToHaveCountAsync(0);   // o pop-out da escolha anterior ainda pode estar saindo
            await Ajuda.EscolherAsync(guia, "fa-convenio", Assistencia);
            await Expect(valor).Not.ToContainTextAsync(particular, new() { Timeout = 15_000 });
            await Expect(valor).ToContainTextAsync("R$");
            await s.ConferirAsync($"Agendar com a assistência ({largura})");
            await CapturarAsync(p, $"{largura}-agendar-6-valor-da-assistencia");
            await p.Keyboard.PressAsync("Escape");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: largura < 1024);

    private static async Task AbrirAChegadaAsync(ILocator linha, ILocator fluxo)
    {
        await linha.Locator("[data-acao-rapida=chegada]").ClickAsync();
        await Expect(fluxo.Locator("[data-chegada][data-chegada-lida] #ch-convenio")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
    }

    /// <summary>Escolhe "Particular", segue (a forma é gravada antes de receber) e fecha sem receber.</summary>
    private static async Task DevolverAoParticularAsync(IPage p, ILocator fluxo)
    {
        await Ajuda.EscolherAsync(fluxo, "ch-convenio", "Particular");
        await Expect(fluxo.Locator("#ch-convenio")).ToHaveAttributeAsync("data-valor", "particular");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(fluxo.Locator("[data-receber-no-fluxo] [data-acao=receber]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await p.Keyboard.PressAsync("Escape");
        await Expect(fluxo).ToHaveCountAsync(0);
    }

    /// <summary>O número do dinheiro num texto ("A receber R$ 173,00" → "173,00").</summary>
    private static string Valor(string texto) => System.Text.RegularExpressions.Regex.Match(texto, @"\d[\d.]*,\d{2}").Value;

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.Mouse.MoveAsync(0, 0);
        // Assentada: nenhum pop-out de escolha saindo, nenhuma animação correndo.
        await Expect(p.Locator("[data-escolha-popout]")).ToHaveCountAsync(0);
        await p.EvaluateAsync("() => Promise.all(document.getAnimations().filter(a => a.effect?.getTiming().iterations !== Infinity).map(a => a.finished.catch(() => null)))");
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"v114b-{nome}.png") });
    }
}
