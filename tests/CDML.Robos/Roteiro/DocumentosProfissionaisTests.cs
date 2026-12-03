using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Documentos profissionais (dono, 26/11/2026; Shared/CDML/documentos-pro): o "Novo documento" é um fluxo guiado com a folha A4 ao vivo
/// (Paciente › Tipo e modelo › Texto › [Quem assina, só o Master] › Prévia › Emitir e imprimir), pelo menu real, com os dados fictícios
/// da prévia (a Dra. Lívia Moraes é a profissional; o Master emite em nome dela).
/// </summary>
public sealed partial class DocumentosProfissionaisTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Fluxo = "[data-fluxo=novo-documento]";

    [FatoDoRoteiro]
    public Task O_medico_emite_um_laudo_pelo_fluxo_com_os_dados_da_ficha_e_a_previa() => RodarAsync("Documentos · o médico emite um laudo", async s =>
    {
        var p = s.Pagina;
        await DocumentosAsync(s, "profissional");
        await NovoAsync(s);
        var paciente = await PacienteAsync(s);

        s.Passo("Tipo: laudo");
        await p.Locator($"{Fluxo} [data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
        await ProximoAsync(s);

        s.Passo("Texto: o médico escreve o laudo; os dados da ficha vêm no cabeçalho da folha (sem marcadores, dono 27/11)");
        if (await p.Locator($"{Fluxo} #nd-especialidade").CountAsync() > 0) await PreencherAsync(p.Locator($"{Fluxo} #nd-especialidade"), "Clínica médica");
        await PreencherAsync(p.Locator($"{Fluxo} #nd-texto"), "Laudo fictício do robô: exame clínico sem alterações. Retorno em 30 dias.");
        var cabecalho = p.Locator("[data-folha-ao-lado] [data-cabecalho-do-paciente]").First;
        await Expect(cabecalho).ToContainTextAsync(paciente, new() { Timeout = 10_000 });
        await Expect(p.Locator("[data-folha-ao-lado]").First).ToContainTextAsync("exame clínico sem alterações");
        await SemChavesNemFaltaAsync(p.Locator(Fluxo));

        await AteAPreviaAsync(s);
        await Expect(p.Locator("[data-folha-viva]").First).ToContainTextAsync(paciente);
        await s.ConferirAsync("prévia do laudo");

        await EmitirAsync(s);
        await Expect(p.Locator("main")).ToContainTextAsync(paciente);
        await s.ConferirAsync("laudo emitido, na impressão");
    });

    [FatoDoRoteiro]
    public Task O_Master_emite_um_atestado_em_nome_da_Dra_e_ela_ve_o_aviso_e_cancela() => RodarAsync("Documentos · Master em nome da Dra.", async s =>
    {
        var p = s.Pagina;
        await DocumentosAsync(s, "master");
        await NovoAsync(s);
        var paciente = await PacienteAsync(s);

        s.Passo("Tipo: atestado");
        await p.Locator($"{Fluxo} [data-grade-de-opcoes=nd-tipo] [data-valor=atestado]").ClickAsync();
        await ProximoAsync(s);
        await ProximoAsync(s); // o texto do atestado (1 dia por padrão)

        s.Passo("Quem assina: a Dra. Lívia Moraes (o Master escolhe)");
        var dra = p.Locator($"{Fluxo} [data-assinantes] [data-assinante]").Filter(new() { HasText = "Lívia" }).First;
        await Expect(dra).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await dra.Locator("input[type=radio]").CheckAsync();
        await Expect(dra).ToHaveAttributeAsync("data-escolhido", "true");

        await AteAPreviaAsync(s);
        s.Passo("a prévia é a folha com o nome e o carimbo da Dra.; a folha não cita o Master");
        var previa = p.Locator("[data-folha-viva]").First;
        await Expect(previa).ToContainTextAsync("Lívia");
        await EmitirAsync(s);
        await Expect(p.Locator("main")).ToContainTextAsync("Lívia");
        (await p.Locator("main").InnerTextAsync()).Should().NotContain("Master", "a folha é documento da médica");
        await s.ConferirAsync("atestado emitido em nome da Dra.");

        s.Passo("a Dra. (ver como profissional) vê o aviso no sino e a lista dos emitidos em seu nome");
        await s.IrParaAsync("/previa/ver-como?perfil=profissional");
        await p.Locator("[data-sino]").First.ClickAsync();
        var central = p.Locator("#central-avisos");
        await Expect(central).ToContainTextAsync("Documentos emitidos em seu nome", new() { Timeout = 15_000 });
        await central.GetByText("Documentos emitidos em seu nome").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("emitidos-em-meu-nome=1"), new() { Timeout = 15_000 });
        // O painel do sino continua aberto depois do clique no aviso (a tela não troca, só o endereço) e cobre a lista: fecha com Esc.
        if (await central.IsVisibleAsync()) { await p.Keyboard.PressAsync("Escape"); await Expect(central).ToBeHiddenAsync(); }
        var linha = p.Locator("[data-lista-em-meu-nome] tr[data-em-nome]").Filter(new() { HasText = paciente }).First;
        await Expect(linha).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("a Dra. cancela com motivo");
        await linha.Locator("[data-acao=cancelar-em-meu-nome]").ClickAsync();
        var form = p.Locator("[data-form-cancelar-em-meu-nome]").First;
        await Expect(form).ToBeVisibleAsync();
        await PreencherAsync(form.Locator("#em-nome-motivo"), "Paciente pediu outro período (fictício)");
        await form.Locator("[data-acao=confirmar-cancelamento-em-meu-nome]").ClickAsync();
        await Expect(p.Locator("[data-lista-em-meu-nome] tr[data-em-nome]").Filter(new() { HasText = paciente }).First)
            .ToHaveAttributeAsync("data-situacao", new Regex("Cancel"), new() { Timeout = 15_000 });
        await s.ConferirAsync("documento cancelado pela Dra.");
    });

    [FatoDoRoteiro]
    public Task O_gerente_nao_emite_documento() => RodarAsync("Documentos · o gerente não emite", async s =>
    {
        var p = s.Pagina;
        await DocumentosAsync(s, "gerente");
        var novo = p.Locator("[data-acao=novo-documento]").First;
        if (await novo.CountAsync() == 0) return;   // nem o botão aparece: não emite
        if (await novo.IsDisabledAsync()) return;   // aparece desligado, com a dica
        await novo.ClickAsync();
        await Expect(p.Locator("main, [role=dialog]").GetByText("Você não emite documento").First).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(p.Locator($"{Fluxo} [data-acao=fluxo-principal]:not([disabled])")).ToHaveCountAsync(0);
    });

    [FatoDoRoteiro]
    public Task Campo_faltando_na_ficha_aparece_destacado_e_completa_sem_sair() => RodarAsync("Documentos · campo faltando na ficha", async s =>
    {
        var p = s.Pagina;
        await DocumentosAsync(s, "profissional");

        // Procura, entre os pacientes do dia, um com algo faltando na ficha (a semente tem: Bento sem endereço). O aviso começa no passo Paciente.
        await NovoAsync(s);
        for (var tentativa = 0; tentativa < 6; tentativa++)
        {
            await PacienteAsync(s, tentativa, avancar: false);
            if (await p.Locator($"{Fluxo} [data-completar-ficha]").CountAsync() > 0) break;
            await p.Locator($"{Fluxo} [data-acao=trocar-paciente]").First.ClickAsync();
            await s.EsperarAsync();
        }

        await Expect(p.Locator($"{Fluxo} [data-completar-ficha]").First).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await ProximoAsync(s);

        s.Passo("Tipo: laudo; no passo Texto, o que falta aparece FORA da folha, destacado, com o atalho");
        await p.Locator($"{Fluxo} [data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
        await ProximoAsync(s);
        if (await p.Locator($"{Fluxo} #nd-especialidade").CountAsync() > 0) await PreencherAsync(p.Locator($"{Fluxo} #nd-especialidade"), "Clínica médica");
        await PreencherAsync(p.Locator($"{Fluxo} #nd-texto"), "Laudo fictício do robô: avaliação clínica sem alterações.");
        var aviso = p.Locator($"{Fluxo} [data-previa-falta]").First;
        await Expect(aviso).ToBeVisibleAsync(new() { Timeout = 10_000 });
        var falta = (await aviso.GetAttributeAsync("data-falta-na-ficha") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        falta.Should().NotBeEmpty("o aviso diz quais dados faltam");
        await Expect(aviso).ToContainTextAsync("na ficha");

        s.Passo("o cabeçalho da folha não mostra o dado que falta, nem \"falta\" nem chaves");
        foreach (var chave in falta)
        {
            await Expect(p.Locator($"[data-folha-ao-lado] [data-cabecalho-do-paciente] [data-dado={chave}]")).ToHaveCountAsync(0);
        }

        await SemChavesNemFaltaAsync(p.Locator("[data-folha-ao-lado]").First);

        s.Passo("na prévia, o mesmo aviso com o atalho para completar a ficha SEM sair do fluxo (abre a ficha em outra aba)");
        await AteAPreviaAsync(s);
        await Expect(p.Locator($"{Fluxo} [data-previa-falta]")).ToBeVisibleAsync();
        var link = p.Locator($"{Fluxo} [data-previa-falta] [data-acao=completar-ficha]").First;
        (await link.GetAttributeAsync("target")).Should().Be("_blank", "completa a ficha em outra aba; o documento fica aberto");
        (await link.GetAttributeAsync("href")).Should().MatchRegex("pacientes/[0-9a-f-]{36}");
        var aba = await p.Context.RunAndWaitForPageAsync(() => link.ClickAsync());
        await aba.WaitForLoadStateAsync();
        aba.Url.Should().MatchRegex("/pacientes/[0-9a-f-]{36}");
        await aba.CloseAsync();

        s.Passo("de volta: o fluxo continua aberto e relê a ficha");
        await Expect(p.Locator(Fluxo)).ToBeVisibleAsync();
        await p.Locator($"{Fluxo} [data-previa-falta] [data-acao=ler-ficha-de-novo]").First.ClickAsync();
        await s.EsperarAsync();
        await Expect(p.Locator(Fluxo)).ToBeVisibleAsync();
        await SemChavesNemFaltaAsync(p.Locator(Fluxo));
        await s.ConferirAsync("o que falta fica fora da folha, completa sem sair");
    });

    // ───────────────────────────── apoio ─────────────────────────────

    private static async Task DocumentosAsync(Sessao s, string perfil)
    {
        s.Passo($"prévia: ver como {perfil}");
        await s.IrParaAsync($"/previa/ver-como?perfil={perfil}");
        await Menu.IrAsync(s, "Consultório", "Documentos");
    }

    private static async Task NovoAsync(Sessao s)
    {
        s.Passo("Novo documento");
        await s.Pagina.Locator("[data-acao=novo-documento]").First.ClickAsync();
        await Expect(s.Pagina.Locator(Fluxo)).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    /// <summary>O paciente: a pílula de "Hoje" (o n-ésimo), ou a busca. Devolve o nome escolhido.</summary>
    private static async Task<string> PacienteAsync(Sessao s, int qual = 0, bool avancar = true)
    {
        var p = s.Pagina;
        var hoje = p.Locator($"{Fluxo} [data-lista-de-escolha=nd-hoje] button[data-valor]");
        if (await hoje.CountAsync() > qual)
        {
            await hoje.Nth(qual).ClickAsync();
        }
        else
        {
            await PreencherAsync(p.Locator($"{Fluxo} #ep-busca"), "a", tab: false);
            await p.Locator($"{Fluxo} [data-achado]").Nth(qual).ClickAsync(new() { Timeout = 10_000 });
        }

        var escolhido = p.Locator($"{Fluxo} [data-paciente-escolhido]").First;
        await Expect(escolhido).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await s.EsperarAsync();
        var nome = (await escolhido.InnerTextAsync()).Split('\n')[0].Replace("Trocar", string.Empty, StringComparison.Ordinal).Trim();
        s.Passo($"paciente: {nome} (os dados da ficha entram sozinhos)");
        if (avancar && await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync() is { } onde && onde.Contains("Paciente", StringComparison.Ordinal))
        {
            await ProximoAsync(s);
        }

        return nome;
    }

    private static async Task ProximoAsync(Sessao s)
    {
        var p = s.Pagina;
        var antes = await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync();
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p.Locator($"{Fluxo} [data-fluxo-onde]")).Not.ToHaveTextAsync(antes, new() { Timeout = 10_000 });
        await s.EsperarAsync();
    }

    private static async Task AteAPreviaAsync(Sessao s)
    {
        var p = s.Pagina;
        for (var i = 0; i < 4 && !(await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync()).Contains("Prévia", StringComparison.Ordinal); i++)
        {
            await ProximoAsync(s);
        }

        await Expect(p.Locator($"{Fluxo} [data-fluxo-onde]")).ToContainTextAsync("Prévia");
        await Expect(p.Locator("[data-folha-viva]").First).ToBeVisibleAsync();
    }

    /// <summary>Emitir e imprimir: grava e abre a folha da impressão (A4 de documento).</summary>
    private static async Task EmitirAsync(Sessao s)
    {
        var p = s.Pagina;
        s.Passo("Emitir e imprimir");
        await p.EvaluateAsync("() => { window.print = () => {}; }");
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        // O laudo abre em /consultorio/documento/{id}; o atestado, em /consultorio/imprimir/documento/{id}.
        await Expect(p).ToHaveURLAsync(new Regex("consultorio/(imprimir/)?documento/"), new() { Timeout = 20_000 });
        await s.EsperarAsync();
        await SemChavesNemFaltaAsync(p.Locator("article.declaracao, main").First);
    }

    /// <summary>Dono, 27/11/2026: sem chaves no documento. Nem "{" nem "[falta" no fluxo, na folha ao lado ou na folha emitida.</summary>
    private static async Task SemChavesNemFaltaAsync(ILocator onde)
    {
        var texto = await onde.InnerTextAsync();
        texto.Should().NotContain("{", "o documento não tem chaves (dono, 27/11/2026)").And.NotContain("[falta", "o que falta fica fora da folha");
    }

    private static async Task PreencherAsync(ILocator campo, string texto, bool tab = true)
    {
        await campo.FillAsync(texto);
        if (tab) await campo.PressAsync("Tab");
    }
}
