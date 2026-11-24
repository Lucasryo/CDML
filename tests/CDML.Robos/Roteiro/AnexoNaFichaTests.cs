using System.Text;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Teste de uso 24/11 (buraco de cobertura): a recepção anexa um arquivo (exame, laudo, foto) na ficha do paciente. Abre a
/// ficha pela lista de Pacientes, envia um PDF fictício pelo campo de anexo (#fa-arquivo) e confere que ele aparece na lista
/// de arquivos, com aviso de sucesso e sem erro de tela.
/// </summary>
public sealed class AnexoNaFichaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Recepcao_anexa_um_arquivo_na_ficha_do_paciente() => RodarAsync("Roteiro · anexo na ficha", async s =>
    {
        var p = s.Pagina;

        await s.IrParaAsync("/recepcao/pacientes");
        s.Passo("abrir a ficha do primeiro paciente da lista");
        await p.Locator("main tbody tr[data-linha]").First.ClickAsync();
        var ficha = p.Locator(".sobreposto").First;
        await Expect(ficha).ToBeVisibleAsync(new() { Timeout = 10_000 });

        // A área de anexo só existe com a permissão Anexar (a gestora fictícia, Master, tem).
        var campo = ficha.Locator("#fa-arquivo");
        await Expect(campo).ToBeAttachedAsync(new() { Timeout = 10_000 });

        s.Passo("escolher o tipo do anexo");
        await Ajuda.EscolherAsync(ficha, "fa-tipo");

        s.Passo("enviar um PDF fictício");
        var antes = await ficha.Locator(".ficha-arquivos li").CountAsync();
        await campo.SetInputFilesAsync(new FilePayload
        {
            Name = $"exame-ficticio-{Ajuda.Sufixo()}.pdf",
            MimeType = "application/pdf",
            Buffer = Encoding.ASCII.GetBytes("%PDF-1.4\n% exame fictício do teste de uso 24/11\n"),
        });

        s.Passo("o arquivo aparece na lista da ficha");
        await Expect(ficha.Locator(".ficha-arquivos li")).ToHaveCountAsync(antes + 1, new() { Timeout = 15_000 });
        await s.ConferirAsync("depois de anexar");
    });
}
