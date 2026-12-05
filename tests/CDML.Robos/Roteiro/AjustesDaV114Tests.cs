using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v114 (dono, 05/12/2026, vendo a produção num monitor largo): a Recepção do dia ocupa a janela de 1680 para cima (sem faixa
/// vazia dos lados, a lista com a altura toda: cabem 14 pacientes em 1920x1080 e na janela real do dono, 2144x1075, sem a página
/// rolar junto), a marca do primeiro horário a partir de agora diz "Próximo", e o "Convênio" do guia Agendar fica à vista sem rolar:
/// à direita, abaixo do resumo, em duas colunas; antes dos horários no celular. Abaixo de 1680 a Recepção não muda: o robô só
/// confere que nada rola de lado.
/// </summary>
public sealed class AjustesDaV114Tests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Recepcao_larga_e_convenio_a_vista_em_1920() => PassarAsync(1920, 1080);

    [FatoDoRoteiro]
    public Task Recepcao_larga_e_convenio_a_vista_na_janela_do_dono() => PassarAsync(2144, 1075);

    [FatoDoRoteiro]
    public Task Recepcao_e_convenio_a_vista_em_1366() => PassarAsync(1366, 768);

    [FatoDoRoteiro]
    public Task Recepcao_e_convenio_a_vista_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Recepcao_e_convenio_a_vista_no_tablet() => PassarAsync(768, 1024);

    [FatoDoRoteiro]
    public Task Recepcao_e_convenio_a_vista_no_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Ajustes da v114 em {largura}x{altura}", async s =>
    {
        var p = s.Pagina;
        s.Passo("Recepção do dia: a marca diz Próximo; na janela larga, a tela ocupa a largura e a lista, a altura");
        await s.IrParaAsync("/recepcao");
        await Expect(p.Locator("[data-recepcao-lista] tbody tr").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        var marcas = p.Locator("[data-recepcao-lista] [data-marca-agora]");
        (await marcas.CountAsync()).Should().BeLessThanOrEqualTo(1, "a marca é uma só");
        if (await marcas.CountAsync() == 1) await Expect(marcas).ToHaveTextAsync("Próximo");
        var m = await p.EvaluateAsync<System.Text.Json.JsonElement>(@"() => {
            const pg = document.querySelector('.pagina'), q = pg.getBoundingClientRect();
            const rol = document.querySelector('[data-recepcao-lista] .tabela-rolagem');
            const th = document.querySelectorAll('[data-recepcao-lista] thead th');
            const cab = th[0].getBoundingClientRect(), caixa = rol.getBoundingClientRect();
            const agora = document.querySelector('[data-cartao-agora]');
            return {
                sobraDeLado: document.documentElement.scrollWidth - document.documentElement.clientWidth,
                esquerda: q.left, direita: innerWidth - q.right,
                paginaRola: pg.scrollHeight - pg.clientHeight, documentoRola: document.documentElement.scrollHeight - innerHeight,
                espaco: rol.clientHeight - cab.height, cabecalhoAVista: cab.top >= caixa.top - 1 && cab.bottom <= innerHeight,
                paciente: th[1].getBoundingClientRect().width,
                agoraADireita: agora ? agora.getBoundingClientRect().left >= caixa.right : null
            };
        }");
        m.GetProperty("sobraDeLado").GetInt32().Should().BeLessThanOrEqualTo(0, "a Recepção do dia não rola de lado");
        if (largura >= 1680)
        {
            m.GetProperty("esquerda").GetDouble().Should().BeLessThanOrEqualTo(97, "a tela começa junto do menu, sem faixa vazia à esquerda");
            m.GetProperty("direita").GetDouble().Should().BeLessThanOrEqualTo(1, "e vai até a borda da janela, sem faixa vazia à direita");
            m.GetProperty("paginaRola").GetInt32().Should().BeLessThanOrEqualTo(1, "só a lista rola: a página não rola junto");
            m.GetProperty("documentoRola").GetInt32().Should().BeLessThanOrEqualTo(1, "nem o documento");
            m.GetProperty("espaco").GetDouble().Should().BeGreaterThanOrEqualTo(14 * 48, "cabem 14 pacientes (linha de 48) sem rolar a lista");
            m.GetProperty("cabecalhoAVista").GetBoolean().Should().BeTrue("o cabeçalho da tabela fica à vista");
            m.GetProperty("paciente").GetDouble().Should().BeLessThanOrEqualTo(720, "a coluna do paciente respira, mas o botão não se afasta do nome");
            if (m.GetProperty("agoraADireita").ValueKind != System.Text.Json.JsonValueKind.Null)
                m.GetProperty("agoraADireita").GetBoolean().Should().BeTrue("o Agora mora na coluna da direita, ao lado da lista");
        }
        await CapturarAsync(p, $"{largura}-recepcao-do-dia");

        s.Passo("Agendar, passo 2: o Convênio à vista sem rolar (à direita, abaixo do resumo; no celular, antes dos horários)");
        // No celular e no tablet a barra de baixo pode cobrir o botão: o clique vai pelo elemento, como a pessoa que rola até ele.
        if (largura < 1024) await p.Locator("[data-acao=agendar]").First.EvaluateAsync("b => b.click()");
        else await p.Locator("[data-acao=agendar]").First.ClickAsync();
        var guia = Ajuda.GuiaDeAgendar(p);
        await Expect(guia).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await guia.Locator("#ep-busca").FillAsync("Bianca");
        await guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).First.ClickAsync();
        await Expect(guia.Locator("[data-acao=fluxo-principal]")).ToBeEnabledAsync();
        await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(guia).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });
        // Um profissional de nome (o "Qualquer profissional" mostra os livres em lista, sem a faixa de dias e horários).
        await Ajuda.EscolherAsync(guia, "fa-com", "Dra. Lívia Moraes");
        await Expect(guia.Locator("#fa-convenio")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(guia.Locator("[data-escolha-de-horario=fa-quando]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        var c = await p.EvaluateAsync<System.Text.Json.JsonElement>(@"() => {
            const campo = document.querySelector('#fa-convenio').getBoundingClientRect();
            const resumo = document.querySelector('[data-resumo-do-fluxo]').getBoundingClientRect();
            const horarios = document.querySelector('[data-escolha-de-horario=fa-quando]').getBoundingClientRect();
            return {
                aVista: campo.top >= 0 && campo.bottom <= innerHeight && campo.width > 0,
                noLado: !!document.querySelector('[data-fluxo-lado] #fa-convenio'),
                abaixoDoResumo: campo.top >= resumo.bottom - 1 && Math.abs(campo.left - resumo.left) < 2,
                antesDosHorarios: campo.bottom <= horarios.top + 1
            };
        }");
        c.GetProperty("aVista").GetBoolean().Should().BeTrue("o Convênio aparece sem rolar o guia");
        if (largura >= 768)
        {
            c.GetProperty("noLado").GetBoolean().Should().BeTrue("em duas colunas, o Convênio fica na da direita");
            c.GetProperty("abaixoDoResumo").GetBoolean().Should().BeTrue("logo abaixo do resumo");
        }
        else
        {
            c.GetProperty("noLado").GetBoolean().Should().BeFalse("numa coluna só, o Convênio sobe para junto do profissional");
            c.GetProperty("antesDosHorarios").GetBoolean().Should().BeTrue("antes da lista de horários, não no fim");
        }
        await CapturarAsync(p, $"{largura}-agendar-passo-2");
        // A escolha continua mandando no resumo: o convênio tira o valor do particular e o "Pagamento" segue a regra de sempre.
        await Ajuda.EscolherAsync(guia, "fa-convenio", "Particular");
        await Expect(guia.Locator("#fa-convenio")).ToHaveAttributeAsync("data-valor", "particular");
        await s.ConferirAsync("depois do passo 2 do Agendar");
    }, largura, altura, toque: largura < 1024);

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"v114-{nome}.png") });
    }
}
