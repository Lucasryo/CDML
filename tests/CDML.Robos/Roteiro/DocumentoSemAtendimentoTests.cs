using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Documentos › Novo documento (dono, 20/11/2026: "o médico prescreve um documento sem entrar em atendimento"), como o médico faz,
/// em cada largura, pelo fluxo guiado (Documentos profissionais, 26/11/2026): busca o paciente, escolhe o atestado, confere a
/// prévia (a mesma folha da impressão) e "Emitir e imprimir" cai na folha A4. Com
/// CDML_CAPTURAS, guarda o pop-out e a folha (dados fictícios da prévia).
/// </summary>
public sealed class DocumentoSemAtendimentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task O_medico_emite_o_atestado_sem_atendimento_em_toda_largura()
    {
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 768) })
        {
            await RodarAsync($"Documento sem atendimento em {largura}", async s =>
            {
                var p = s.Pagina;
                s.Passo("ver como profissional");
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/consultorio/documentos");
                var nome = await p.Locator("[data-pacientes-do-dia] [data-paciente]").First.GetAttributeAsync("data-paciente")
                    ?? throw new InvalidOperationException("a prévia tem pacientes da Dra. Lívia hoje");

                s.Passo("Novo documento: o fluxo guiado com a folha ao vivo (Documentos profissionais, 26/11/2026)");
                await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
                var janela = p.Locator("[data-fluxo=novo-documento]");
                await Expect(janela).ToBeVisibleAsync();
                var proximo = janela.Locator("[data-acao=fluxo-principal]");
                s.Passo($"paciente \"{nome}\" pela busca");
                await janela.Locator("#ep-busca").FillAsync(nome);
                await janela.GetByRole(AriaRole.Option).Filter(new() { HasText = nome }).First.ClickAsync();   // os achados são opções de uma lista (D046)
                await Expect(janela.Locator("[data-fluxo-onde]")).ToContainTextAsync(nome);
                await proximo.ClickAsync();
                s.Passo("Atestado");
                await janela.Locator("[data-grade-de-opcoes=nd-tipo] [data-valor=atestado]").ClickAsync();
                await proximo.ClickAsync();
                await Expect(janela.Locator("#nd-dias")).ToHaveValueAsync("1");
                await Expect(janela.Locator("[data-folha-ao-lado] [data-documento=atestado]")).ToBeVisibleAsync();
                await s.EsperarAsync();
                await CapturarAsync(p, $"novo-documento-{largura}");

                var cortado = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                cortado.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                Assert.True(cortado.Count == 0, $"Em {largura}, o Novo documento sai espremido ou cortado: {string.Join(" · ", cortado)}");

                s.Passo("Prévia: a mesma folha da impressão");
                await proximo.ClickAsync();
                await Expect(janela.Locator("[data-fluxo-onde]")).ToContainTextAsync("Prévia");
                await Expect(janela.Locator("[data-folha-viva] [data-documento=atestado]")).ToBeVisibleAsync();
                await p.EvaluateAsync("() => { window.print = () => { window.__imprimiu = true; }; }"); // o diálogo de impressão não abre no robô

                s.Passo("Emitir e imprimir");
                await proximo.ClickAsync();
                await p.WaitForURLAsync("**/consultorio/imprimir/documento/**");
                // Logo depois da troca de endereço a página velha ainda está montada, e a folha viva do pop-out também é
                // [data-documento=atestado]: primeiro a página nova (o "Emitir outro" só existe nela), depois o pop-out e a cópia de
                // saída fora (some em até 160 ms; D063), e só então a folha (licoes-do-ci, 103).
                await Expect(p.Locator("[data-acao=emitir-outro]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-fantasma]")).ToHaveCountAsync(0);
                await Expect(p.Locator("[data-fluxo=novo-documento]")).ToHaveCountAsync(0);
                await Expect(p.Locator("[data-documento=atestado]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-documento=atestado] [data-paciente]")).ToHaveTextAsync(nome);
                await CapturarAsync(p, $"folha-sem-atendimento-{largura}");
            }, largura, altura, toque: largura < 1024);
        }
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome + ".png"), FullPage = false });
    }
}
