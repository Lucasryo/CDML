using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A ficha cadastral impressa (dono, 17/12/2026, issue #10): a Recepção abre o paciente pelo menu, clica "Imprimir ficha" e a
/// folha sai em A4, numa página só, com os dados de cadastro e sem nada clínico, sem a moldura do app e sem "Impresso por". A prova
/// é o page.pdf (com CDML_CAPTURAS, guardado). O Profissional, sem a permissão, não vê o botão.
/// </summary>
public sealed partial class FichaImpressaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] Rotulos = ["Nome completo", "CPF", "Nascimento", "Sexo", "RG", "Nome da mãe", "Endereço", "Telefones", "E-mail", "Convênio", "Carteirinha"];
    private static readonly string[] Proibidos = ["Impresso por", "Alergia", "Evolução", "Diagnóstico", "Início", "Menu", "Prévia · ver como"];

    [FatoDoRoteiro]
    public Task Recepcao_imprime_a_ficha_do_paciente_em_uma_pagina_A4() => RodarAsync("Roteiro · ficha impressa", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await Menu.ClicarAsync(p, "Recepção > Pacientes");
            await s.EsperarAsync();
            s.Passo("abrir um paciente com convênio (a ficha mais cheia da lista)");
            var linhas = p.Locator("main tbody tr[data-linha]");
            await Expect(linhas.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var comConvenio = linhas.Filter(new() { HasText = "Convênio" });
            await (await comConvenio.CountAsync() > 0 ? comConvenio.First : linhas.First).ClickAsync();
            var popout = p.Locator(".sobreposto").First;
            await Expect(popout).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await popout.Locator("[data-acao=abrir-ficha]").First.ClickAsync();
            await Expect(p).ToHaveURLAsync(new Regex("/pacientes/[0-9a-f-]{36}$"), new() { Timeout = 10_000 });
            await s.EsperarAsync();

            s.Passo("Imprimir ficha");
            await p.Locator("[data-acao=imprimir-ficha]").First.ClickAsync();
            await Expect(p.Locator("article[data-ficha-impressa] [data-timbre]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.EsperarAsync();

            var falhas = new List<string>();
            await p.EmulateMediaAsync(new() { Media = Media.Print });
            try
            {
                var texto = await p.EvaluateAsync<string>("() => document.body.innerText");
                foreach (var r in Rotulos.Where(r => !texto.Contains(r, StringComparison.Ordinal))) falhas.Add($"o papel não traz \"{r}\"");
                foreach (var r in Proibidos.Where(r => texto.Contains(r, StringComparison.Ordinal))) falhas.Add($"o papel traz \"{r}\"");
                var vazios = await p.Locator("article[data-ficha-impressa] dd").EvaluateAllAsync<int>("ds => ds.filter(d => !d.innerText.trim()).length");
                if (vazios > 0) falhas.Add($"{vazios} campo(s) em branco em vez de \"—\"");

                var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
                var bruto = Encoding.Latin1.GetString(pdf);
                if (!MediaBoxA4().IsMatch(bruto)) falhas.Add("o PDF não sai em A4");
                var paginas = Pagina().Matches(bruto).Count;
                if (paginas != 1) falhas.Add($"o PDF tem {paginas} páginas (deve caber em 1)");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await File.WriteAllBytesAsync(Path.Combine(pasta, "ficha-impressa.pdf"), pdf);
                }
            }
            finally
            {
                await p.EmulateMediaAsync(new() { Media = Media.Screen });
            }
            Assert.True(falhas.Count == 0, "Ficha impressa: " + string.Join(" · ", falhas));

            s.Passo("prévia: ver como Profissional (sem a permissão)");
            var ficha = new Uri(p.Url).AbsolutePath.Replace("/recepcao/pacientes/", "/pacientes/", StringComparison.Ordinal).Replace("/ficha-impressa", string.Empty, StringComparison.Ordinal);
            await s.IrParaAsync("/previa/ver-como?perfil=profissional");
            await s.IrParaAsync(ficha);
            await Expect(p.Locator(".ficha-cab").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-acao=imprimir-ficha]")).ToHaveCountAsync(0);
        }
        finally
        {
            // Volta ao Master mesmo se cair no meio: a prévia presa em Recepção ou Profissional derruba o robô seguinte.
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    });

    [GeneratedRegex(@"/MediaBox \[0 0 59[45]\.\d+ 84[12]\.\d+\]")]
    private static partial Regex MediaBoxA4();

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex Pagina();
}
