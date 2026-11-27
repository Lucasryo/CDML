using System.Buffers;
using System.Globalization;
using System.Text;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Dominio.Consultorio;

namespace CDML.Integracoes.Dicom;

/// <summary>
/// O PDF do exame DICOM, gerado no servidor e sem biblioteca: UM arquivo por exame, no formato do centro de diagnóstico (dono,
/// 28/11/2026): uma página por série (a longa continua), grade densa (até 4×5), as imagens na folha toda sobre o preto, o rótulo curto
/// no canto de cada uma, o cabeçalho compacto (logo, paciente, exame, data e número) e "Página X de Y" no pé. Fontes padrão do PDF (Helvetica, WinAnsi: o português sai com acento, sem embutir fonte); as
/// imagens são os PNG do sistema embutidos direto (Flate com Predictor 15).
/// </summary>
public sealed class PdfDoExameDicom : IGeradorDePdfDoExameDicom
{
    private readonly (int Largura, int Altura, byte[] Zlib)? _logo;

    /// <summary><paramref name="logoPng"/>: o logo da clínica (o mesmo do timbre da tela); sem ele, o nome da clínica em texto.</summary>
    public PdfDoExameDicom(byte[]? logoPng = null)
    {
        if (logoPng is { Length: > 0 })
        {
            var (l, a, rgb) = PngSimples.LerParaRgb(logoPng);
            var (_, _, _, zlib) = PngSimples.Ler(PngSimples.Gravar(l, a, false, rgb));
            _logo = (l, a, zlib);
        }
    }

    private const double Largura = 595.28;
    private const double Altura = 841.89;
    private const double Borda = 18;
    private const double Cabeca = 50;
    private const double Pe = 22;
    private const double Vao = 2;

