using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Dominio.Consultorio;
using CDML.Integracoes.Dicom;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Dicom;

/// <summary>
/// Imagens DICOM em PDF (v84), sem banco: as regras puras, a leitura do zip com fo-dicom (cinza com e sem janela, RGB, multiframe,
/// MONOCHROME1, JPEG pelos codecs nativos, arquivo que não é DICOM), os ataques (zip slip, bomba, arquivos demais), o PNG e o PDF.
/// Só DICOM inventado (DicomFicticio).
/// </summary>
public sealed class ExameDicomTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cdml-dicom-teste-" + Guid.NewGuid().ToString("N"));

    public ExameDicomTests()
    {
        ProcessadorDeExameDicom.Preparar();
        Directory.CreateDirectory(_pasta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    private sealed class Nada : IProgress<AndamentoDicom>
    {
        public List<AndamentoDicom> Andamentos { get; } = [];

        public void Report(AndamentoDicom value) => Andamentos.Add(value);
    }

    private async Task<LeituraDoExameDicom> LerAsync(byte[] zip)
    {
        var arquivo = Path.Combine(_pasta, "exame.zip");
        await File.WriteAllBytesAsync(arquivo, zip);
        return await new ProcessadorDeExameDicom().ProcessarAsync(arquivo, _pasta, new Nada(), CancellationToken.None);
    }

    // ───── Regras ─────

    [Theory]
    [InlineData("PRADO^HELENA^NUNES", "Helena Prado Nunes", true)]
    [InlineData("HELENA PRADO NUNES", "Helena Prado Nunes", true)]
    [InlineData("PRADO^HELENA", "Helena Prado Nunes", true)]
    [InlineData("SILVA^JOSE", "José da Silva", true)]
    [InlineData("SOUZA^MARIA", "Helena Prado Nunes", false)]
    [InlineData("HELENA", "Helena Prado Nunes", false)]
    [InlineData(null, "Helena Prado Nunes", true)]
    public void O_nome_do_dicom_bate_com_a_ficha_sem_acento_em_qualquer_ordem(string? noExame, string naFicha, bool bate) =>
        RegrasDoExameDicom.PacienteBate(noExame, null, naFicha, null).Should().Be(bate);

    [Fact]
    public void O_nascimento_diferente_nao_bate_e_o_aviso_diz_os_dois_nomes()
    {
        RegrasDoExameDicom.PacienteBate("PRADO^HELENA", new DateOnly(1985, 3, 14), "Helena Prado", new DateOnly(1985, 3, 15)).Should().BeFalse();
        RegrasDoExameDicom.NomeLegivel("PRADO^HELENA^NUNES").Should().Be("HELENA NUNES PRADO");
        RegrasDoExameDicom.CpfMascarado("529.982.247-25").Should().Be("***.982.247-**");
        RegrasDoExameDicom.CpfMascarado("12345").Should().BeNull();
        RegrasDoExameDicom.AvisoDePacienteDiferente("Maria Souza", new DateOnly(1970, 1, 2), "Helena Prado", null)
            .Should().Be("O exame é de MARIA SOUZA (nasc. 02/01/1970); a ficha é de HELENA PRADO. Confira antes de guardar.");
    }

    [Fact]
    public void Ate_48_vem_tudo_marcado_e_acima_TC_traz_uma_amostra()
    {
        RegrasDoExameDicom.Marcadas([("CR", 2), ("US", 10)]).Select(s => s.Count).Should().Equal(2, 10);
        var grande = RegrasDoExameDicom.Marcadas([("CR", 2), ("CT", 300), ("MR", 100)]);
        grande[0].Count.Should().Be(2, "a série pequena que não é TC/RM vem inteira");
        (grande[1].Count + grande[2].Count).Should().BeLessThanOrEqualTo(46).And.BeGreaterThan(0);
        grande[1].Should().Contain([0, 299], "a amostra vai do primeiro ao último");
        RegrasDoExameDicom.Amostra(40, 5).Should().BeEquivalentTo([0, 10, 20, 29, 39]);
    }

    [Fact]
    public void Uma_pagina_por_serie_grade_densa_automatica_e_layout_fora_da_lista_e_recusado()
    {
        // Dono, 28/11: o modelo do centro de diagnóstico. Até 4 → 2×2; até 9 → 3×3; mais → 4×5 (o máximo da A4).
        RegrasDoExameDicom.GradeAutomatica(1).Should().Be((1, 1));
        RegrasDoExameDicom.GradeAutomatica(4).Should().Be((2, 2));
        RegrasDoExameDicom.GradeAutomatica(9).Should().Be((3, 3));
        RegrasDoExameDicom.GradeAutomatica(10).Should().Be((4, 5));
        RegrasDoExameDicom.Grade(20).Should().Be((4, 5));
        RegrasDoExameDicom.LayoutsPermitidos.Should().Equal(0, 1, 2, 4, 6, 9, 20);

        static List<(string, string, int)> Series(params int[] quantos) =>
            quantos.SelectMany((n, s) => Enumerable.Range(1, n).Select(i => ($"s{s}", $"Série {s + 1}", i))).ToList();

        // 3 séries (3, 9 e 45): uma página cada; a longa continua (20 + 20 + 5); duas séries nunca dividem a página.
        var auto = RegrasDoExameDicom.PaginasPorSerie(Series(3, 9, 45), RegrasDoExameDicom.Automatico);
        auto.Select(p => (p.Serie, p.Colunas, p.Linhas, p.Imagens.Count)).Should().Equal(
            ("Série 1", 2, 2, 3), ("Série 2", 3, 3, 9), ("Série 3 (1/3)", 4, 5, 20), ("Série 3 (2/3)", 4, 5, 20), ("Série 3 (3/3)", 4, 5, 5));

        // A captura secundária (cada imagem uma série): as séries de uma imagem, seguidas, viram uma página só.
        var avulsas = RegrasDoExameDicom.PaginasPorSerie(Series(1, 1, 1, 1, 1, 6), RegrasDoExameDicom.Automatico);
        avulsas.Select(p => (p.Serie, p.Imagens.Count)).Should().Equal(("Séries 1 a 5", 5), ("Série 6", 6));

        // O exame de ~400 imagens (o de produção tinha 406): ~20 folhas, não 400.
        RegrasDoExameDicom.PaginasPorSerie(Series(400), RegrasDoExameDicom.Automatico).Should().HaveCount(20);
        RegrasDoExameDicom.PaginasPorSerie(Series(10), 4).Select(p => p.Imagens.Count).Should().Equal(4, 4, 2);
        FluentActions.Invoking(() => RegrasDoExameDicom.PaginasPorSerie(Series(1), 3)).Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>();
    }

    [Fact]
    public async Task Captura_secundaria_com_um_estudo_por_imagem_vira_um_exame_so_e_o_numero_do_exame_vem_do_dicom()
    {
        // Prova de 28/11: antes, 40 imagens (cada uma estudo e série próprios) viravam 40 estudos de 1 imagem.
        var zip = DicomFicticio.Zip(Enumerable.Range(1, 40).Select(i => ($"IM{i}", DicomFicticio.Cinza16(
            i.ToString(System.Globalization.CultureInfo.InvariantCulture), 1, "OT", estudo: $"1.2.826.0.1.9.{i}"))).ToArray());
        var leitura = await LerAsync(zip);
        leitura.Estudos.Should().ContainSingle().Which.Series.Should().HaveCount(40);

        // Com o número do exame (AccessionNumber), o que tem o mesmo número é um exame, mesmo com estudos diferentes.
        var comNumero = await LerAsync(DicomFicticio.Zip(
            ("A1", DicomFicticio.Cinza16("1", 1, estudo: "1.2.826.0.1.8.1", acesso: "ACC-FICT-77")),
            ("A2", DicomFicticio.Cinza16("1", 2, estudo: "1.2.826.0.1.8.1", acesso: "ACC-FICT-77")),
            ("A3", DicomFicticio.Cinza16("2", 1, estudo: "1.2.826.0.1.8.2", acesso: "ACC-FICT-77"))));
        comNumero.Estudos.Should().ContainSingle().Which.NumeroDoExame.Should().Be("ACC-FICT-77");
    }

    // ───── Leitura com fo-dicom ─────

    [Fact]
    public async Task Le_o_zip_agrupa_por_serie_gera_as_miniaturas_e_ignora_o_que_nao_e_dicom()
    {
        var zip = DicomFicticio.Zip(
            ("DICOM/S1/IM2", DicomFicticio.Cinza16("1", 2)),
            ("DICOM/S1/IM1", DicomFicticio.Cinza16("1", 1, comJanela: false)),
            ("DICOM/S2/IM1", DicomFicticio.Rgb("2", 1)),
            ("DICOM/S3/CLIPE", DicomFicticio.Cinza16("3", 1, "US", quadros: 12)),
            ("DICOM/S4/IM1", DicomFicticio.Cinza16("4", 1, "CR", monocromo1: true)),
            ("DICOM/S5/IM1", DicomFicticio.CinzaJpeg("5", 1)),
            ("DICOMDIR", DicomFicticio.SemImagem()),
            ("LEIAME.TXT", Encoding.UTF8.GetBytes("Visualizador fictício")),
            ("viewer/programa.exe", new byte[5000]));

        var leitura = await LerAsync(zip);

        leitura.ArquivosLidos.Should().Be(6);
        leitura.ArquivosIgnorados.Should().Be(3, "o DICOMDIR (sem imagem), o texto e o programa");
        (leitura.NomeNoExame, leitura.NascimentoNoExame).Should().Be(("FICTICIA^PACIENTE", new DateOnly(1990, 3, 10)));
        var estudo = leitura.Estudos.Should().ContainSingle().Subject;
        estudo.Descricao.Should().Be("Exame fictício de teste");
        estudo.Data.Should().Be(new DateOnly(2026, 11, 10));
        estudo.Series.Select(s => s.Numero).Should().Equal(1, 2, 3, 4, 5);
        estudo.Series[0].Imagens.Select(i => i.Legenda).Should().Equal("S1 · 1", "S1 · 2");
        EstudoLidoDicom.RotuloDaSerie(estudo.Series[0]).Should().Be("Série 1 · Série fictícia 1");
        estudo.Series[2].Imagens.Should().HaveCount(5, "o clipe de 12 quadros dá 5 quadros-chave");
        estudo.Series[2].Imagens[^1].Legenda.Should().Be("S3 · 1 · q12/12");
        estudo.Modalidades.Should().Be("CT, US, CR, MR");

        foreach (var im in estudo.Series.SelectMany(s => s.Imagens))
        {
            var png = PngSimples.Ler(await File.ReadAllBytesAsync(im.ArquivoPng));
            (png.Largura, png.Altura).Should().Be((im.Largura, im.Altura));
        }

        PngSimples.Ler(await File.ReadAllBytesAsync(estudo.Series[1].Imagens[0].ArquivoPng)).Cinza.Should().BeFalse("o RGB fica colorido");
        PngSimples.Ler(await File.ReadAllBytesAsync(estudo.Series[0].Imagens[0].ArquivoPng)).Cinza.Should().BeTrue();
        Directory.GetFiles(Path.Combine(_pasta, "arquivos")).Should().BeEmpty("os DICOM extraídos não ficam: só as miniaturas");

        // O PDF com as imagens lidas, no automático: uma página por série (as séries de 1 imagem juntas). CDML_DICOM_PDF_SAIDA guarda o
        // arquivo para conferir a olho.
        var paraPdf = new List<(string, string, ImagemParaPdf)>();
        foreach (var s in estudo.Series)
        {
            foreach (var im in s.Imagens)
            {
                paraPdf.Add((s.Id, EstudoLidoDicom.RotuloDaSerie(s), new ImagemParaPdf(await File.ReadAllBytesAsync(im.ArquivoPng), im.Legenda)));
            }
        }

        // O logo da própria clínica (ativo do produto, em wwwroot/marca), como no timbre da folha da tela.
        var raiz = AppContext.BaseDirectory;
        while (raiz is not null && !File.Exists(Path.Combine(raiz, "CDML.sln"))) raiz = Path.GetDirectoryName(raiz);
        var logo = await File.ReadAllBytesAsync(Path.Combine(raiz!, "src", "CDML.Web", "wwwroot", "marca", "lagomar-logo-grafite.png"));
        var pdf = new PdfDoExameDicom(logo).Gerar(new FolhaParaPdf("Clínica Fictícia", "Rua Inventada, 10 · (00) 0000-0000", "Clínica Fictícia · Rua Inventada, 10",
            [new("nome", "Nome do paciente", "Paciente Fictícia", false, null), new("idade", "Idade", "36 anos", false, null),
             new("nascimento", "Data de nascimento", "10/03/1990", false, null), new("sexo", "Sexo", "Feminino", false, null),
             new("convênio", "Convênio e carteirinha", "Convênio Fictício de Saúde Suplementar Nacional · carteirinha AURORA-0000-1111-2222-3333-4444", false, null),
             new("endereço", "Endereço", "Rua Inventada, 10", false, null)],
            estudo.Descricao, estudo.Modalidades, estudo.Data, "ACC-FICT-1", RegrasDoExameDicom.PaginasPorSerie(paraPdf, RegrasDoExameDicom.Automatico), DateTimeOffset.UtcNow));
        var textoDoPdf = Encoding.Latin1.GetString(pdf);
        // Séries 1 (2), 2 (1), 3 (5 quadros-chave), 4 (1) e 5 (1): páginas S1, S2, S3 e "Séries 4 a 5".
        textoDoPdf.Should().Contain("/Count 4").And.Contain("(Página 1 de 4)").And.Contain("Nº ACC-FICT-1").And.Contain("(S1 · 1)");
        textoDoPdf.Should().Contain("(Séries 4 a 5)");
        textoDoPdf.Split("/Width 1187").Length.Should().Be(2, "o logo é embutido uma vez e usado em todas as folhas");
        if (Environment.GetEnvironmentVariable("CDML_DICOM_PDF_SAIDA") is { Length: > 0 } saida)
        {
            await File.WriteAllBytesAsync(saida, pdf);
        }
    }

    [Fact]
    public void A_janela_por_percentil_cobre_os_valores_do_degrade()
    {
        var f = FellowOakDicom.DicomFile.Open(new MemoryStream(DicomFicticio.Cinza16("1", 1, comJanela: false)));
        var (centro, largura) = ProcessadorDeExameDicom.JanelaPorPercentil(f.Dataset, 0);
        centro.Should().BeInRange(-1024 + 1500, -1024 + 2500, "o degradê vai de 0 a ~4000, com intercepto -1024");
        largura.Should().BeGreaterThan(3000);
    }

    // ───── Segurança ─────

    [Fact]
    public async Task Zip_slip_e_recusado_inteiro()
    {
        var zip = DicomFicticio.Zip(("../../fora.dcm", DicomFicticio.Cinza16("1", 1)));
        await FluentActions.Awaiting(() => LerAsync(zip)).Should().ThrowAsync<ZipDicomRecusadoException>().WithMessage("*fora da pasta*");
        File.Exists(Path.Combine(_pasta, "..", "fora.dcm")).Should().BeFalse();
        ProcessadorDeExameDicom.CaminhoPerigoso("C:/Windows/x.dcm").Should().BeTrue();
        ProcessadorDeExameDicom.CaminhoPerigoso("/etc/x").Should().BeTrue();
        ProcessadorDeExameDicom.CaminhoPerigoso("DICOM/..hidden/IM1").Should().BeFalse();
    }

    [Fact]
    public async Task Bomba_de_descompressao_e_recusada()
    {
        var zip = DicomFicticio.Zip(("bomba.dcm", new byte[20 * 1024 * 1024]));
        zip.Length.Should().BeLessThan(200 * 1024, "20 MB de zeros comprimem muito");
        await FluentActions.Awaiting(() => LerAsync(zip)).Should().ThrowAsync<ZipDicomRecusadoException>().WithMessage("*perigoso*");
    }

    [Fact]
    public async Task Arquivos_demais_e_zip_invalido_sao_recusados_com_a_frase()
    {
        var muitos = DicomFicticio.Zip(Enumerable.Range(1, RegrasDoExameDicom.ArquivosMaximos + 1).Select(i => ($"f{i}", new byte[] { 1 })).ToArray());
        await FluentActions.Awaiting(() => LerAsync(muitos)).Should().ThrowAsync<ZipDicomRecusadoException>().WithMessage("*2.001 arquivos*2.000*");
        await FluentActions.Awaiting(() => LerAsync(Encoding.UTF8.GetBytes("não sou zip"))).Should().ThrowAsync<ZipDicomRecusadoException>().WithMessage("*não é um zip*");
        await FluentActions.Awaiting(() => LerAsync(DicomFicticio.Zip(("a.txt", [1, 2, 3])))).Should().ThrowAsync<ZipDicomRecusadoException>()
            .WithMessage("Nenhuma imagem DICOM*");
    }

    [Fact]
    public async Task A_fila_apaga_a_pasta_em_erro_e_guarda_a_frase()
    {
        var fila = new FilaDeExamesDicom(Path.Combine(_pasta, "fila"));
        var i = fila.Criar(Guid.NewGuid(), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
        await File.WriteAllBytesAsync(i.ArquivoZip, DicomFicticio.Zip(("../x", [1])));
        await FilaDeExamesDicom.ProcessarAsync(i, new ProcessadorDeExameDicom(), CancellationToken.None);
        (i.Situacao, i.Erro).Should().Be((SituacaoDaImportacaoDicom.Falhou, "O zip tem um caminho fora da pasta (arquivo perigoso) e foi recusado."));
        Directory.Exists(i.Pasta).Should().BeFalse("a pasta temporária é apagada também em erro");

        var esquecida = fila.Criar(Guid.NewGuid(), null, null, DateTimeOffset.UtcNow.AddHours(-3));
        Directory.CreateDirectory(Path.Combine(fila.PastaBase, "orfa"));
        fila.Varrer(DateTimeOffset.UtcNow);
        (fila.Obter(esquecida.Id), Directory.Exists(esquecida.Pasta), Directory.Exists(Path.Combine(fila.PastaBase, "orfa"))).Should().Be((null, false, false));
    }

    // ───── PNG e PDF ─────

    [Fact]
    public void O_png_proprio_volta_igual_e_o_pdf_tem_as_folhas_e_a_pagina_x_de_y()
    {
        var cinza = PngSimples.Gravar(4, 2, true, [0, 64, 128, 255, 10, 20, 30, 40]);
        var lido = PngSimples.Ler(cinza);
        (lido.Largura, lido.Altura, lido.Cinza).Should().Be((4, 2, true));
        using (var z = new ZLibStream(new MemoryStream(lido.Zlib), CompressionMode.Decompress))
        using (var m = new MemoryStream())
        {
            z.CopyTo(m);
            m.ToArray().Should().Equal(0, 0, 64, 128, 255, 0, 10, 20, 30, 40);
        }

        var rgb = PngSimples.Gravar(2, 2, false, new byte[12]);
        var imagens = Enumerable.Range(1, 3).Select(i => new ImagemParaPdf(i == 2 ? rgb : cinza, $"Série 1 · Imagem {i}")).ToList();
        var folha = new FolhaParaPdf("Clínica Fictícia (São José)", "Rua Inventada, 10 · (00) 0000-0000", "Clínica Fictícia · Rua Inventada, 10",
            [new("nome", "Nome do paciente", "Paciente Fictícia Ção", false, null), new("cpf", "CPF", null, true, "/pacientes/x")],
            "Tomografia fictícia (crânio)", "CT", new DateOnly(2026, 11, 10), null,
            RegrasDoExameDicom.PaginasPorSerie(imagens.Select(i => ("s1", "Série 1", i)).ToList(), 2), DateTimeOffset.UtcNow);

        var pdf = new PdfDoExameDicom().Gerar(folha);

        var texto = Encoding.Latin1.GetString(pdf);
        texto.Should().StartWith("%PDF-1.4").And.EndWith("%%EOF\n");
        texto.Should().Contain("/Count 2").And.Contain("(Página 1 de 2)").And.Contain("(Página 2 de 2)");
        texto.Should().Contain("Paciente Fictícia Ção").And.Contain("/DeviceRGB").And.Contain("/DeviceGray").And.Contain("/Predictor 15");
        texto.Should().NotContain("CPF", "o que falta na ficha não sai na folha");
        // A tabela de posições aponta para cada objeto (o leitor de PDF acha tudo).
        var xref = int.Parse(texto[(texto.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        var linhas = texto[xref..].Split('\n').Skip(3).TakeWhile(l => l.EndsWith(" n ", StringComparison.Ordinal)).ToList();
        for (var n = 0; n < linhas.Count; n++)
        {
            var pos = int.Parse(linhas[n][..10], System.Globalization.CultureInfo.InvariantCulture);
            texto[pos..].Should().StartWith($"{n + 1} 0 obj");
        }
    }
}
