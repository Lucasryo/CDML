using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (relatório de modernidades, item 20): o cartão se ajusta ao PRÓPRIO espaço (container queries, cartoes-ao-espaco.css).
/// O "Agora" espalha as pendências lado a lado quando tem largura e empilha quando não tem; o "Confirmar primeiro" abre em duas
/// colunas na tela larga e, no cartão estreito, desce o selo e o botão para o nome não ser espremido. Em 1366, 1024 e 390: nada
/// sai do cartão e a página não rola de lado. O robô mede o cartão e decide pelo tamanho dele, como o CSS; não depende do dia
/// (sem pendência ou sem ninguém em risco, confere só que a tela não rola de lado).
/// </summary>
public sealed class CartoesAoEspacoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Cartoes_se_ajustam_ao_espaco_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Cartoes_se_ajustam_ao_espaco_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Cartoes_se_ajustam_ao_espaco_no_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Cartões ao espaço em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        try
        {
            s.Passo("Recepção do dia: o Agora lado a lado quando o cartão tem largura, empilhado quando não tem");
            await s.IrParaAsync("/recepcao");
            await Expect(p.Locator("[data-recepcao-lista]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            // O Agora de verdade depende da hora (pode não ter pendência): a regra do CSS se prova num cartão de prova, com três
            // pendências inventadas e as mesmas classes, posto na própria tela. Assim o robô sempre tem o que medir.
            await p.EvaluateAsync(@"() => {
                const item = n => `<li class=""agora-cartao__item""><span class=""ponto-aviso"" aria-hidden=""true""></span><span class=""agora-cartao__frase"">Pendência de prova ${n} com uma frase comprida</span><a class=""botao botao--secundario botao--compacto"" href=""recepcao"">Abrir</a></li>`;
                document.querySelector('[data-recepcao-lista]').insertAdjacentHTML('beforebegin',
                    `<section class=""cartao agora-cartao"" data-cartao-de-prova><h2 class=""agora-cartao__titulo"">Agora</h2><ul class=""agora-cartao__lista"">${item(1)}${item(2)}${item(3)}</ul></section>`);
            }");
            var prova = await MedirAsync(p, "[data-cartao-de-prova]", "[data-cartao-de-prova] .agora-cartao__item", "[data-cartao-de-prova] .agora-cartao__item .botao");
            prova.Should().NotBeNull("o cartão de prova está na tela");
            prova!.Itens.Should().Be(3);
            if (prova.Largura >= 720) prova.NaMesmaLinha.Should().BeTrue($"com {prova.Largura:0} px, as pendências do Agora ficam lado a lado");
            else prova.NaMesmaLinha.Should().BeFalse($"com {prova.Largura:0} px, as pendências do Agora ficam uma embaixo da outra");
            prova.Problema.Should().BeNull("nada do Agora sai do cartão");
            await SemRolarDeLadoAsync(p, "Recepção do dia");
            await p.Locator("[data-cartao-de-prova]").ScrollIntoViewIfNeededAsync();
            await CapturarAsync(p, $"{largura}-agora-na-recepcao");
            await p.EvaluateAsync("() => document.querySelector('[data-cartao-de-prova]').remove()");
            // O cartão de verdade, quando a hora tem pendência, também não pode vazar.
            var agora = await MedirAsync(p, "[data-cartao-agora]", "[data-item-do-agora]", "[data-item-do-agora] .botao");
            if (agora is not null) agora.Problema.Should().BeNull("nada do Agora de verdade sai do cartão");

            s.Passo("Rodada do dia: o Confirmar primeiro em duas colunas na tela larga; no estreito, o botão desce");
            await s.IrParaAsync("/recepcao/rodada");
            await Expect(p.Locator("[data-confirmar-primeiro]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.EsperarAsync();
            var primeiro = await MedirAsync(p, "[data-confirmar-primeiro]", "[data-risco-de]", "[data-risco-de] .botao");
            primeiro.Should().NotBeNull("a prévia tem pacientes com risco de falta na Rodada do dia: sem o bloco não há o que medir");
            primeiro!.Itens.Should().BeGreaterThanOrEqualTo(2, "a prévia traz pelo menos dois pacientes no Confirmar primeiro: com menos não há o que medir");
            if (primeiro.Largura >= 960) primeiro.NaMesmaLinha.Should().BeTrue($"com {primeiro.Largura:0} px, o Confirmar primeiro abre em duas colunas");
            else primeiro.NaMesmaLinha.Should().BeFalse($"com {primeiro.Largura:0} px, o Confirmar primeiro fica numa coluna só");
            primeiro.TemBotao.Should().BeTrue("cada linha do Confirmar primeiro tem o botão de confirmar");
            if (primeiro.Largura < 560) primeiro.BotaoEmbaixo.Should().BeTrue("no cartão estreito, o botão desce e o nome fica com a linha toda");
            primeiro.Problema.Should().BeNull("nada do Confirmar primeiro sai do cartão");
            await SemRolarDeLadoAsync(p, "Rodada do dia");
            await p.Locator("[data-confirmar-primeiro]").ScrollIntoViewIfNeededAsync();
            await CapturarAsync(p, $"{largura}-confirmar-primeiro");
            await s.ConferirAsync("depois dos cartões");
        }
        finally
        {
            // O "ver como" vale para a prévia inteira: o robô seguinte tem de achar o Master (lição de 01/12).
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura, altura, toque: largura < 1024);

    private sealed record Medida(double Largura, int Itens, bool NaMesmaLinha, bool TemBotao, bool BotaoEmbaixo, string? Problema);

    /// <summary>Mede o cartão (nulo se não está na tela): a largura dele, se os dois primeiros itens dividem a linha, se o botão do
    /// primeiro item ficou embaixo do texto e se algum item ou botão passa da borda do cartão.</summary>
    private static async Task<Medida?> MedirAsync(IPage p, string cartao, string itens, string botoes)
    {
        if (await p.Locator(cartao).CountAsync() == 0) return null;
        var m = await p.EvaluateAsync<System.Text.Json.JsonElement>(@"([cartao, itens, botoes]) => {
            const c = document.querySelector(cartao).getBoundingClientRect();
            const li = [...document.querySelectorAll(itens)].map(e => e.getBoundingClientRect());
            const bt = [...document.querySelectorAll(botoes)].map(e => e.getBoundingClientRect());
            const fora = [...li, ...bt].find(r => r.left < c.left - 0.5 || r.right > c.right + 0.5);
            const primeiro = document.querySelector(itens);
            const b = primeiro && primeiro.querySelector('.botao');
            const texto = primeiro && primeiro.querySelector('span');
            return {
                largura: c.width, itens: li.length,
                naMesmaLinha: li.length >= 2 && Math.abs(li[0].top - li[1].top) < 2,
                temBotao: !!b,
                botaoEmbaixo: !!b && !!texto && b.getBoundingClientRect().top >= texto.getBoundingClientRect().bottom - 1,
                problema: fora ? `passa da borda do cartão: ${Math.round(fora.left)} a ${Math.round(fora.right)} (cartão ${Math.round(c.left)} a ${Math.round(c.right)})` : null
            };
        }", new[] { cartao, itens, botoes });
        return new Medida(m.GetProperty("largura").GetDouble(), m.GetProperty("itens").GetInt32(), m.GetProperty("naMesmaLinha").GetBoolean(),
            m.GetProperty("temBotao").GetBoolean(), m.GetProperty("botaoEmbaixo").GetBoolean(), m.GetProperty("problema").GetString());
    }

    private static async Task SemRolarDeLadoAsync(IPage p, string tela)
    {
        var sobra = await p.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        sobra.Should().BeLessThanOrEqualTo(0, $"{tela} não rola de lado");
    }

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