    /// <summary>A resolução das imagens no PDF: o bastante para imprimir a célula (200 dpi), sem o PDF pesar à toa.</summary>
    private const double Dpi = 200;

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public byte[] Gerar(FolhaParaPdf folha)
    {
        ArgumentNullException.ThrowIfNull(folha);
        var pdf = new EscritorDePdf();
        (string Nome, int Largura, int Altura)? logo = _logo is { } lg ? pdf.ImagemFixa(lg.Largura, lg.Altura, false, lg.Zlib) : null;
        var paginas = folha.Paginas.Count == 0 ? [new PaginaDoExame<ImagemParaPdf>(string.Empty, 1, 1, [])] : folha.Paginas;
        var paciente = folha.DadosDoPaciente.FirstOrDefault(c => !c.Falta && c.Marcador == MarcadoresDoDocumento.Nome)?.Valor ?? string.Empty;
        string? Dado(string marcador) => folha.DadosDoPaciente.FirstOrDefault(c => !c.Falta && MarcadoresDoDocumento.Chave(c.Marcador) == MarcadoresDoDocumento.Chave(marcador))?.Valor;
        var sobrePaciente = string.Join(" · ", new[] { Dado(MarcadoresDoDocumento.Nascimento) is { } n ? $"nasc. {n}" : null, Dado(MarcadoresDoDocumento.Idade), Dado(MarcadoresDoDocumento.Sexo) }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var exame = string.Join(" · ", new[]
        {
            folha.Descricao, string.IsNullOrWhiteSpace(folha.Modalidade) ? null : folha.Modalidade,
            folha.DataDoExame is { } d ? $"Data {d.ToString("dd/MM/yyyy", Inv)}" : null,
            string.IsNullOrWhiteSpace(folha.NumeroDoExame) ? null : $"Nº {folha.NumeroDoExame}",
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        for (var p = 0; p < paginas.Count; p++)
        {
            var pagina = paginas[p];
            var c = new Conteudo();
            var topo = Altura - Borda;

            // Cabeçalho compacto (modelo do centro de diagnóstico): o logo, o paciente e o exame; a série da página à direita.
            var xTexto = Borda;
            if (logo is { } l)
            {
                const double AlturaDoLogo = 22;
                var w = AlturaDoLogo * l.Largura / l.Altura;
                c.Imagem(l.Nome, Borda, topo - AlturaDoLogo - 2, w, AlturaDoLogo);
                xTexto = Borda + w + 14;
            }
            else
            {
                c.Texto(Borda, topo - 14, 11, true, Cortar(folha.Clinica, 11, true, 150));
                xTexto = Borda + Math.Min(150, LarguraDoTexto(folha.Clinica, 11, true)) + 14;
            }

            var serie = string.IsNullOrWhiteSpace(pagina.Serie) ? "Imagens do exame" : pagina.Serie;
            var larguraDaSerie = Math.Min(180, LarguraDoTexto(serie, 8.5, true));
            var direita = Largura - Borda;
            var espaco = direita - larguraDaSerie - 12 - xTexto;
            c.Texto(xTexto, topo - 11, 10, true, Cortar(paciente, 10, true, espaco));
            if (sobrePaciente.Length > 0)
            {
                c.Texto(xTexto + Math.Min(espaco, LarguraDoTexto(paciente, 10, true) + 8), topo - 11, 8, false,
                    Cortar(sobrePaciente, 8, false, Math.Max(0, espaco - LarguraDoTexto(paciente, 10, true) - 8)));
            }

            c.Texto(xTexto, topo - 24, 8.5, false, Cortar(exame, 8.5, false, espaco));
            c.Texto(direita - larguraDaSerie, topo - 11, 8.5, true, Cortar(serie, 8.5, true, 180));
            if (folha.LinhaDaClinica is { } linha)
            {
                c.Texto(xTexto, topo - 36, 7, false, Cortar(linha, 7, false, espaco));
            }

            // A grade: a folha toda, fundo preto entre as imagens; o rótulo curto no canto de cada uma.
            var gradeTopo = Altura - Borda - Cabeca;
            var gradeBaixo = Borda + Pe;
            var gradeL = Largura - (2 * Borda);
            var gradeA = gradeTopo - gradeBaixo;
            c.Retangulo(Borda, gradeBaixo, gradeL, gradeA, 0);
            var celulaL = (gradeL - ((pagina.Colunas + 1) * Vao)) / pagina.Colunas;
            var celulaA = (gradeA - ((pagina.Linhas + 1) * Vao)) / pagina.Linhas;
            var ladoEmPixels = (int)Math.Ceiling(Math.Max(celulaL, celulaA) * Dpi / 72);
            for (var k = 0; k < pagina.Imagens.Count; k++)
            {
                var (larg, alt, cinza, zlib) = PngSimples.Ler(PngSimples.Reduzir(pagina.Imagens[k].Png, ladoEmPixels));
                var nome = pdf.Imagem(larg, alt, cinza, zlib);
                var cx = Borda + Vao + ((k % pagina.Colunas) * (celulaL + Vao));
                var cyTopo = gradeTopo - Vao - ((k / pagina.Colunas) * (celulaA + Vao));
                var escala = Math.Min(celulaL / larg, celulaA / alt);
                var w = larg * escala;
                var h = alt * escala;
                var ix = cx + ((celulaL - w) / 2);
                var iy = cyTopo - celulaA + ((celulaA - h) / 2);
                c.Imagem(nome, ix, iy, w, h);
                var tamanho = pagina.Colunas >= 4 ? 6 : 7.5;
                c.Texto(ix + 3, iy + h - tamanho - 2, tamanho, false, Cortar(pagina.Imagens[k].Legenda, tamanho, false, w - 6), branco: true);
            }

            // O pé: a clínica e "Página X de Y".
            var paginaN = $"Página {p + 1} de {paginas.Count}";
            var wp = LarguraDoTexto(paginaN, 7.5, false);
            c.Texto(direita - wp, Borda + 6, 7.5, false, paginaN);
            var pe = string.Join(" · ", new[] { folha.Rodape, $"Gerado em {folha.GeradoEm.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy 'às' HH:mm", Br)}" }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            c.Texto(Borda, Borda + 6, 7, false, Cortar(pe, 7, false, gradeL - wp - 16));
            pdf.Pagina(c.Bytes());
        }

        return pdf.Fechar();
    }

    // ───── Texto: medida aproximada pelas larguras da Helvetica (AFM), para cortar e alinhar ─────

    private static readonly int[] LargurasHelvetica =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278,
        584, 584, 584, 556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944,
        667, 667, 611, 278, 278, 278, 469, 556, 333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500,
        278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    internal static double LarguraDoTexto(string texto, double tamanho, bool negrito)
    {
        double soma = 0;
        foreach (var ch in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            soma += ch is >= ' ' and <= '~' ? LargurasHelvetica[ch - ' '] : 556;
        }

        return soma * tamanho / 1000 * (negrito ? 1.06 : 1);
    }

    /// <summary>O texto em linhas que cabem em <paramref name="maximo"/>, quebrando nos espaços (a palavra maior que a linha é cortada).</summary>
    private static List<string> Quebrar(string texto, double tamanho, double maximo)
    {
        var linhas = new List<string>();
        var atual = string.Empty;
        foreach (var palavra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var tentativa = atual.Length == 0 ? palavra : $"{atual} {palavra}";
            if (LarguraDoTexto(tentativa, tamanho, false) <= maximo || atual.Length == 0)
            {
                atual = LarguraDoTexto(tentativa, tamanho, false) <= maximo ? tentativa : Cortar(tentativa, tamanho, false, maximo);
            }
            else
            {
                linhas.Add(atual);
                atual = LarguraDoTexto(palavra, tamanho, false) <= maximo ? palavra : Cortar(palavra, tamanho, false, maximo);
            }
        }

        if (atual.Length > 0) linhas.Add(atual);
        return linhas.Count == 0 ? [string.Empty] : linhas;
    }

    private static string Cortar(string texto, double tamanho, bool negrito, double maximo)
    {
        if (LarguraDoTexto(texto, tamanho, negrito) <= maximo) return texto;
        var t = texto;
        while (t.Length > 1 && LarguraDoTexto(t + "…", tamanho, negrito) > maximo) t = t[..^1];
        return t.TrimEnd() + "…";
    }

    /// <summary>Os comandos de uma página.</summary>
    private sealed class Conteudo
    {
        private readonly ArrayBufferWriter<byte> _s = new();

        public void Texto(double x, double y, double tamanho, bool negrito, string texto, bool branco = false)
        {
            Escrever($"BT /{(negrito ? "F2" : "F1")} {N(tamanho)} Tf {(branco ? "1 1 1" : "0.12 0.14 0.16")} rg {N(x)} {N(y)} Td (");
            var bytes = WinAnsi(texto);
            foreach (var b in bytes)
            {
                if (b is (byte)'(' or (byte)')' or (byte)'\\') _s.Write("\\"u8);
                _s.Write([b]);
            }

            Escrever(") Tj ET\n");
        }

        public void Fio(double x1, double y1, double x2, double y2, double espessura) =>
            Escrever($"0.78 0.8 0.82 RG {N(espessura)} w {N(x1)} {N(y1)} m {N(x2)} {N(y2)} l S\n");

        public void Retangulo(double x, double y, double w, double h, double cinza) => Escrever($"{N(cinza)} g {N(x)} {N(y)} {N(w)} {N(h)} re f\n");

        public void Imagem(string nome, double x, double y, double w, double h) => Escrever($"q {N(w)} 0 0 {N(h)} {N(x)} {N(y)} cm /{nome} Do Q\n");

        public byte[] Bytes() => _s.WrittenSpan.ToArray();

        private void Escrever(string s) => _s.Write(Encoding.ASCII.GetBytes(s));
    }

    internal static string N(double v) => v.ToString("0.##", Inv);

    /// <summary>WinAnsiEncoding: Latin-1 mais as aspas, travessões e reticências; o resto vira "?".</summary>
    internal static byte[] WinAnsi(string texto)
    {
        var saida = new List<byte>(texto.Length);
        foreach (var ch in texto.Normalize(NormalizationForm.FormC))
        {
            saida.Add(ch switch
            {
                '–' => 0x96, '—' => 0x97, '…' => 0x85, '“' => 0x93, '”' => 0x94, '‘' => 0x91, '’' => 0x92, '•' => 0x95, '€' => 0x80,
                _ when ch is >= ' ' and <= '~' => (byte)ch,
                _ when ch is >= ' ' and <= 'ÿ' => (byte)ch,
                _ => (byte)'?',
            });
        }

        return [.. saida];
    }

    /// <summary>O arquivo PDF: objetos, a tabela de posições e o fim.</summary>
    private sealed class EscritorDePdf
    {
        private readonly ArrayBufferWriter<byte> _s = new();
        private readonly List<long> _posicoes = [0, 0, 0, 0, 0];
        private readonly List<int> _paginas = [];
        private readonly Dictionary<string, int> _imagensDaPagina = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _fixas = new(StringComparer.Ordinal);

        public EscritorDePdf()
        {
            Escrever("%PDF-1.4\n%âãÏÓ\n");
            Objeto(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            Objeto(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        }

        /// <summary>Embute a imagem (o zlib do PNG) e devolve o nome dela nesta página.</summary>
        public string Imagem(int largura, int altura, bool cinza, byte[] zlib)
        {
            var n = Novo();
            var cores = cinza ? 1 : 3;
            Inicio(n);
            Escrever($"<< /Type /XObject /Subtype /Image /Width {largura} /Height {altura} /ColorSpace /{(cinza ? "DeviceGray" : "DeviceRGB")} /BitsPerComponent 8 "
                + $"/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors {cores} /BitsPerComponent 8 /Columns {largura} >> /Length {zlib.Length} >>\nstream\n");
            _s.Write(zlib.AsSpan());
            Escrever("\nendstream\nendobj\n");
            var nome = $"Im{n}";
            _imagensDaPagina[nome] = n;
            return nome;
        }

        /// <summary>Uma imagem embutida uma vez e usada em todas as páginas (o logo).</summary>
        public (string Nome, int Largura, int Altura) ImagemFixa(int largura, int altura, bool cinza, byte[] zlib)
        {
            var nome = Imagem(largura, altura, cinza, zlib);
            _fixas[nome] = _imagensDaPagina[nome];
            _imagensDaPagina.Remove(nome);
            return (nome, largura, altura);
        }

        public void Pagina(byte[] conteudo)
        {
            var c = Novo();
            Inicio(c);
            Escrever($"<< /Length {conteudo.Length} >>\nstream\n");
            _s.Write(conteudo.AsSpan());
            Escrever("\nendstream\nendobj\n");
            var p = Novo();
            var xobjetos = string.Join(' ', _imagensDaPagina.Concat(_fixas).Select(i => $"/{i.Key} {i.Value} 0 R"));
            Objeto(p, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(Largura)} {N(Altura)}] /Contents {c} 0 R "
                + $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> /XObject << {xobjetos} >> >> >>");
            _imagensDaPagina.Clear();
            _paginas.Add(p);
        }

        public byte[] Fechar()
        {
            Objeto(2, $"<< /Type /Pages /Kids [{string.Join(' ', _paginas.Select(p => $"{p} 0 R"))}] /Count {_paginas.Count} >>");
            Objeto(1, "<< /Type /Catalog /Pages 2 0 R >>");
            var xref = _s.WrittenCount;
            Escrever($"xref\n0 {_posicoes.Count}\n0000000000 65535 f \n");
            for (var i = 1; i < _posicoes.Count; i++)
            {
                Escrever($"{_posicoes[i]:D10} 00000 n \n");
            }

            Escrever($"trailer\n<< /Size {_posicoes.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return _s.WrittenSpan.ToArray();
        }

        private int Novo()
        {
            _posicoes.Add(0);
            return _posicoes.Count - 1;
        }

        private void Objeto(int n, string corpo)
        {
            Inicio(n);
            Escrever(corpo + "\nendobj\n");
        }

        private void Inicio(int n)
        {
            _posicoes[n] = _s.WrittenCount;
            Escrever($"{n} 0 obj\n");
        }

        private void Escrever(string s) => _s.Write(Encoding.Latin1.GetBytes(s));
    }
}
