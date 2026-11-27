using System.Text;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Gestão › Auditoria (dono, 25/11/2026), pelo caminho real: o Master abre pelo menu, vê a linha do tempo (a prévia tem as ações
/// do motor: pacotes, balcão, caixa), abre o detalhe de uma linha, filtra pela área, exporta o CSV e abre a folha A4 (PDF pela
/// impressão). A Recepção não vê o item no menu. Com CDML_DOCUMENTOS_A4, guarda o PDF (auditoria.pdf).
/// </summary>
public sealed class AuditoriaDaGestaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Master_consulta_filtra_e_exporta_a_auditoria_pelo_menu() => RodarAsync("Roteiro · auditoria da gestão", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Gestão", "Auditoria");
        await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/gestao/auditoria$"), new() { Timeout = 10_000 });

        s.Passo("a lista: mais nova primeiro, com área e texto");
        var linhas = p.Locator("[data-auditoria] tbody tr[data-linha]");
        await Expect(linhas.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var total = int.Parse(await p.Locator("[data-total-auditoria]").GetAttributeAsync("data-total-auditoria") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(total > 0, "a prévia tem ações do motor na trilha");

        s.Passo("o detalhe da linha, num pop-out grande");
        await linhas.First.ClickAsync();
        var detalhe = p.Locator("[data-flutuante=detalhe-auditoria]");
        await Expect(detalhe.Locator("[data-detalhe-auditoria]")).ToBeVisibleAsync();
        await s.ConferirAsync("detalhe da auditoria");
        // Fecha como uma pessoa: Esc; se o foco ainda não chegou à janela (CI lento, v83), o "×" do pop-out.
        await p.Keyboard.PressAsync("Escape");
        try { await Expect(detalhe).ToHaveCountAsync(0, new() { Timeout = 3_000 }); }
        catch (PlaywrightException)
        {
            await detalhe.Locator(".flutua__fechar button").First.ClickAsync();
            await Expect(detalhe).ToHaveCountAsync(0);
        }

        s.Passo("exportar o CSV");
        var baixado = await p.RunAndWaitForDownloadAsync(() => p.Locator("[data-acao=exportar-csv]").ClickAsync());
        var caminho = await baixado.PathAsync();
        var csv = await File.ReadAllTextAsync(caminho, Encoding.UTF8);
        Assert.StartsWith("Data;Hora;Quem;Área", csv.TrimStart('﻿'), StringComparison.Ordinal);
        Assert.True(csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length >= 2, "o CSV traz as linhas");

        s.Passo("filtrar pela área Financeiro");
        await p.Locator("#au-area").ClickAsync();
        await p.Locator("[role=option]", new() { HasText = "Financeiro" }).First.ClickAsync();
        await s.EsperarAsync();
        await Expect(p.Locator("[data-auditoria] tbody tr[data-linha] .selo").First).ToHaveTextAsync("Financeiro");

        s.Passo("a folha A4 (Imprimir ou PDF)");
        await p.Locator("[data-acao=exportar-pdf]").ClickAsync();
        await Expect(p.Locator("article[data-auditoria-folha] [data-timbre]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await p.EmulateMediaAsync(new() { Media = Media.Print });
        var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
        await p.EmulateMediaAsync(new() { Media = Media.Screen });
        Assert.True(pdf.Length > 1000, "o PDF saiu");
        if (Environment.GetEnvironmentVariable("CDML_DOCUMENTOS_A4") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await File.WriteAllBytesAsync(Path.Combine(pasta, "auditoria.pdf"), pdf);
        }

        s.Passo("a Recepção não vê a Auditoria no menu");
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        await s.EsperarAsync();
        await Expect(p.Locator(".nav a[href='gestao/auditoria']")).ToHaveCountAsync(0);
        await s.IrParaAsync("/previa/ver-como?perfil=master");
    });
}
