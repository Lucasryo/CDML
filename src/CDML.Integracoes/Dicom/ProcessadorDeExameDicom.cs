using System.Globalization;
using System.IO.Compression;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Dominio.Consultorio;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.NativeCodec;
using FellowOakDicom.Imaging.Render;

namespace CDML.Integracoes.Dicom;

/// <summary>
/// Lê o zip do exame (com ou sem DICOMDIR) e gera as miniaturas, com fo-dicom 5 (MS-PL) e os codecs nativos do fo-dicom.Codecs
/// (MS-PL; libjpeg-turbo, OpenJPEG, CharLS, OpenJPH: BSD/IJG). Segurança (v84): o nome que vem no zip NUNCA vira caminho (cada arquivo é
/// extraído como 00001.dcm...), e caminho perigoso recusa o zip inteiro (zip slip); a descompressão é contada byte a byte (bomba:
/// total, razão por arquivo e tamanho por arquivo); arquivo que não é DICOM é ignorado; a imagem grande é lida sob demanda (memória).
/// </summary>
public sealed class ProcessadorDeExameDicom : IProcessadorDeExameDicom
{
    private static readonly object Trava = new();
    private static bool _preparado;

    public Task<LeituraDoExameDicom> ProcessarAsync(string arquivoZip, string pasta, IProgress<AndamentoDicom> progresso, CancellationToken ct) =>
        Task.Run(() => Processar(arquivoZip, pasta, progresso, ct), ct);

