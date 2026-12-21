using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Rodada v84 (dono, 27/11/2026: "importar e exportar notas fiscais … para ficar salvo" e "melhore e simplifique o contas a pagar/receber";
/// Shared/CDML/rodada-v84/CONTRATO.md §2 e §3), pelo menu real, como Master:
/// - Notas: um XML de NF-e de compra FICTÍCIO (gerado aqui, CNPJ de exemplo de documentação) com o PDF junto → a prévia diz "Nova conta a
///   pagar", "2 parcelas", "com PDF" e "cadastro novo de fornecedor"; importada, a conta nasce em A vencer com as 2 duplicatas e o
///   fornecedor novo, e o detalhe tem o XML e o PDF; a mesma nota de novo (e a NF-e 123 da semente) dá "Já importada" e nada a importar;
///   Exportar notas baixa um .zip com notas.csv e o XML.
/// - Contas simples: as abas A vencer, Vencidas e Pagas com a contagem e a soma; pagar em 1 clique numa vencida e Desfazer (a contagem
///   volta); Nova conta enxuta (quem, valor, vencimento) entra em A vencer. Em 1366 e em 390.
/// </summary>
public sealed class NotasEContasSimplesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>CNPJ de exemplo de documentação (11.222.333/0001-81), com dígitos válidos; não é de fornecedor da clínica.</summary>
    private const string CnpjDoFornecedor = "11222333000181";

    /// <summary>A NF-e 123 que a prévia já tem importada (BalcaoDaPrevia.ChaveDaNotaJaImportada, CnpjDoFornecedorDeExemplo).</summary>
    private const string ChaveDaNotaDaSemente = "35261144555666000181550010000001231000000010";

    private const string CnpjDaNotaDaSemente = "44555666000181";

    /// <summary>O CNPJ fictício da clínica na prévia (RecibosDaPrevia; notas-de-exemplo/LEIA.md): a nota é de compra.</summary>
    private const string CnpjDaClinicaNaPrevia = "00123456000149";

    [FatoDoRoteiro]
    public Task Importar_nota_de_compra_com_previa_reimportar_e_exportar_o_zip() => RodarAsync("v84 · notas: importar, já importada, exportar", async s =>
    {
        var p = s.Pagina;
        var sufixo = Ajuda.Sufixo();
        var numero = "7" + sufixo;
        var fornecedor = $"BF-Fornecedor Fictício {sufixo} Ltda";
        var hoje = DateOnly.FromDateTime(Ajuda.Hoje);
        var (xml, _) = NotaDeCompra(numero, fornecedor, hoje, [(hoje.AddDays(20), 150m), (hoje.AddDays(50), 150m)]);
        var arquivos = new[]
        {
            new FilePayload { Name = $"nfe-{numero}.xml", MimeType = "text/xml", Buffer = xml },
            new FilePayload { Name = $"nfe-{numero}.pdf", MimeType = "application/pdf", Buffer = Encoding.ASCII.GetBytes($"%PDF-1.4\n% DANFE ficticio {numero}\n%%EOF\n") },
        };

        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Financeiro", "Contas a pagar");

        s.Passo($"Importar notas: NF-e {numero} (XML + PDF) de {fornecedor}");
        var janela = await AbrirImportarAsync(p);
        await EscolherArquivosAsync(janela, arquivos);
        var nota = janela.Locator("[data-previa-notas] [data-nota=CriarContaAPagar]");
        await Expect(nota).ToHaveCountAsync(1, new() { Timeout = 20_000 });
        await Expect(nota).ToContainTextAsync(fornecedor);
        await Expect(nota).ToContainTextAsync("2 parcelas");
        await Expect(nota).ToContainTextAsync("com PDF");
        await Expect(nota).ToContainTextAsync("cadastro novo de fornecedor");
        await Expect(nota).ToContainTextAsync("300,00");
        await s.ConferirAsync("prévia da importação");

        s.Passo("Importar 1 nota");
        await janela.Locator("[data-acao=confirmar-importar]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 20_000 });
        await s.EsperarAsync();

        s.Passo("A vencer: as 2 duplicatas do fornecedor novo (1/2 e 2/2, R$ 150,00 cada)");
        await Ajuda.AbaAsync(p.Locator("#aba-AVencer"));
        await BuscarAsync(s, fornecedor);
        var linhas = p.Locator("main tbody tr").Filter(new() { HasText = fornecedor });
        await Expect(linhas).ToHaveCountAsync(2, new() { Timeout = 15_000 });
        await Expect(linhas.Nth(0)).ToContainTextAsync("150,00");
        await Expect(linhas.Nth(1)).ToContainTextAsync("150,00");
        await s.ConferirAsync("conta da nota em A vencer");

        s.Passo("o detalhe da conta guarda a nota: XML e PDF para baixar");
        await linhas.First.ClickAsync();
        await s.EsperarAsync();
        var notas = p.Locator("[data-notas-da-conta]").First;
        await Expect(notas).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(notas).ToContainTextAsync(numero);
        await Expect(notas.Locator("[data-acao=baixar-xml]")).ToHaveCountAsync(1);
        await Expect(notas.Locator("[data-acao=baixar-pdf]")).ToHaveCountAsync(1);
        await s.ConferirAsync("detalhe com a nota anexada");
        await Ajuda.FecharDetalheAsync(p);

        s.Passo("a mesma nota de novo, e a NF-e 123 que a prévia já tem: \"Já importada\", nada a importar");
        janela = await AbrirImportarAsync(p);
        var (xml123, _) = NotaDeCompra("123", "Distribuidora Fictícia de Materiais Ltda", hoje.AddDays(-5), [], ChaveDaNotaDaSemente, CnpjDaNotaDaSemente);
        await EscolherArquivosAsync(janela, [arquivos[0], new FilePayload { Name = "nfe-123.xml", MimeType = "text/xml", Buffer = xml123 }]);
        var jaImportadas = janela.Locator("[data-previa-notas] [data-nota=JaImportada]");
        await Expect(jaImportadas).ToHaveCountAsync(2, new() { Timeout = 20_000 });
        await Expect(jaImportadas.First.Locator("[data-motivo]")).ToContainTextAsync("Já importada");
        await Expect(janela.Locator("[data-previa-notas] [data-nota=CriarContaAPagar]")).ToHaveCountAsync(0);
        await Expect(janela.Locator("[data-acao=confirmar-importar]")).ToBeDisabledAsync();
        await s.ConferirAsync("reimportar: já importada");
        await p.Keyboard.PressAsync("Escape");
        await Expect(janela).ToBeHiddenAsync();

        s.Passo("Exportar notas: período dos últimos 60 dias até hoje, a pagar → um .zip com notas.csv e o XML");
        await p.Locator("[data-acao=exportar-notas]").First.ClickAsync();
        var exportar = p.Locator("[role=dialog]").Filter(new() { Has = p.Locator("[data-acao=confirmar-exportar]") });
        await Expect(exportar).ToBeVisibleAsync();
        await DataAsync(exportar.Locator("#ex-de"), hoje.AddDays(-60));
        await DataAsync(exportar.Locator("#ex-ate"), hoje);
        var download = await p.RunAndWaitForDownloadAsync(() => exportar.Locator("[data-acao=confirmar-exportar]").ClickAsync());
        download.SuggestedFilename.Should().EndWith(".zip");
        var caminho = await download.PathAsync();
        using (var zip = ZipFile.OpenRead(caminho))
        {
            var nomes = zip.Entries.Select(e => e.FullName).ToList();
            s.Passo($"o .zip baixado ({download.SuggestedFilename}): {string.Join(", ", nomes)}");
            nomes.Should().Contain(n => n.EndsWith("notas.csv", StringComparison.OrdinalIgnoreCase), "a planilha para o contador");
            nomes.Should().Contain(n => n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase), "o XML das notas vai no .zip");
            using var csv = new StreamReader(zip.Entries.First(e => e.FullName.EndsWith("notas.csv", StringComparison.OrdinalIgnoreCase)).Open());
            var texto = await csv.ReadToEndAsync();
            texto.Should().Contain(numero).And.Contain(fornecedor, "a linha da nota no CSV");
        }
    });

    [FatoDoRoteiro]
    public Task Contas_simples_abas_pagar_confirmando_desfazer_e_nova_conta_em_1366() => ContasSimplesAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Contas_simples_abas_pagar_confirmando_desfazer_e_nova_conta_em_390() => ContasSimplesAsync(390, 844);

    private Task ContasSimplesAsync(int largura, int altura) => RodarAsync($"v84 · contas simples em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Financeiro", "Contas a pagar");

        s.Passo("as três abas, cada uma com a contagem e a soma");
        foreach (var (id, rotulo) in new[] { ("AVencer", "A vencer"), ("Vencidas", "Vencidas"), ("Pagas", "Pagas") })
        {
            var aba = p.Locator($"#aba-{id}");
            await Expect(aba).ToContainTextAsync(rotulo);
            (await ContagemAsync(aba)).Should().BeGreaterThan(0, "a prévia semeia contas em {0}", rotulo);
            await Expect(aba.Locator("[data-aba-apoio]")).ToContainTextAsync("R$");
            await Ajuda.AbaAsync(aba);
            await s.EsperarAsync();
            await Expect(p.Locator("main tbody tr[data-conta]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.ConferirAsync($"aba {rotulo}");
        }

        s.Passo("Vencidas: pagar na linha, com a forma e a conta sugeridas, confirmando a data");
        var vencidas = p.Locator("#aba-Vencidas");
        await Ajuda.AbaAsync(vencidas);
        await s.EsperarAsync();
        var antes = await ContagemAsync(vencidas);
        var pagasAntes = await ContagemAsync(p.Locator("#aba-Pagas"));
        var linha = p.Locator("main tbody tr[data-conta]").Filter(new() { Has = p.Locator("[data-acao=pagar-na-linha]") }).First;
        var quem = (await linha.GetAttributeAsync("data-conta")) ?? string.Empty;
        await linha.Locator("[data-acao=pagar-na-linha]").ClickAsync();
        await p.Locator("[data-acao=confirmar-pagamento]").ClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-pago-agora]")).ToContainTextAsync(quem);
        await Expect(vencidas).ToContainTextAsync($"Vencidas {antes - 1}", new() { Timeout = 10_000 });
        (await ContagemAsync(p.Locator("#aba-Pagas"))).Should().Be(pagasAntes + 1, "a conta paga vai para Pagas");
        await s.ConferirAsync("pago");

        s.Passo("Desfazer: a conta volta para Vencidas");
        await p.Locator("[data-pago-agora] [data-acao=desfazer-pagamento]").ClickAsync();
        await Expect(vencidas).ToContainTextAsync($"Vencidas {antes}", new() { Timeout = 15_000 });
        (await ContagemAsync(p.Locator("#aba-Pagas"))).Should().Be(pagasAntes, "o pagamento desfeito sai de Pagas");
        await Expect(p.Locator("main tbody tr[data-conta]").Filter(new() { HasText = quem }).First).ToBeVisibleAsync();
        await s.ConferirAsync("desfeito");

        s.Passo("Nova conta enxuta: quem, valor e vencimento; o resto em Mais detalhes");
        var valor = 100m + int.Parse(Ajuda.Sufixo(), CultureInfo.InvariantCulture) / 100m;
        await p.Locator("[data-acoes-da-pagina] [data-acao=lancar], [data-acao=lancar]").First.ClickAsync();
        var nova = p.Locator("[role=dialog]").Filter(new() { Has = p.Locator("[data-acao=confirmar-nova-conta]") });
        await Expect(nova).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(nova.Locator("[data-mais-detalhes]")).ToBeVisibleAsync();
        (await nova.Locator("[data-mais-detalhes]").GetAttributeAsync("open")).Should().BeNull("descrição, documento e competência ficam fechados em Mais detalhes");
        var escolhido = await Ajuda.EscolherAsync(nova, "nc-quem");
        await nova.Locator("#nc-valor").FillAsync(Ajuda.ParaDigitar(valor));
        await nova.Locator("#nc-valor").PressAsync("Tab");
        await DataAsync(nova.Locator("#nc-venc"), DateOnly.FromDateTime(Ajuda.Hoje).AddDays(9));
        s.Passo($"{escolhido}, R$ {Ajuda.ParaDigitar(valor)}, vence em 9 dias: Lançar conta (clique duplo, uma conta só)");
        await nova.Locator("[data-acao=confirmar-nova-conta]").DblClickAsync();
        await Expect(nova).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Ajuda.AbaAsync(p.Locator("#aba-AVencer"));
        await BuscarAsync(s, escolhido);
        await Expect(p.Locator("main tbody tr[data-conta]").Filter(new() { HasText = Ajuda.ParaDigitar(valor) })).ToHaveCountAsync(1, new() { Timeout = 15_000 });

        var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
        if (largura < 768) problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
        problemas.Should().BeEmpty("Contas a pagar inteira em {0}", largura);
        await s.ConferirAsync("nova conta em A vencer");
    }, largura, altura, toque: largura < 768);

    private static async Task<ILocator> AbrirImportarAsync(IPage p)
    {
        await p.Locator("[data-acao=importar-notas]").First.ClickAsync();
        var janela = p.Locator("[role=dialog]").Filter(new() { Has = p.Locator("[data-soltar-notas], [data-previa-notas]") });
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });
        return janela;
    }

    /// <summary>
    /// Escolhe os arquivos e espera a prévia. O campo de arquivo do Blazor (InputFile) só escuta depois de iniciado: logo que a janela
    /// abre, a escolha pode se perder. Como uma pessoa, escolhe de novo (até 3 vezes).
    /// </summary>
    private static async Task EscolherArquivosAsync(ILocator janela, FilePayload[] arquivos)
    {
        for (var vez = 1; ; vez++)
        {
            await janela.Locator("[data-arquivos-notas]").SetInputFilesAsync(arquivos);
            try
            {
                await Expect(janela.Locator("[data-previa-notas], [data-recusa]").First).ToBeVisibleAsync(new() { Timeout = 5_000 });
                return;
            }
            catch (PlaywrightException) when (vez < 3)
            {
            }
        }
    }

    private static async Task BuscarAsync(Sessao s, string texto)
    {
        var busca = s.Pagina.Locator("#cs-busca");
        if (!await busca.IsVisibleAsync())
        {
            // No celular a busca mora atrás do botão de filtros.
            var chave = s.Pagina.Locator("label[for=cs-filtros-celular], [data-acao=filtros-celular]").First;
            if (await chave.CountAsync() > 0) await chave.ClickAsync();
        }

        await busca.FillAsync(texto);
        await busca.PressAsync("Tab");
        await s.EsperarAsync();
    }

    private static async Task DataAsync(ILocator campo, DateOnly data)
    {
        await campo.FillAsync(data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        await campo.PressAsync("Tab");
    }

    /// <summary>A contagem da aba ("Vencidas 6 R$ 1.234,56" → 6): o número antes do R$ da soma.</summary>
    private static async Task<int> ContagemAsync(ILocator aba)
    {
        var texto = await aba.Locator("span.num.suave").First.InnerTextAsync();
        return int.Parse(Regex.Match(texto, @"\d+").Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Uma NF-e modelo 55 de COMPRA, fictícia: emitente <paramref name="nome"/> (CNPJ de exemplo), destinatária a clínica da prévia,
    /// as duplicatas dadas. Devolve o XML e a chave de 44 dígitos.
    /// </summary>
    private static (byte[] Xml, string Chave) NotaDeCompra(string numero, string nome, DateOnly emissao, (DateOnly Venc, decimal Valor)[] duplicatas,
        string? chave = null, string cnpj = CnpjDoFornecedor)
    {
        var inv = CultureInfo.InvariantCulture;
        chave ??= $"35{emissao:yyMM}{cnpj}55001{numero.PadLeft(9, '0')}1{numero.PadLeft(8, '0')}0";
        var total = duplicatas.Length == 0 ? 90m : duplicatas.Sum(d => d.Valor);
        var dups = string.Concat(duplicatas.Select((d, i) =>
            $"<dup><nDup>{i + 1:000}</nDup><dVenc>{d.Venc.ToString("yyyy-MM-dd", inv)}</dVenc><vDup>{d.Valor.ToString("0.00", inv)}</vDup></dup>"));
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00"><NFe><infNFe Id="NFe{chave}" versao="4.00">
            <ide><mod>55</mod><serie>1</serie><nNF>{numero}</nNF><dhEmi>{emissao.ToString("yyyy-MM-dd", inv)}T10:00:00-03:00</dhEmi></ide>
            <emit><CNPJ>{cnpj}</CNPJ><xNome>{nome}</xNome></emit><dest><CNPJ>{CnpjDaClinicaNaPrevia}</CNPJ><xNome>Clínica Exemplo (fictícia)</xNome></dest>
            <total><ICMSTot><vNF>{total.ToString("0.00", inv)}</vNF></ICMSTot></total>{(dups.Length > 0 ? $"<cobr>{dups}</cobr>" : string.Empty)}
            </infNFe></NFe><protNFe><infProt><chNFe>{chave}</chNFe><cStat>100</cStat></infProt></protNFe></nfeProc>
            """;
        return (Encoding.UTF8.GetBytes(xml), chave);
    }
}
