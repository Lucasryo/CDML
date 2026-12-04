using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v100 (dono, 01/12/2026): a recepção anexa os exames que o paciente traz, pelo menu real (Recepção › Recepção do dia, o detalhe
/// do horário), em 1366, 1024, 768 (tablet) e 390 (celular). Dois arquivos de uma vez (PDF e PNG fictícios) entram na lista com
/// "Ver" (a Recepção vê as evoluções por permissão, então vê os exames); no toque, "Fotografar o exame" aparece com 48 px; o bloco
/// não estoura a largura do detalhe. O médico vendo no atendimento fica nos testes de tela e de banco.
/// </summary>
public sealed class ExamesTrazidosTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    private Task Provar(int largura, int altura, bool toque) => RodarAsync($"Roteiro · exames trazidos ({largura})", async s =>
    {
        var p = s.Pagina;
        // A prévia é uma só para todos os robôs: o "ver como" volta ao Master no fim, passe ou falhe (revisão, linha 69).
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            await Expect(p).ToHaveURLAsync(new Regex("/recepcao"), new() { Timeout = 15_000 });
            await p.Locator("[data-fila-lida]").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });

            s.Passo("abrir o detalhe do primeiro horário");
            await p.Locator("main tbody tr[data-linha]").Filter(new() { HasNotText = Reservados.Marca }).First.ClickAsync();
            var bloco = p.Locator("[data-exames-do-agendamento]").First;
            await Expect(bloco).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var antes = int.Parse(await bloco.GetAttributeAsync("data-exames-do-agendamento") ?? "0", System.Globalization.CultureInfo.InvariantCulture);

            s.Passo("anexar dois exames de uma vez (PDF e PNG fictícios)");
            var campo = p.Locator("#rd-exames-arquivos[data-pronto]");
            await Expect(campo).ToBeAttachedAsync(new() { Timeout = 15_000 });
            var sufixo = Ajuda.Sufixo();
            await campo.SetInputFilesAsync(new[]
            {
                new FilePayload { Name = $"hemograma-ficticio-{sufixo}.pdf", MimeType = "application/pdf", Buffer = Encoding.ASCII.GetBytes("%PDF-1.4\n% exame ficticio v100\n") },
                new FilePayload { Name = $"foto-do-exame-{sufixo}.png", MimeType = "image/png", Buffer = Png },
            });
            await Expect(bloco).ToHaveAttributeAsync("data-exames-do-agendamento", (antes + 2).ToString(System.Globalization.CultureInfo.InvariantCulture), new() { Timeout = 20_000 });
            await Expect(bloco.Locator($"[data-exame]:has-text('hemograma-ficticio-{sufixo}')")).ToBeVisibleAsync();
            await Expect(bloco.Locator("a[data-acao=ver-exame]").First).ToHaveAttributeAsync("target", "_blank");

            s.Passo("o bloco cabe no detalhe; no toque, Fotografar com 48 px");
            var estoura = await bloco.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth + 1");
            Assert.False(estoura, $"o bloco dos exames estoura a largura em {largura}");
            var camera = bloco.Locator("[data-exames-camera]");
            if (toque)
            {
                await Expect(camera).ToBeVisibleAsync();
                var alturaDaCamera = await camera.EvaluateAsync<double>("e => e.offsetHeight");
                Assert.True(alturaDaCamera >= 48, $"no toque o Fotografar tem 48 px (tem {alturaDaCamera})");
            }
            else
            {
                await Expect(camera).ToBeHiddenAsync();
            }

            if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            {
                Directory.CreateDirectory(pasta);
                await bloco.ScrollIntoViewIfNeededAsync();
                await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"exames-trazidos-{largura}.png") });
            }

            await s.ConferirAsync($"exames trazidos em {largura}");
        }
        finally
        {
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);

    [FatoDoRoteiro]
    public Task Em_1366() => Provar(1366, 800, false);

    [FatoDoRoteiro]
    public Task Em_1024() => Provar(1024, 768, false);

    [FatoDoRoteiro]
    public Task No_tablet_768() => Provar(768, 1024, true);

    [FatoDoRoteiro]
    public Task No_celular_390() => Provar(390, 844, true);
}