    private static LeituraDoExameDicom Processar(string arquivoZip, string pasta, IProgress<AndamentoDicom> progresso, CancellationToken ct)
    {
        Preparar();
        var extraidos = Extrair(arquivoZip, Path.Combine(pasta, "arquivos"), progresso, ct);
        var miniaturas = Directory.CreateDirectory(Path.Combine(pasta, "miniaturas")).FullName;

        // 1) Lê os cabeçalhos (sem os pixels) e fica só com o que tem imagem.
        var lidos = new List<Cabecalho>();
        var ignorados = 0;
        for (var i = 0; i < extraidos.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var c = LerCabecalho(extraidos[i]);
            if (c is null)
            {
                ignorados++;
                Apagar(extraidos[i]);
            }
            else
            {
                lidos.Add(c);
            }

            if (i % 20 == 0)
            {
                progresso.Report(new AndamentoDicom(SituacaoDaImportacaoDicom.Lendo, 40 + (int)(10.0 * i / Math.Max(1, extraidos.Count)),
                    $"Lendo {i + 1:N0} de {extraidos.Count:N0} arquivos".Replace(',', '.')));
            }
        }

        if (lidos.Count == 0)
        {
            throw new ZipDicomRecusadoException("Nenhuma imagem DICOM foi encontrada no zip. Confira se é o arquivo que sai da máquina do exame.");
        }

        // 2) Estudo › série › imagens (na ordem do número da imagem), e as miniaturas.
        var total = lidos.Sum(l => Quadros(l.Quadros).Count);
        var feitas = 0;
        var contador = 0;
        var estudos = new List<EstudoLidoDicom>();
        foreach (var estudo in lidos.GroupBy(ChaveDoEstudo(lidos)).OrderBy(g => g.Min(x => x.DataDoEstudo ?? DateOnly.MaxValue)))
        {
            var series = new List<SerieLidaDicom>();
            foreach (var serie in estudo.GroupBy(l => l.Serie).OrderBy(g => g.First().NumeroDaSerie ?? int.MaxValue))
            {
                var imagens = new List<ImagemLidaDicom>();
                var primeiro = serie.First();
                foreach (var arquivo in serie.OrderBy(x => x.NumeroDaImagem ?? int.MaxValue))
                {
                    var quadros = Quadros(arquivo.Quadros);
                    foreach (var q in quadros)
                    {
                        ct.ThrowIfCancellationRequested();
                        var id = $"i{++contador}";
                        var png = Path.Combine(miniaturas, id + ".png");
                        try
                        {
                            var (l, a) = Miniatura(arquivo.Caminho, q, png);
                            imagens.Add(new ImagemLidaDicom(id, Legenda(primeiro.NumeroDaSerie, arquivo.NumeroDaImagem, q, arquivo.Quadros), png, l, a));
                        }
#pragma warning disable CA1031 // um quadro que não abre (codec raro, arquivo truncado) não derruba o exame: fica de fora
                        catch (Exception)
                        {
                        }
#pragma warning restore CA1031

                        feitas++;
                        progresso.Report(new AndamentoDicom(SituacaoDaImportacaoDicom.GerandoMiniaturas, 50 + (int)(49.0 * feitas / Math.Max(1, total)),
                            $"Preparando as imagens: {feitas:N0} de {total:N0}".Replace(',', '.')));
                    }

                    Apagar(arquivo.Caminho); // o DICOM não fica: só a miniatura
                }

                if (imagens.Count > 0)
                {
                    series.Add(new SerieLidaDicom($"s{series.Count + 1}-{estudos.Count + 1}", primeiro.NumeroDaSerie,
                        primeiro.DescricaoDaSerie ?? (primeiro.NumeroDaSerie is { } n ? $"Série {n}" : "Série"), primeiro.Modalidade, imagens));
                }
            }

            if (series.Count > 0)
            {
                var p = estudo.First();
                estudos.Add(new EstudoLidoDicom($"e{estudos.Count + 1}", p.DescricaoDoEstudo ?? DescricaoPadrao(series), string.Join(", ", series.Select(s => s.Modalidade)
                    .Where(m => m.Length > 0).Distinct()), p.DataDoEstudo, series,
                    estudo.Select(x => x.Acesso).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))));
            }
        }

        if (estudos.Count == 0)
        {
            throw new ZipDicomRecusadoException("As imagens do exame não puderam ser abertas (formato de compressão não suportado). Fale com o suporte.");
        }

        var comNome = lidos.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.Paciente));
        return new LeituraDoExameDicom(estudos, lidos.Count, ignorados, comNome?.Paciente, comNome?.Nascimento, comNome?.IdDoPaciente);
    }

    // ───── O zip, com os limites ─────

    internal static List<string> Extrair(string arquivoZip, string destino, IProgress<AndamentoDicom> progresso, CancellationToken ct)
    {
        Directory.CreateDirectory(destino);
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(arquivoZip);
        }
        catch (InvalidDataException)
        {
            throw new ZipDicomRecusadoException("O arquivo não é um zip válido. Envie o .zip que sai da máquina do exame.");
        }

        using (zip)
        {
            var entradas = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
            if (zip.Entries.Any(e => CaminhoPerigoso(e.FullName)))
            {
                throw new ZipDicomRecusadoException("O zip tem um caminho fora da pasta (arquivo perigoso) e foi recusado.");
            }

            if (entradas.Count > RegrasDoExameDicom.ArquivosMaximos)
            {
                throw new ZipDicomRecusadoException($"O zip tem {entradas.Count:N0} arquivos; o limite é {RegrasDoExameDicom.ArquivosMaximos:N0}. Envie o exame em partes.".Replace(',', '.'));
            }

            var extraidos = new List<string>(entradas.Count);
            long total = 0;
            var buffer = new byte[81920];
            for (var i = 0; i < entradas.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var e = entradas[i];
                if (e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    continue; // zip dentro de zip não é aberto
                }

                var caminho = Path.Combine(destino, $"{i + 1:D5}.dcm");
                long doArquivo = 0;
                using (var de = e.Open())
                using (var para = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write))
                {
                    int lidos;
                    while ((lidos = de.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        doArquivo += lidos;
                        total += lidos;
                        if (doArquivo > RegrasDoExameDicom.ArquivoMaximo || total > RegrasDoExameDicom.DescompactadoMaximo
                            || (doArquivo > 1024 * 1024 && doArquivo > Math.Max(1, e.CompressedLength) * RegrasDoExameDicom.RazaoMaxima))
                        {
                            throw new ZipDicomRecusadoException("O zip descompacta muito além do tamanho dele (arquivo perigoso) e foi recusado.");
                        }

                        para.Write(buffer, 0, lidos);
                    }
                }

                extraidos.Add(caminho);
                if (i % 20 == 0)
                {
                    progresso.Report(new AndamentoDicom(SituacaoDaImportacaoDicom.Lendo, (int)(40.0 * i / Math.Max(1, entradas.Count)),
                        $"Abrindo o zip: {i + 1:N0} de {entradas.Count:N0} arquivos".Replace(',', '.')));
                }
            }

            return extraidos;
        }
    }

    internal static bool CaminhoPerigoso(string nome)
    {
        var n = nome.Replace('\\', '/');
        return n.StartsWith('/') || (n.Length > 1 && n[1] == ':') || n.Split('/').Any(p => p == "..");
    }

    // ───── O DICOM ─────

    private sealed record Cabecalho(string Caminho, string Estudo, string Serie, int? NumeroDaSerie, int? NumeroDaImagem, int Quadros, string Modalidade,
        string? DescricaoDaSerie, string? DescricaoDoEstudo, DateOnly? DataDoEstudo, string? Paciente, DateOnly? Nascimento, string? IdDoPaciente,
        string? Acesso = null);

    private static Cabecalho? LerCabecalho(string caminho)
    {
        try
        {
            var info = new FileInfo(caminho);
            if (info.Length < 132 || !(TemPreambulo(caminho) || info.Length < 50L * 1024 * 1024))
            {
                return null;
            }

            var f = DicomFile.Open(caminho, FileReadOption.SkipLargeTags);
            var ds = f.Dataset;
            if (!ds.Contains(DicomTag.PixelData) && !ds.Contains(DicomTag.Rows))
            {
                return null; // DICOMDIR, laudo estruturado, documento: não é imagem
            }

            if (!ds.Contains(DicomTag.Rows) || !ds.Contains(DicomTag.Columns))
            {
                return null;
            }

            return new Cabecalho(caminho,
                ds.GetSingleValueOrDefault(DicomTag.StudyInstanceUID, "estudo"),
                ds.GetSingleValueOrDefault(DicomTag.SeriesInstanceUID, "serie"),
                Inteiro(ds, DicomTag.SeriesNumber), Inteiro(ds, DicomTag.InstanceNumber),
                Math.Max(1, Inteiro(ds, DicomTag.NumberOfFrames) ?? 1),
                ds.GetSingleValueOrDefault(DicomTag.Modality, string.Empty).Trim().ToUpperInvariant(),
                Texto(ds, DicomTag.SeriesDescription), Texto(ds, DicomTag.StudyDescription), Data(ds, DicomTag.StudyDate) ?? Data(ds, DicomTag.SeriesDate),
                Texto(ds, DicomTag.PatientName), Data(ds, DicomTag.PatientBirthDate), Texto(ds, DicomTag.PatientID),
                Texto(ds, DicomTag.AccessionNumber));
        }
#pragma warning disable CA1031 // o que não abre como DICOM é ignorado (e contado)
        catch (Exception)
        {
            return null;
        }
#pragma warning restore CA1031
    }

    private static bool TemPreambulo(string caminho)
    {
        using var s = File.OpenRead(caminho);
        Span<byte> b = stackalloc byte[4];
        s.Position = 128;
        return s.Read(b) == 4 && b.SequenceEqual("DICM"u8);
    }

    /// <summary>Os quadros que viram miniatura: todos até 5; acima, os quadros-chave (primeiro, ¼, ½, ¾ e último).</summary>
    internal static IReadOnlyList<int> Quadros(int total) =>
        total <= RegrasDoExameDicom.QuadrosChave ? Enumerable.Range(0, total).ToList() : RegrasDoExameDicom.Amostra(total, RegrasDoExameDicom.QuadrosChave).Order().ToList();

    /// <summary>
    /// O rótulo curto do canto da imagem (modelo do centro de diagnóstico, 28/11): "S2 · 14" (série e número), "S3 · 1 · q4/12" no
    /// multiframe.
    /// </summary>
    internal static string Legenda(int? serie, int? imagem, int quadro, int quadros)
    {
        var partes = new List<string>();
        if (serie is { } s) partes.Add($"S{s}");
        if (imagem is { } i) partes.Add(i.ToString(CultureInfo.InvariantCulture));
        if (quadros > 1) partes.Add($"q{quadro + 1}/{quadros}");
        return partes.Count == 0 ? "Imagem" : string.Join(" · ", partes);
    }

    /// <summary>
    /// A chave do estudo. O número do exame (AccessionNumber) junta o que é o mesmo exame; sem ele, o StudyInstanceUID. A captura
    /// secundária de algumas máquinas manda CADA imagem como estudo próprio (prova de 28/11: 40 imagens viravam 40 estudos de 1
    /// imagem): se todo estudo tem 1 arquivo só e o paciente é o mesmo, é um exame só.
    /// </summary>
    private static Func<Cabecalho, string> ChaveDoEstudo(IReadOnlyList<Cabecalho> lidos)
    {
        string Basica(Cabecalho c) => string.IsNullOrWhiteSpace(c.Acesso) ? c.Estudo : "acesso:" + c.Acesso;
        var grupos = lidos.GroupBy(Basica).ToList();
        var soAvulsos = grupos.Count > 1 && grupos.All(g => g.Count() == 1)
            && lidos.Select(l => (l.Paciente ?? string.Empty).Trim().ToUpperInvariant()).Distinct().Count() == 1;
        return soAvulsos ? _ => "um-exame" : Basica;
    }

    private static string DescricaoPadrao(IReadOnlyList<SerieLidaDicom> series) =>
        series.Select(s => s.Modalidade).FirstOrDefault(m => m.Length > 0) is { } m ? $"Exame de imagem ({m})" : "Exame de imagem";

    /// <summary>Uma miniatura: janela/nível do arquivo ou o percentil 1–99,5%; cinza ou RGB; o lado maior até 1024 px.</summary>
    internal static (int Largura, int Altura) Miniatura(string caminho, int quadro, string destino)
    {
        var f = DicomFile.Open(caminho, FileReadOption.ReadLargeOnDemand);
        var ds = f.Dataset;
        var fotometria = ds.GetSingleValueOrDefault(DicomTag.PhotometricInterpretation, "MONOCHROME2").Trim().ToUpperInvariant();
        var cinza = fotometria.StartsWith("MONOCHROME", StringComparison.Ordinal);
        var imagem = new DicomImage(ds, quadro);
        if (cinza && !TemJanela(ds))
        {
            var (centro, largura) = JanelaPorPercentil(ds, quadro);
            imagem.WindowCenter = centro;
            imagem.WindowWidth = largura;
        }

        using var renderizada = imagem.RenderImage(quadro);
        var bgra = renderizada.AsBytes(); // 4 bytes por pixel: B, G, R, A
        var (l, a) = (imagem.Width, imagem.Height);
        var escala = Math.Min(1.0, RegrasDoExameDicom.MiniaturaLadoMaximo / (double)Math.Max(l, a));
        var nl = Math.Max(1, (int)Math.Round(l * escala));
        var na = Math.Max(1, (int)Math.Round(a * escala));
        var canais = cinza ? 1 : 3;
        var saida = new byte[nl * na * canais];
        for (var y = 0; y < na; y++)
        {
            var y0 = (int)((long)y * a / na);
            var y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * a / na));
            for (var x = 0; x < nl; x++)
            {
                var x0 = (int)((long)x * l / nl);
                var x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * l / nl));
                long r = 0, g = 0, b = 0, n = 0;
                for (var yy = y0; yy < y1; yy++)
                {
                    for (var xx = x0; xx < x1; xx++)
                    {
                        var p = ((yy * l) + xx) * 4;
                        b += bgra[p];
                        g += bgra[p + 1];
                        r += bgra[p + 2];
                        n++;
                    }
                }

                var o = ((y * nl) + x) * canais;
                if (cinza)
                {
                    saida[o] = (byte)(r / n);
                }
                else
                {
                    saida[o] = (byte)(r / n);
                    saida[o + 1] = (byte)(g / n);
                    saida[o + 2] = (byte)(b / n);
                }
            }
        }

        File.WriteAllBytes(destino, PngSimples.Gravar(nl, na, cinza, saida));
        return (nl, na);
    }

    private static bool TemJanela(DicomDataset ds) =>
        ds.TryGetValues<double>(DicomTag.WindowCenter, out var c) && c is { Length: > 0 } && ds.TryGetValues<double>(DicomTag.WindowWidth, out var w) && w is { Length: > 0 } && w[0] > 0;

    /// <summary>Sem janela no arquivo: o centro e a largura entre os percentis 1 e 99,5 dos valores (já com RescaleSlope/Intercept).</summary>
    internal static (double Centro, double Largura) JanelaPorPercentil(DicomDataset ds, int quadro)
    {
        var dados = PixelDataFactory.Create(DicomPixelData.Create(ds), quadro);
        var inclinacao = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0);
        var intercepto = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
        var passo = Math.Max(1, (int)Math.Sqrt((double)dados.Width * dados.Height / 250_000));
        var valores = new List<double>();
        for (var y = 0; y < dados.Height; y += passo)
        {
            for (var x = 0; x < dados.Width; x += passo)
            {
                valores.Add((dados.GetPixel(x, y) * inclinacao) + intercepto);
            }
        }

        if (valores.Count == 0)
        {
            return (128, 256);
        }

        valores.Sort();
        var baixo = valores[(int)(0.01 * (valores.Count - 1))];
        var alto = valores[(int)(0.995 * (valores.Count - 1))];
        return ((baixo + alto) / 2, Math.Max(1, alto - baixo));
    }

    private static int? Inteiro(DicomDataset ds, DicomTag tag) =>
        ds.TryGetSingleValue<string>(tag, out var s) && int.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static string? Texto(DicomDataset ds, DicomTag tag) =>
        ds.TryGetString(tag, out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static DateOnly? Data(DicomDataset ds, DicomTag tag) =>
        ds.TryGetString(tag, out var s) && DateOnly.TryParseExact(s?.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static void Apagar(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>O fo-dicom configurado uma vez: os codecs nativos (JPEG, JPEG 2000, JPEG-LS); sem eles, o transcodificador padrão.</summary>
    internal static void Preparar()
    {
        lock (Trava)
        {
            if (_preparado) return;
            try
            {
                new DicomSetupBuilder().RegisterServices(s => s.AddFellowOakDicom().AddTranscoderManager<NativeTranscoderManager>().AddImageManager<RawImageManager>())
                    .SkipValidation().Build();
            }
#pragma warning disable CA1031 // sem o nativo (plataforma rara), fica o leitor sem compressão; o arquivo comprimido é ignorado
            catch (Exception)
            {
                new DicomSetupBuilder().RegisterServices(s => s.AddFellowOakDicom().AddImageManager<RawImageManager>()).SkipValidation().Build();
            }
#pragma warning restore CA1031

            _preparado = true;
        }
    }
}
