using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Rodada v83 (dono, 27/11/2026: documento sem chaves; Chefe): (1) em nenhuma tela de documento (a lista, Meus modelos, cada passo da
/// emissão, a prévia e a folha emitida) aparece "{" nem "[falta"; (2) o pé de impressão ("Impresso
/// por …") só existe no papel: em 390 px, com o navegador do Safari (sem CSSMarginRule, o caminho do rodapé fixo), a tela não mostra.
/// </summary>
public sealed partial class DocumentosSemChavesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Fluxo = "[data-fluxo=novo-documento]";

    private const string UaDoSafari =
        "Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1";

    [FatoDoRoteiro]
    public Task Nenhuma_tela_de_documento_mostra_chave_nem_falta() => RodarAsync("Documentos · sem chaves em nenhuma tela", async s =>
    {
        var p = s.Pagina;
        s.Passo("ver como profissional (a Dra. Lívia)");
        await s.IrParaAsync("/previa/ver-como?perfil=profissional");
        await Menu.IrAsync(s, "Consultório", "Documentos");
        await LimpoAsync(s, p.Locator("main"), "lista de documentos");

        s.Passo("Meus modelos: a lista e o editor de modelo");
        await s.IrParaAsync("/consultorio/modelos");
        await LimpoAsync(s, p.Locator("main"), "Meus modelos");
        if (await p.Locator("#mt-texto").CountAsync() > 0)
        {
            (await p.Locator("#mt-texto").InputValueAsync()).Should().NotContain("{", "o modelo não oferece chaves");
        }

        await s.IrParaAsync("/consultorio/documentos");
        s.Passo("a emissão, passo a passo, com um paciente que tem algo faltando na ficha");
        await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
        await Expect(p.Locator(Fluxo)).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var hoje = p.Locator($"{Fluxo} [data-lista-de-escolha=nd-hoje] button[data-valor]");
        for (var i = 0; i < Math.Min(6, await hoje.CountAsync()); i++)
        {
            await hoje.Nth(i).ClickAsync();
            await s.EsperarAsync();
            if (await p.Locator($"{Fluxo} [data-completar-ficha]").CountAsync() > 0) break;
            await p.Locator($"{Fluxo} [data-acao=trocar-paciente]").First.ClickAsync();
            await s.EsperarAsync();
        }

        await LimpoAsync(s, p.Locator(Fluxo), "passo Paciente");
        await ProximoAsync(s);
        await p.Locator($"{Fluxo} [data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
        await LimpoAsync(s, p.Locator(Fluxo), "passo Tipo");
        await ProximoAsync(s);
        if (await p.Locator($"{Fluxo} #nd-especialidade").CountAsync() > 0) await PreencherAsync(p.Locator($"{Fluxo} #nd-especialidade"), "Clínica médica");
        await PreencherAsync(p.Locator($"{Fluxo} #nd-texto"), "Laudo fictício do robô: exame clínico sem alterações.");
        await LimpoAsync(s, p.Locator(Fluxo), "passo Texto, com a folha ao lado");
        for (var i = 0; i < 4 && !(await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync()).Contains("Prévia", StringComparison.Ordinal); i++)
        {
            await ProximoAsync(s);
        }

        await Expect(p.Locator("[data-folha-viva]").First).ToBeVisibleAsync();
        await LimpoAsync(s, p.Locator(Fluxo), "Prévia");

        s.Passo("Emitir e imprimir: a folha emitida");
        await p.EvaluateAsync("() => { window.print = () => {}; }");
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("consultorio/(imprimir/)?documento/"), new() { Timeout = 20_000 });
        await Expect(p.Locator("article.declaracao").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await LimpoAsync(s, p.Locator("article.declaracao").First, "folha emitida");
    });

    [FatoDoRoteiro]
    public async Task O_pe_de_impressao_nao_aparece_na_tela_do_Safari_em_390()
    {
        // O navegador do Safari: UA do iPhone e sem CSSMarginRule (cdml-folha.js marca html.impressao-sem-caixas: a margem vem da folha).
        var contexto = await Ambiente.Navegador.NewContextAsync(new()
        {
            BaseURL = Ambiente.Servidor.Endereco,
            StorageStatePath = Ambiente.ArquivoDaSessao,
            ViewportSize = new() { Width = 390, Height = 844 },
            UserAgent = UaDoSafari,
            Locale = "pt-BR",
            TimezoneId = "America/Sao_Paulo",
            IsMobile = true,
            HasTouch = true,
        });
        await contexto.AddInitScriptAsync("try { delete window.CSSMarginRule; Object.defineProperty(window, 'CSSMarginRule', { value: undefined, configurable: true }); } catch (e) {}");
        var p = await contexto.NewPageAsync();
        try
        {
            // Uma folha A4 de endereço fixo (a folha do RDO do dia, como Master): o pé de impressão é o mesmo de toda folha (MainLayout).
            await p.GotoAsync("/previa/ver-como?perfil=master");
            var hoje = Ajuda.Hoje.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            await p.GotoAsync($"/relatorios/imprimir?tipo=Rdo&de={hoje}&ate={hoje}");
            await Expect(p.Locator("article.declaracao, [data-relatorio-a4]").First).ToBeVisibleAsync(new() { Timeout = 20_000 });
            await p.WaitForTimeoutAsync(500);

            (await p.EvaluateAsync<bool>("() => document.documentElement.classList.contains('impressao-sem-caixas')"))
                .Should().BeTrue("sem CSSMarginRule o cdml.js usa o caminho do rodapé fixo (Safari)");

            // Na TELA: nada de "Impresso por", nem no texto nem no body::after.
            (await p.Locator("body").InnerTextAsync()).Should().NotContain("Impresso por", "o pé de impressão é só do papel");
            var naTela = await p.EvaluateAsync<string>("() => getComputedStyle(document.body, '::after').content");
            naTela.Should().BeOneOf(["none", "normal", "\"\"", ""], "no modo tela o body::after fica vazio (vazava no Safari)");

            // No PAPEL (dono, 02/12/2026): também sem o pé "Impresso por"; a margem de 18 × 20 mm vem da própria folha.
            await p.EmulateMediaAsync(new() { Media = Media.Print });
            await p.WaitForTimeoutAsync(300);
            var noPapel = await p.EvaluateAsync<string>("() => getComputedStyle(document.body, '::after').content");
            noPapel.Should().NotContain("Impresso", "a folha não leva mais o pé de quem imprimiu");
            var recuo = await p.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.declaracao')).paddingLeft");
            recuo.Should().NotBe("0px", "sem caixas de margem, a margem real vem da folha");
        }
        finally
        {
            await contexto.CloseAsync();
        }
    }

    private static async Task LimpoAsync(Sessao s, ILocator onde, string tela)
    {
        var texto = await onde.InnerTextAsync();
        texto.Should().NotContain("{", $"{tela}: documento sem chaves (dono, 27/11/2026)").And.NotContain("[falta", $"{tela}: o que falta fica fora da folha");
        await s.ConferirAsync(tela);
    }

    private static async Task ProximoAsync(Sessao s)
    {
        var p = s.Pagina;
        var antes = await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync();
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p.Locator($"{Fluxo} [data-fluxo-onde]")).Not.ToHaveTextAsync(antes, new() { Timeout = 10_000 });
        await s.EsperarAsync();
    }

    private static async Task PreencherAsync(ILocator campo, string texto)
    {
        await campo.FillAsync(texto);
        await campo.PressAsync("Tab");
    }
}
