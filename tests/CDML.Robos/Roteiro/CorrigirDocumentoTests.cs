using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v119, o botão "Corrigir" (dono), pelo menu real da prévia em 1366 e 1024 (dados fictícios): o médico emite um laudo sem atendimento,
/// abre Corrigir na central do paciente (o fluxo nasce no passo Texto, com o texto de antes), desiste (nada muda), corrige de novo
/// acrescentando uma frase e emite. O novo tem a frase e outro número; o antigo fica cancelado "substituído pelo nº X", e a conferência
/// pelo código diz o mesmo. O laudo é só deste robô (título com marca própria): nenhum outro robô procura por ele.
/// </summary>
public sealed class CorrigirDocumentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Fluxo = "[data-fluxo=novo-documento]";

    [FatoDoRoteiro]
    public Task Medico_corrige_um_laudo_emitido_em_1366() => CorrigirAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Medico_corrige_um_laudo_emitido_em_1024() => CorrigirAsync(1024, 768);

    private async Task CorrigirAsync(int largura, int altura)
    {
        var marca = $"{largura} {Guid.NewGuid().ToString("N")[..4]}";
        var titulo = $"Laudo do robô da correção {marca}";
        const string TextoDeAntes = "Exame fictício do robô sem alterações.";
        const string Frase = "Vesícula biliar sem cálculos.";
        await RodarAsync($"Roteiro · Corrigir documento em {largura}", async s =>
        {
            var p = s.Pagina;
            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/");
                await Menu.IrAsync(s, "Consultório", "Documentos");
                var linhas = p.Locator("[data-pacientes-do-dia] [data-paciente]");
                await Expect(linhas.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                // Um paciente fora de atendimento (o "Emitir sem atendimento" está no detalhe), do fim da lista: o primeiro é o dos
                // robôs de medidas e de cursor, que abrem atendimento.
                var paciente = await linhas.Filter(new() { HasNotText = "Em atendimento" }).Last.GetAttributeAsync("data-paciente")
                    ?? throw new InvalidOperationException("a prévia tem pacientes da Dra. Lívia hoje fora de atendimento");

                s.Passo("o paciente › Emitir sem atendimento › Laudo › Texto › Prévia › Emitir: o laudo a corrigir");
                // Pelo detalhe do paciente, não pela busca por nome: a prévia tem homônimos (duas "Helena Prado Nunes").
                await p.Locator($"[data-pacientes-do-dia] [data-paciente=\"{paciente}\"]").First.ClickAsync();
                await p.Locator("[data-acao=novo-documento-do-paciente]").ClickAsync(new() { Timeout = 15_000 });
                var janela = p.Locator(Fluxo);
                await Expect(janela).ToBeVisibleAsync(new() { Timeout = 15_000 });
                var tipos = janela.Locator("[data-grade-de-opcoes=nd-tipo] [data-valor=laudo]");
                if (!await tipos.IsVisibleAsync()) await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
                await tipos.ClickAsync();
                await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
                await Expect(janela.Locator("#nd-texto")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await janela.Locator("#nd-titulo").FillAsync(titulo);
                await janela.Locator("#nd-texto").FillAsync(TextoDeAntes);
                await EmitirAsync(s, janela);

                s.Passo("Documentos › o paciente › a central: o laudo válido, com Corrigir");
                var (linhaDoAntigo, numeroAntigo) = await LinhaNaCentralAsync(s, paciente, titulo, 1);
                await Expect(linhaDoAntigo).ToHaveAttributeAsync("data-situacao", "Valido");

                s.Passo("Corrigir abre o fluxo no passo Texto com o texto de antes; fechar sem emitir não muda nada");
                janela = await AbrirACorrecaoAsync(p, linhaDoAntigo, numeroAntigo);
                await Expect(janela.Locator("#nd-texto")).ToHaveValueAsync(TextoDeAntes);
                await janela.Locator("#nd-texto").FillAsync($"{TextoDeAntes} Frase que não deve ficar.");
                await p.Keyboard.PressAsync("Escape");
                await Expect(p.Locator(Fluxo)).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                (linhaDoAntigo, _) = await LinhaNaCentralAsync(s, paciente, titulo, 1);
                await Expect(linhaDoAntigo).ToHaveAttributeAsync("data-situacao", "Valido");

                s.Passo("Corrigir de novo: acrescenta a frase, dá o motivo e emite");
                janela = await AbrirACorrecaoAsync(p, linhaDoAntigo, numeroAntigo);
                await janela.Locator("#nd-texto").FillAsync($"{TextoDeAntes} {Frase}");
                await janela.Locator("#nd-motivo-correcao").FillAsync("Faltou a vesícula");
                var folha = await EmitirAsync(s, janela);
                await Expect(folha.Locator(".doc-v8__texto").First).ToContainTextAsync(Frase);

                s.Passo("A central: o novo válido corrige o antigo; o antigo cancelado aponta para o novo");
                await LinhaNaCentralAsync(s, paciente, titulo, 2);
                var central = p.Locator("[data-central-de-documentos] tr[data-documento-central]").Filter(new() { HasText = titulo });
                var antigo = central.Filter(new() { Has = p.Locator("td.num", new() { HasTextRegex = new Regex($"^{Regex.Escape(numeroAntigo)}$") }) });
                await Expect(antigo).ToHaveAttributeAsync("data-situacao", "Cancelado");
                await Expect(antigo).ToContainTextAsync(new Regex(@"Corrigido: substituído pelo nº \S+\. Faltou a vesícula"));
                await Expect(antigo.Locator("[data-acao=corrigir-documento]")).ToHaveCountAsync(0);
                var novo = central.Filter(new() { HasNot = p.Locator("td.num", new() { HasTextRegex = new Regex($"^{Regex.Escape(numeroAntigo)}$") }) });
                await Expect(novo).ToHaveAttributeAsync("data-situacao", "Valido");
                await Expect(novo).ToContainTextAsync($"corrige o nº {numeroAntigo}");
                var numeroNovo = (await novo.Locator("td.num").InnerTextAsync()).Trim();
                var codigoAntigo = (await antigo.Locator("[data-codigo]").InnerTextAsync()).Trim();
                await p.Keyboard.PressAsync("Escape");

                s.Passo("A conferência pelo código do antigo: cancelado, substituído pelo novo");
                await s.IrParaAsync($"/consultorio/conferir?codigo={Uri.EscapeDataString(codigoAntigo)}");
                await Expect(p.Locator("[data-substituido-por]")).ToHaveAttributeAsync("data-substituido-por", numeroNovo, new() { Timeout = 15_000 });
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura);
    }

    /// <summary>Avança até a Prévia e emite; devolve a folha emitida (a da página, não a folha viva do pop-out).</summary>
    private static async Task<ILocator> EmitirAsync(Sessao s, ILocator janela)
    {
        var p = s.Pagina;
        var proximo = janela.Locator("[data-acao=fluxo-principal]");
        for (var i = 0; i < 4 && !(await janela.Locator("[data-fluxo-onde]").InnerTextAsync()).Contains("Prévia", StringComparison.Ordinal); i++)
        {
            await proximo.ClickAsync();
            await s.EsperarAsync();
        }

        await Expect(janela.Locator("[data-fluxo-onde]")).ToContainTextAsync("Prévia");
        await p.EvaluateAsync("() => { window.print = () => {}; }");
        await proximo.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/consultorio/(imprimir/)?documento/"), new() { Timeout = 20_000 });
        var folha = p.Locator("article.documento-clinico[data-documento=Laudo]");
        await Expect(folha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-fluxo=novo-documento], [data-fantasma]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        return folha;
    }

    /// <summary>Menu › Documentos › a linha do paciente › a central: espera <paramref name="quantos"/> laudos deste robô e devolve o primeiro e o número.</summary>
    private static async Task<(ILocator Linha, string Numero)> LinhaNaCentralAsync(Sessao s, string paciente, string titulo, int quantos)
    {
        var p = s.Pagina;
        // Pelo Início: a folha impressa não tem o menu, e nada fica aberto antes da troca de menu.
        await s.IrParaAsync("/");
        await Menu.IrAsync(s, "Consultório", "Documentos");
        await p.Locator($"[data-pacientes-do-dia] [data-paciente=\"{paciente}\"]").First.ClickAsync();
        var linhas = p.Locator("[data-central-de-documentos] tr[data-documento-central]").Filter(new() { HasText = titulo });
        await Expect(linhas).ToHaveCountAsync(quantos, new() { Timeout = 15_000 });
        var linha = linhas.Last;
        return (linha, (await linha.Locator("td.num").InnerTextAsync()).Trim());
    }

    /// <summary>Corrigir na linha: o fluxo abre direto no passo Texto, com o título "Corrigir" e o aviso do número que será cancelado.</summary>
    private static async Task<ILocator> AbrirACorrecaoAsync(IPage p, ILocator linha, string numero)
    {
        await linha.Locator("[data-acao=corrigir-documento]").ClickAsync();
        var janela = p.Locator(Fluxo);
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(janela.Locator("#nd-texto")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(janela.Locator("[data-aviso-correcao]")).ToContainTextAsync($"nº {numero}");
        await Expect(janela).ToContainTextAsync(new Regex($@"Corrigir .*nº {Regex.Escape(numero)}"));
        return janela;
    }
}
