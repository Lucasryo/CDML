using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Documentos › Novo documento (dono, 20/11/2026: "o médico prescreve um documento sem entrar em atendimento"), como o médico faz,
/// em cada largura: busca o paciente, escolhe o atestado, emite (três cliques) e cai na folha A4 para imprimir. Com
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

                s.Passo("Novo documento");
                await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
                var janela = Ajuda.Janela(p, "Novo documento");
                await Expect(janela).ToBeVisibleAsync();
                s.Passo($"paciente \"{nome}\" pela busca");
                await janela.Locator("#ep-busca").FillAsync(nome);
                await janela.GetByRole(AriaRole.Option).Filter(new() { HasText = nome }).First.ClickAsync();   // os achados são opções de uma lista (D046)
                s.Passo("Atestado");
                await janela.Locator("[data-tipo-novo=atestado]").ClickAsync();
                await Expect(janela.Locator("#nd-dias")).ToHaveValueAsync("1");
                await s.EsperarAsync();
                await CapturarAsync(p, $"novo-documento-{largura}");

                var cortado = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                cortado.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                Assert.True(cortado.Count == 0, $"Em {largura}, o Novo documento sai espremido ou cortado: {string.Join(" · ", cortado)}");

                s.Passo("Emitir atestado: o terceiro clique, sem pergunta extra");
                await janela.Locator("[data-acao=emitir-novo]").ClickAsync();
                await p.WaitForURLAsync("**/consultorio/imprimir/documento/**");
                await Expect(p.Locator("[data-documento=atestado]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-documento=atestado] [data-paciente]")).ToHaveTextAsync(nome);
                // A cópia de saída do pop-out (camada de movimento) some em até 160 ms; nada do "Novo documento" fica sobre a folha (D063).
                await Expect(p.Locator("[data-fantasma]")).ToHaveCountAsync(0);
                await Expect(p.Locator("[data-novo-documento]")).ToHaveCountAsync(0);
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
