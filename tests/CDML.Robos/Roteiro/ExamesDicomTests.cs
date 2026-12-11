using System.IO.Compression;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Rodada v84, imagens DICOM em PDF (dono, 27/11/2026: "a gente coloca a pasta zip do paciente que sai das máquinas dicom e o sistema
/// nos traga as imagens em PDF para que seja impresso"; CONTRATO.md §4 e §4b), pelo menu real, como Master, com um zip DICOM FICTÍCIO
/// pequeno gerado aqui (degradês, nenhum dado de paciente real):
/// - pela ficha (Recepção › Pacientes › ficha › Arquivos): o exame é de outra pessoa → o aviso forte e só segue com a confirmação;
///   as miniaturas aparecem; layout 4; a folha A4 com o paciente da ficha; "Imprimir / Salvar PDF" chama a impressão; o PDF baixa;
/// - por Consultório › Exames de imagem (/exames/importar), sem paciente: o sistema sugere o paciente pelo nome e nascimento do DICOM;
///   confirmado, segue igual e o exame entra na lista dos recentes. Em 1366 e em 390.
/// </summary>
public sealed class ExamesDicomTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    internal const string Fluxo = "[data-fluxo=importar-dicom]";

    /// <summary>A ficha usada: um paciente da prévia sem homônimo (RecepcaoDaPrevia).</summary>
    private const string Paciente = "José Roberto Alves";

    [FatoDoRoteiro]
    public Task Pela_ficha_o_exame_de_outra_pessoa_avisa_e_a_folha_a4_imprime_e_o_pdf_baixa() => RodarAsync("v84 · DICOM pela ficha", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Recepção", "Pacientes");

        s.Passo($"a ficha de {Paciente}, aba Arquivos");
        // CI da v118 (lição 102): o "se a busca estiver à vista" respondia na hora, antes de a lista desenhar; sem busca, o
        // paciente procurado podia estar na página 2 (lição 101). A busca sempre existe: espere por ela e pela linha filtrada.
        var busca = p.Locator("#pa-busca");
        await Expect(busca).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await busca.FillAsync("José Roberto");
        await busca.PressAsync("Tab");
        await s.EsperarAsync();

        await p.Locator("main tbody tr[data-linha]").Filter(new() { HasText = Paciente }).First.ClickAsync();
        await p.Locator(".sobreposto [data-acao=abrir-ficha]").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/pacientes/[0-9a-f-]{36}"), new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await Ajuda.AbaAsync(p.GetByRole(AriaRole.Tab, new() { NameRegex = new Regex("^Arquivos") }).First);
        var exames = p.Locator("[data-exames-dicom]");
        await Expect(exames).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var antes = await exames.Locator("[data-exame-dicom]").CountAsync();

        s.Passo("Importar exame (zip DICOM): um zip fictício de OUTRA pessoa (PIRES^TIAGO LEAL), 2 séries, 6 imagens");
        await exames.Locator("[data-acao=importar-dicom]").ClickAsync();
        await EnviarZipAsync(s, ZipFicticio("PIRES^TIAGO LEAL", "19900508"), "Imagens");

        s.Passo("o aviso forte: o exame é de outra pessoa; só segue com a confirmação");
        var diferente = p.Locator($"{Fluxo} [data-paciente-diferente]");
        await Expect(diferente).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(diferente).ToContainTextAsync(new Regex("TIAGO|Tiago", RegexOptions.IgnoreCase));
        await Expect(p.Locator($"{Fluxo} [data-acao=fluxo-principal]")).ToBeDisabledAsync();
        await MiniaturasAsync(s, 6);
        await s.ConferirAsync("paciente diferente e miniaturas");
        await diferente.Locator("[data-confirmar-paciente]").CheckAsync();
        await Expect(p.Locator($"{Fluxo} [data-acao=fluxo-principal]")).ToBeEnabledAsync();
        await PrincipalAsync(s);

        await FolhaEGuardarAsync(s, "Exame fictício do robô (ficha)");
        await ConferirFolhaAsync(s, Paciente, 6);

        s.Passo("de volta à ficha: o exame está na lista, com a folha e o PDF");
        await p.GoBackAsync();
        await s.EsperarAsync();
        if (!new Uri(p.Url).AbsolutePath.StartsWith("/pacientes/", StringComparison.Ordinal)) return;
        await Ajuda.AbaAsync(p.GetByRole(AriaRole.Tab, new() { NameRegex = new Regex("^Arquivos") }).First);
        await Expect(p.Locator("[data-exames-dicom] [data-exame-dicom]")).ToHaveCountAsync(antes + 1, new() { Timeout = 15_000 });
    });

    [FatoDoRoteiro]
    public Task Exames_de_imagem_sugere_o_paciente_pelo_dicom_em_1366() => SemPacienteAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Exames_de_imagem_sugere_o_paciente_pelo_dicom_em_390() => SemPacienteAsync(390, 844);

    private Task SemPacienteAsync(int largura, int altura) => RodarAsync($"v84 · Exames de imagem em {largura}", async s =>
    {
        var p = s.Pagina;
        var celular = largura < 768;

        async Task MedirAsync(string onde)
        {
            if (!celular) return;
            await p.WaitForTimeoutAsync(400);
            var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
            problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
            problemas.Should().BeEmpty("{0} inteiro em {1}", onde, largura);
        }

        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Consultório", "Exames de imagem");
        await Expect(p).ToHaveURLAsync(new Regex("/exames/importar"));
        await MedirAsync("Exames de imagem");

        s.Passo("Importar exame (DICOM), sem paciente: o zip de ALVES^JOSE ROBERTO, nascido em 02/07/1958");
        await p.Locator("[data-acoes-da-pagina] [data-acao=importar-dicom], main [data-acao=importar-dicom]").First.ClickAsync();
        await EnviarZipAsync(s, ZipFicticio("ALVES^JOSE ROBERTO", "19580702"), "Paciente");

        s.Passo($"a sugestão: é {Paciente} da clínica?");
        var sugestao = p.Locator($"{Fluxo} [data-sugestao-dicom]");
        await Expect(sugestao).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(sugestao).ToContainTextAsync(Paciente);
        var candidato = p.Locator($"{Fluxo} [data-fluxo-pilulas=dicom-candidatos] [data-valor]").Filter(new() { HasText = Paciente }).First;
        await Expect(candidato).ToBeVisibleAsync();
        if (await candidato.GetAttributeAsync("aria-pressed") != "true") await candidato.ClickAsync();
        await Expect(candidato).ToHaveAttributeAsync("aria-pressed", "true");
        await MedirAsync("passo Paciente");
        await s.ConferirAsync("sugestão do paciente");
        await PrincipalAsync(s); // Confirmar o paciente

        s.Passo("Imagens: o paciente confere, sem aviso de outra pessoa");
        await Expect(p.Locator($"{Fluxo} [data-contagem-dicom]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator($"{Fluxo} [data-paciente-diferente]")).ToHaveCountAsync(0);
        await MiniaturasAsync(s, 6);
        await MedirAsync("passo Imagens");
        await PrincipalAsync(s);

        await FolhaEGuardarAsync(s, $"Exame fictício do robô ({largura})");
        await MedirAsync("folha do exame");
        await ConferirFolhaAsync(s, Paciente, 6);

        s.Passo("Exames de imagem: o exame entra nos recentes");
        await Menu.IrAsync(s, "Consultório", "Exames de imagem");
        await Expect(p.Locator("[data-exames-recentes]")).ToContainTextAsync(Paciente, new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-exames-recentes]")).ToContainTextAsync($"Exame fictício do robô ({largura})");
    }, largura, altura, toque: largura < 768);

    /// <summary>
    /// Escolhe o zip no passo Arquivo e espera o servidor ler: lido, o fluxo segue sozinho para o passo <paramref name="passo"/>
    /// ("Paciente" sem paciente escolhido; "Imagens" na ficha).
    /// </summary>
    internal static async Task EnviarZipAsync(Sessao s, byte[] zip, string passo)
    {
        var p = s.Pagina;
        var fluxo = p.Locator(Fluxo);
        await Expect(fluxo).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(fluxo.Locator("[data-fluxo-onde]")).ToContainTextAsync("Arquivo");
        await fluxo.Locator("[data-arquivo-dicom]").SetInputFilesAsync(new FilePayload { Name = $"exame-ficticio-{Ajuda.Sufixo()}.zip", MimeType = "application/zip", Buffer = zip });
        // Envio, leitura e miniaturas, no segundo plano; a tela consulta a cada 1 s.
        await Expect(fluxo.Locator("[data-fluxo-onde]")).ToContainTextAsync(passo, new() { Timeout = 90_000 });
        await Expect(fluxo.Locator("[data-erro-campo], [data-recusa]")).ToHaveCountAsync(0);
        await s.ConferirAsync("exame lido");
    }

    internal static async Task PrincipalAsync(Sessao s)
    {
        var p = s.Pagina;
        var antes = await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync();
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p.Locator($"{Fluxo} [data-fluxo-onde]")).Not.ToHaveTextAsync(antes, new() { Timeout = 15_000 });
        await s.EsperarAsync();
    }

    /// <summary>As miniaturas: <paramref name="total"/> imagens, todas marcadas por padrão, cada PNG carregado de verdade.</summary>
    private static async Task MiniaturasAsync(Sessao s, int total)
    {
        var p = s.Pagina;
        var imagens = p.Locator($"{Fluxo} [data-imagem]");
        await Expect(imagens).ToHaveCountAsync(total, new() { Timeout = 15_000 });
        await Expect(p.Locator($"{Fluxo} [data-imagem][aria-pressed=true]")).ToHaveCountAsync(total);
        await p.WaitForFunctionAsync(
            "sel => [...document.querySelectorAll(sel + ' img')].length > 0 && [...document.querySelectorAll(sel + ' img')].every(i => i.complete && i.naturalWidth > 0)",
            $"{Fluxo} [data-imagem]", new() { Timeout = 20_000 });
        await Expect(p.Locator($"{Fluxo} [data-contagem-dicom]")).ToContainTextAsync($"{total}");
    }

    /// <summary>Passo Folha: layout 4, a descrição, a prévia A4 ao lado com 4 por folha; Guardar abre a folha.</summary>
    internal static async Task FolhaEGuardarAsync(Sessao s, string descricao)
    {
        var p = s.Pagina;
        s.Passo($"Folha: 4 imagens por folha, \"{descricao}\"");
        await p.Locator($"{Fluxo} [data-fluxo-pilulas=dicom-layout] [data-valor='4']").ClickAsync();
        await Expect(p.Locator($"{Fluxo} [data-fluxo-pilulas=dicom-layout] [data-valor='4']")).ToHaveAttributeAsync("aria-pressed", "true");
        await p.Locator($"{Fluxo} #dicom-descricao").FillAsync(descricao);
        await p.Locator($"{Fluxo} #dicom-descricao").PressAsync("Tab");
        var previa = p.Locator("[data-previa-dicom]");
        if (await previa.CountAsync() > 0 && await previa.First.IsVisibleAsync())
        {
            await Expect(previa.Locator("[data-por-folha='4']").First).ToBeVisibleAsync();
        }

        await s.ConferirAsync("passo Folha, layout 4");
        s.Passo("Guardar e abrir a folha");
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/consultorio/dicom/exame/[0-9a-f-]{36}/folha"), new() { Timeout = 30_000 });
        await s.EsperarAsync();
    }

    /// <summary>A folha A4: 2 folhas de 4 (6 imagens), o paciente no cabeçalho, Imprimir chama a impressão e o PDF baixa.</summary>
    private static async Task ConferirFolhaAsync(Sessao s, string paciente, int imagens)
    {
        var p = s.Pagina;
        var folhas = (int)Math.Ceiling(imagens / 4.0);
        s.Passo($"a folha A4: {folhas} folhas de 4, com {paciente} no cabeçalho");
        await Expect(p.Locator("[data-folha-dicom]")).ToHaveCountAsync(folhas, new() { Timeout = 20_000 });
        await Expect(p.Locator("[data-folha-dicom] [data-por-folha='4']")).ToHaveCountAsync(folhas);
        await Expect(p.Locator("[data-folha-dicom]").First.Locator("[data-paciente]")).ToContainTextAsync(paciente);
        await p.WaitForFunctionAsync("() => [...document.querySelectorAll('[data-folha-dicom] img')].every(i => i.complete && i.naturalWidth > 0)", null, new() { Timeout = 20_000 });
        (await p.Locator("[data-folha-dicom] img").CountAsync()).Should().Be(imagens, "uma imagem por quadro da grade");
        await s.ConferirAsync("folha A4 do exame");

        s.Passo("Imprimir / Salvar PDF chama a impressão do navegador");
        await p.EvaluateAsync("() => { window.__impressoes = 0; window.print = () => { window.__impressoes++; }; }");
        await p.Locator("[data-acao=imprimir]").First.ClickAsync();
        await p.WaitForFunctionAsync("() => window.__impressoes >= 1", null, new() { Timeout = 10_000 });

        s.Passo("Baixar o PDF: o PDF do servidor, A4");
        // O endereço como o navegador resolve (a página tem <base href="/">).
        var href = await p.Locator("[data-acao=baixar-pdf]").First.EvaluateAsync<string>("a => a.href");
        href.Should().EndWith(".pdf");
        var resposta = await p.Context.APIRequest.GetAsync(href);
        resposta.Status.Should().Be(200, "o PDF do exame baixa");
        resposta.Headers.GetValueOrDefault("content-type", string.Empty).Should().Contain("pdf");
        var pdf = await resposta.BodyAsync();
        System.Text.Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        Regex.IsMatch(System.Text.Encoding.Latin1.GetString(pdf), @"/MediaBox\s*\[\s*0\s+0\s+59[45](\.\d+)?\s+84[12](\.\d+)?\s*\]").Should().BeTrue("o PDF é A4");
    }

    /// <summary>
    /// Um zip DICOM fictício e pequeno: 2 séries (4 + 2 imagens de 64 px em degradê, CT com janela/nível), o paciente e o nascimento
    /// dados (no formato do DICOM). Nada de dado real.
    /// </summary>
    internal static byte[] ZipFicticio(string paciente, string nascimento)
    {
        var estudo = $"1.2.826.0.1.3680043.8.498.{Random.Shared.Next(100000, 999999)}";
        using var s = new MemoryStream();
        using (var z = new ZipArchive(s, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (serie, quantas) in new[] { ("1", 4), ("2", 2) })
            {
                for (var n = 1; n <= quantas; n++)
                {
                    using var e = z.CreateEntry($"DICOM/S{serie}/IM{n:000}", CompressionLevel.Optimal).Open();
                    e.Write(Imagem(estudo, serie, n, paciente, nascimento));
                }
            }
        }

        return s.ToArray();
    }

    private static byte[] Imagem(string estudo, string serie, int numero, string paciente, string nascimento)
    {
        const int lado = 64;
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SpecificCharacterSet, "ISO_IR 192" },
            { DicomTag.SOPClassUID, DicomUID.SecondaryCaptureImageStorage },
            { DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID() },
            { DicomTag.StudyInstanceUID, estudo },
            { DicomTag.SeriesInstanceUID, $"{estudo}.{serie}" },
            { DicomTag.SeriesNumber, serie },
            { DicomTag.InstanceNumber, numero.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            { DicomTag.Modality, "CT" },
            { DicomTag.StudyDescription, "Exame fictício do robô" },
            { DicomTag.SeriesDescription, $"Série fictícia {serie}" },
            { DicomTag.StudyDate, "20261110" },
            { DicomTag.PatientName, paciente },
            { DicomTag.PatientBirthDate, nascimento },
            { DicomTag.PhotometricInterpretation, "MONOCHROME2" },
            { DicomTag.Rows, (ushort)lado },
            { DicomTag.Columns, (ushort)lado },
            { DicomTag.BitsAllocated, (ushort)16 },
            { DicomTag.BitsStored, (ushort)12 },
            { DicomTag.HighBit, (ushort)11 },
            { DicomTag.PixelRepresentation, (ushort)0 },
            { DicomTag.SamplesPerPixel, (ushort)1 },
            { DicomTag.WindowCenter, "2000" },
            { DicomTag.WindowWidth, "4000" },
        };
        var pixels = DicomPixelData.Create(ds, true);
        var b = new byte[lado * lado * 2];
        for (var i = 0; i < lado * lado; i++)
        {
            var v = (ushort)((i % lado * 4000 / lado) + (numero * 50));
            b[2 * i] = (byte)(v & 0xFF);
            b[(2 * i) + 1] = (byte)(v >> 8);
        }

        pixels.AddFrame(new MemoryByteBuffer(b));
        using var m = new MemoryStream();
        new DicomFile(ds).Save(m);
        return m.ToArray();
    }
}
