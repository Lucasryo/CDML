using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (A8, "errei e agora"): o exame de imagem guardado no paciente errado, pelo menu real, como Master, com um zip DICOM fictício.
/// Na ficha de Ícaro (Recepção › Pacientes › ficha › Arquivos) o exame entra com o aviso de outra pessoa confirmado (o erro do dia);
/// o "…" do exame › "Mover para outro paciente": sem paciente a frase fica junto do campo; escolhido Wagner, com o motivo, o exame
/// sai da ficha de Ícaro e entra na de Wagner. Lá, "…" › "Remover…" com o motivo: o exame sai da ficha. Os dois pacientes não são
/// usados por nenhum outro robô (RecepcaoDaPrevia.Pendencias e .Retencao). Em 1366, 1024, 768 e 390, com a tela inteira no celular.
/// </summary>
public sealed class CorrigirExameDicomTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Errado = "Ícaro Mendes Prado";
    private const string Certo = "Wagner Pires Monteiro";

    [FatoDoRoteiro]
    public Task Mover_e_remover_o_exame_de_imagem_em_1366() => CorrigirAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Mover_e_remover_o_exame_de_imagem_em_1024() => CorrigirAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Mover_e_remover_o_exame_de_imagem_em_768() => CorrigirAsync(768, 1024);

    [FatoDoRoteiro]
    public Task Mover_e_remover_o_exame_de_imagem_em_390() => CorrigirAsync(390, 844);

    private Task CorrigirAsync(int largura, int altura) => RodarAsync($"v118 · Corrigir exame de imagem em {largura}", async s =>
    {
        var p = s.Pagina;
        var celular = largura < 768;
        var descricao = $"Exame no paciente errado ({largura}) {Ajuda.Sufixo()}";

        async Task MedirAsync(string onde)
        {
            // Mede e fotografa só com o pop-out assentado (a entrada anima): espera o estado, não o tempo.
            await AssentadoAsync(p);
            if (!celular) return;
            var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
            problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
            problemas.Should().BeEmpty("{0} inteiro em {1}", onde, largura);
        }

        await s.IrParaAsync("/previa/ver-como?perfil=master");
        var exames = await ArquivosDaFichaAsync(s, Errado);

        s.Passo($"o erro do dia: o zip de outra pessoa guardado na ficha de {Errado}");
        await exames.Locator("[data-acao=importar-dicom]").ClickAsync();
        await ExamesDicomTests.EnviarZipAsync(s, ExamesDicomTests.ZipFicticio("PIRES^WAGNER MONTEIRO", "19800101"), "Imagens");
        var diferente = p.Locator($"{ExamesDicomTests.Fluxo} [data-paciente-diferente]");
        await Expect(diferente).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await diferente.Locator("[data-confirmar-paciente]").CheckAsync();
        await ExamesDicomTests.PrincipalAsync(s);
        await ExamesDicomTests.FolhaEGuardarAsync(s, descricao);

        exames = await ArquivosDaFichaAsync(s, Errado);
        var linha = exames.Locator("[data-exame-dicom]").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });

        s.Passo("o \"…\" do exame › Mover para outro paciente");
        await ItemDoMenuAsync(linha, "mover-dicom", celular ? $"menu-aberto-{largura}" : null);
        var mover = p.Locator("[data-dicom-mover]");
        await Expect(mover).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await MedirAsync("pop-out Mover");

        s.Passo("sem paciente: a frase fica junto do campo e nada é gravado");
        await mover.Locator("[data-acao=confirmar-mover-dicom]").ClickAsync();
        await Expect(mover.Locator("[data-erro-campo]").First).ToContainTextAsync("Escolha o paciente certo.", new() { Timeout = 10_000 });
        await Expect(mover).ToBeVisibleAsync();

        s.Passo($"{Certo}, com o motivo");
        await mover.Locator("[data-busca-paciente]").FillAsync("Wagner Pires");
        var achado = mover.Locator("[data-achado]").Filter(new() { HasText = Certo }).First;
        await Expect(achado).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await achado.ClickAsync();
        await Expect(mover.Locator("[data-paciente-escolhido]")).ToContainTextAsync(Certo);
        await mover.Locator("#dm-motivo").FillAsync("Guardado no paciente errado (robô)");
        await mover.Locator("#dm-motivo").PressAsync("Tab");
        await MedirAsync("pop-out Mover preenchido");
        await CapturarAsync(p, $"mover-preenchido-{largura}");
        await s.ConferirAsync("mover o exame, preenchido");
        await mover.Locator("[data-acao=confirmar-mover-dicom]").ClickAsync();
        await Expect(mover).ToHaveCountAsync(0, new() { Timeout = 30_000 });
        await Expect(linha).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await s.ConferirAsync($"o exame saiu da ficha de {Errado}");

        exames = await ArquivosDaFichaAsync(s, Certo);
        linha = exames.Locator("[data-exame-dicom]").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await s.ConferirAsync($"o exame na ficha de {Certo}");

        s.Passo("o \"…\" do exame › Remover…, com o motivo");
        await ItemDoMenuAsync(linha, "remover-dicom");
        var remover = p.Locator("[data-dicom-remover]");
        await Expect(remover).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await remover.Locator("#dr-motivo").FillAsync("Exame duplicado (robô)");
        await remover.Locator("#dr-motivo").PressAsync("Tab");
        await MedirAsync("pop-out Remover");
        await CapturarAsync(p, $"remover-com-motivo-{largura}");
        await s.ConferirAsync("remover o exame, com o motivo");
        await remover.Locator("[data-acao=confirmar-remover-dicom]").ClickAsync();
        await Expect(remover).ToHaveCountAsync(0, new() { Timeout = 30_000 });
        await Expect(linha).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await s.ConferirAsync($"o exame saiu da ficha de {Certo}");
    }, largura, altura, toque: largura < 768);

    /// <summary>Recepção › Pacientes › a linha do paciente › abrir a ficha › aba Arquivos: o bloco dos exames de imagem.</summary>
    private static async Task<ILocator> ArquivosDaFichaAsync(Sessao s, string paciente)
    {
        var p = s.Pagina;
        await Menu.IrAsync(s, "Recepção", "Pacientes");
        s.Passo($"a ficha de {paciente}, aba Arquivos");
        // CI da v118 (lição 102): o "se a busca estiver à vista" respondia na hora, antes de a lista desenhar; sem busca, o
        // paciente procurado podia estar na página 2 (lição 101). A busca sempre existe: espere por ela e pela linha filtrada.
        var busca = p.Locator("#pa-busca");
        await Expect(busca).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await busca.FillAsync(paciente);
        await busca.PressAsync("Tab");
        await s.EsperarAsync();

        await p.Locator("main tbody tr[data-linha]").Filter(new() { HasText = paciente }).First.ClickAsync();
        await p.Locator(".sobreposto [data-acao=abrir-ficha]").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/pacientes/[0-9a-f-]{36}"), new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await Ajuda.AbaAsync(p.GetByRole(AriaRole.Tab, new() { NameRegex = new Regex("^Arquivos") }).First);
        var exames = p.Locator("[data-exames-dicom]");
        await Expect(exames).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(exames.Locator("[data-estado=carregando]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        return exames;
    }

    /// <summary>Abre o "…" da linha, espera o menu e clica o item (o menu só existe depois do clique).</summary>
    private static async Task ItemDoMenuAsync(ILocator linha, string item, string? captura = null)
    {
        await linha.Locator("[data-menu-da-linha]").ClickAsync();
        var escolha = linha.Locator($"[data-item-do-menu={item}]");
        await Expect(escolha).ToBeVisibleAsync(new() { Timeout = 10_000 });
        if (captura is not null)
        {
            await AssentadoAsync(linha.Page);
            await CapturarAsync(linha.Page, captura);
        }

        await escolha.ClickAsync();
    }

    /// <summary>Nenhuma animação correndo (a entrada do pop-out ou do menu terminou).</summary>
    private static Task AssentadoAsync(IPage p) =>
        p.WaitForFunctionAsync("() => document.getAnimations().every(a => a.playState !== 'running')", null, new() { Timeout = 10_000 });

    /// <summary>Fotografa para a revisão do Design (só com CDML_CAPTURAS; no CI não grava nada).</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        // Sem aviso antigo na foto (o "movido" de antes ainda na pilha confundia a revisão).
        await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
        await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome + ".png"), FullPage = false });
    }
}
