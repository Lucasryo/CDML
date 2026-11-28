using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Teste de uso 24/11 (buraco de cobertura): a recepção anexa um arquivo (exame, laudo, foto) na ficha do paciente, pelo
/// caminho real: menu Recepção › Pacientes, a linha do paciente, "Abrir a ficha" no pop-out, a aba "Arquivos" da ficha
/// (/pacientes/{id}) e o campo de anexo (#fa-arquivo). Envia um PDF fictício e confere que ele entra na lista de arquivos.
/// Correção da v66: o campo não fica no pop-out da lista (.sobreposto), e o tipo (#fa-tipo) é um select nativo.
/// Correção da v68: o perfil da prévia é escolhido pelo robô (Master), não herdado do robô anterior.
/// Correção da v88: envia só depois de o campo estar ligado (data-pronto); antes, o arquivo se perdia em silêncio no CI lento.
/// </summary>
public sealed class AnexoNaFichaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Recepcao_anexa_um_arquivo_na_ficha_do_paciente() => RodarAsync("Roteiro · anexo na ficha", async s =>
    {
        var p = s.Pagina;

        // O "ver como" da prévia fica guardado NO SERVIDOR, por usuário (VerComoNaPrevia._escolhas), e todos os robôs entram
        // com a mesma gestora fictícia: o robô anterior do job pode deixar "Recepção" escolhida (CI v68: a captura mostra
        // "Prévia · ver como: Recepção"). A Recepção não nasce com Consultorio.Anexar (só o Profissional; o Master tem todas),
        // e a FichaCompleta só desenha o #fa-arquivo com Usuario.Pode(Anexar). Por isso o robô escolhe o Master antes de tudo.
        // O endereço redireciona para o Início, com o menu (a página do robô nasce em branco).
        s.Passo("prévia: ver como Master (tem a permissão Anexar)");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Recepção", "Pacientes");
        s.Passo("abrir o pop-out do primeiro paciente da lista");
        await p.Locator("main tbody tr[data-linha]").First.ClickAsync();
        var popout = p.Locator(".sobreposto").First;
        await Expect(popout).ToBeVisibleAsync(new() { Timeout = 10_000 });

        s.Passo("Abrir a ficha");
        await popout.Locator("[data-acao=abrir-ficha]").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/pacientes/[0-9a-f-]{36}"), new() { Timeout = 10_000 });
        await s.EsperarAsync();

        s.Passo("aba Arquivos");
        await Ajuda.AbaAsync(p.GetByRole(AriaRole.Tab, new() { NameRegex = new Regex("^Arquivos") }).First);

        // A área de anexo só existe com a permissão Anexar (a gestora fictícia, Master, tem). O input fica escondido (so-leitor).
        // v88 (CI: o PDF não apareceu e nada avisou): o InputFile do Blazor só ouve a escolha depois de ligado no navegador; o
        // arquivo posto antes disso se perdia. O campo (CampoDeArquivo) nasce desligado e marca data-pronto quando ouve: espera ele.
        var campo = p.Locator("#fa-arquivo[data-pronto]");
        await Expect(campo).ToBeAttachedAsync(new() { Timeout = 15_000 });

        s.Passo("tipo: resultado de exame (select nativo)");
        await p.Locator("#fa-tipo").SelectOptionAsync("ResultadoDeExame");

        s.Passo("enviar um PDF fictício");
        var antes = await p.Locator(".ficha-arquivos li").CountAsync();
        await campo.SetInputFilesAsync(new FilePayload
        {
            Name = $"exame-ficticio-{Ajuda.Sufixo()}.pdf",
            MimeType = "application/pdf",
            Buffer = Encoding.ASCII.GetBytes("%PDF-1.4\n% exame ficticio do teste de uso 24/11\n"),
        });

        s.Passo("o arquivo aparece na lista da ficha");
        await Expect(p.Locator(".ficha-arquivos li")).ToHaveCountAsync(antes + 1, new() { Timeout = 15_000 });
        await s.ConferirAsync("depois de anexar");
    });
}
