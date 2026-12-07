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
/// confere que nada rola de lado. As vistas irmãs (Mesa do dia, Salas e painel) começam no mesmo lugar da lista: trocar de vista
/// não anda a tela de lado. v116: a lista vai até a coluna da direita (que só existe com conteúdo, max(320, 16%)) ou até a borda.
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

    [FatoDoRoteiro]
    public Task Trocar_de_vista_nao_anda_a_tela_de_lado_em_1920() => TrocarDeVistaAsync(1920, 1080);

    [FatoDoRoteiro]
    public Task Trocar_de_vista_nao_anda_a_tela_de_lado_na_janela_do_dono() => TrocarDeVistaAsync(2144, 1075);

    /// <summary>Lista do dia ↔ Mesa do dia ↔ Salas e painel: o título, as pílulas das vistas e o conteúdo começam no mesmo lugar,
    /// a tela vai do menu à borda e nada rola de lado.</summary>
    private Task TrocarDeVistaAsync(int largura, int altura) => RodarAsync($"Vistas da Recepção em {largura}x{altura}", async s =>
    {
        var p = s.Pagina;
        await EntrarNaRecepcaoAsync(s);
        await Expect(p.Locator("[data-recepcao-lista] tbody tr").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        var lista = await BordasAsync(p);
        lista.Esquerda.Should().BeLessThanOrEqualTo(97, "a Lista do dia começa junto do menu");
        foreach (var (vista, endereco, pronto) in new[] { ("Mesa do dia", "/recepcao/mesa", ".area-fixa"), ("Salas e painel", "/recepcao/salas", "[data-lista]"), ("Lista do dia", "/recepcao", "[data-recepcao-lista]") })
        {
            s.Passo($"{vista}: a borda esquerda do conteúdo fica onde estava");
            await p.Locator("[data-porta=recepcao-do-dia] a.segmento").Filter(new() { HasText = vista }).ClickAsync();
            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(endereco) + "$"), new() { Timeout = 15_000 });
            await Expect(p.Locator(pronto).First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.EsperarAsync();
            var b = await BordasAsync(p);
            b.Esquerda.Should().BeApproximately(lista.Esquerda, 1, $"{vista}: a página começa no mesmo lugar da Lista do dia");
            b.Titulo.Should().BeApproximately(lista.Titulo, 1, $"{vista}: o título não anda de lado");
            b.Vistas.Should().BeApproximately(lista.Vistas, 1, $"{vista}: as pílulas das vistas não andam de lado");
            b.Conteudo.Should().BeApproximately(lista.Conteudo, 1, $"{vista}: o conteúdo começa onde a lista começava");
            b.Direita.Should().BeLessThanOrEqualTo(1, $"{vista}: a tela vai até a borda da janela");
            // v116 (dono, 06/12: "a lista fica estreita e o resto em branco"): no lugar do teto de 1440, o conteúdo vai até a coluna
            // da direita (24 de vão) ou, sem ela, até a borda; e a coluna da direita não passa de max(320, 16%).
            b.Folga.Should().BeLessThanOrEqualTo(25, $"{vista}: o conteúdo vai até a coluna da direita ou até a borda, sem faixa branca");
            b.LarguraDaDireita.Should().BeLessThanOrEqualTo(Math.Max(320, 0.16 * b.LarguraDaGrade) + 1, $"{vista}: a coluna da direita não fica com o resto da tela");
            b.SobraDeLado.Should().BeLessThanOrEqualTo(0, $"{vista} não rola de lado");
            if (vista == "Mesa do dia")
            {
                // Qualidade (revisão da v114): com 3 ou mais avisos a faixa recolhida caía no pé da tela, abaixo da área das abas.
                var abaixo = await p.EvaluateAsync<int>(@"() => { const area = document.querySelector('.pagina > .area-fixa').getBoundingClientRect().top;
                    return [...document.querySelectorAll('.pagina > .alertas-da-mesa, .pagina > .faixa-acao, .pagina > [data-mesa-falhou]')].filter(e => e.getBoundingClientRect().top > area).length; }");
                abaixo.Should().Be(0, "os avisos da mesa (abertos, recolhidos ou a falha de leitura) ficam acima da área das abas, na coluna da direita");
            }
            await CapturarAsync(p, $"{largura}-{vista.ToLowerInvariant().Replace(' ', '-')}");
        }
        s.Passo("Lista do dia em outro dia (sem o Agora): a lista vai até a borda");
        await p.Locator("[data-acao=dia-seguinte]").ClickAsync();
        await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"[?&]dia="), new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-recepcao-lista]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        var outroDia = await BordasAsync(p);
        outroDia.Folga.Should().BeLessThanOrEqualTo(25, "em outro dia a lista vai até a coluna da direita ou até a borda");
        if (outroDia.LarguraDaDireita == 0) outroDia.Folga.Should().BeLessThanOrEqualTo(1, "sem o Agora, nada fica à direita da lista: ela vai até a borda");
        outroDia.SobraDeLado.Should().BeLessThanOrEqualTo(0, "e nada rola de lado");
        await CapturarAsync(p, $"{largura}-lista-de-outro-dia");
        await s.ConferirAsync("depois de trocar de vista");
    }, largura, altura);

    /// <summary>O perfil fixo no Master (outro robô pode ter deixado o "ver como" num perfil sem Agendar: Clínica, revisão da v114) e a
    /// Recepção do dia pelo menu, como a pessoa.</summary>
    private static async Task EntrarNaRecepcaoAsync(Sessao s)
    {
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.ClicarAsync(s.Pagina, "Recepção > Recepção do dia");
    }

    private sealed record Bordas(double Esquerda, double Direita, double Titulo, double Vistas, double Conteudo, double Folga, double LarguraDaDireita,
        double LarguraDaGrade, int SobraDeLado);

    /// <summary>Onde começam a página, o título, as pílulas das vistas e o conteúdo principal (a lista, a área da mesa); e o que sobra à
    /// direita do conteúdo até a coluna da direita (o que começa depois dele) ou, sem ela, até a borda de dentro da página.</summary>
    private static async Task<Bordas> BordasAsync(IPage p)
    {
        var m = await p.EvaluateAsync<System.Text.Json.JsonElement>(@"() => {
            const r = s => document.querySelector(s).getBoundingClientRect();
            const el = document.querySelector('.pagina'), pg = el.getBoundingClientRect(), estilo = getComputedStyle(el);
            const conteudo = r('.pagina > .recepcao-lista, .pagina > .area-fixa, .pagina > .lista');
            const aDireita = [...el.children].map(e => e.getBoundingClientRect()).filter(q => q.width > 8 && q.height > 8 && q.left >= conteudo.right - 1);
            const bordaDeDentro = pg.right - parseFloat(estilo.paddingRight) - parseFloat(estilo.borderRightWidth);
            const limite = aDireita.length ? Math.min(...aDireita.map(q => q.left)) : bordaDeDentro;
            return { esquerda: pg.left, direita: innerWidth - pg.right, titulo: r('.pagina__cab h1, .pagina__cab h2').left, vistas: r('[data-porta=recepcao-do-dia]').left,
                conteudo: conteudo.left, folga: limite - conteudo.right,
                larguraDaDireita: aDireita.length ? Math.max(...aDireita.map(q => q.width)) : 0,
                larguraDaGrade: bordaDeDentro - pg.left - parseFloat(estilo.paddingLeft) - parseFloat(estilo.borderLeftWidth),
                sobraDeLado: document.documentElement.scrollWidth - document.documentElement.clientWidth };
        }");
        return new(m.GetProperty("esquerda").GetDouble(), m.GetProperty("direita").GetDouble(), m.GetProperty("titulo").GetDouble(), m.GetProperty("vistas").GetDouble(),
            m.GetProperty("conteudo").GetDouble(), m.GetProperty("folga").GetDouble(), m.GetProperty("larguraDaDireita").GetDouble(),
            m.GetProperty("larguraDaGrade").GetDouble(), m.GetProperty("sobraDeLado").GetInt32());
    }

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Ajustes da v114 em {largura}x{altura}", async s =>
    {
        var p = s.Pagina;
        await EntrarNaRecepcaoAsync(s);
        s.Passo("Recepção do dia: a marca diz Próximo; na janela larga, a tela ocupa a largura e a lista, a altura");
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
