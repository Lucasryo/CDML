using System.Buffers;
using System.Globalization;
using System.Text;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Dominio.Consultorio;

namespace CDML.Integracoes.Dicom;

/// <summary>
/// O PDF da folha do exame DICOM, gerado no servidor e sem biblioteca (v84): A4 em pé, timbre da clínica, os dados do paciente (o
/// cabeçalho dos documentos; o que falta na ficha não sai), a linha do exame, a grade de 1, 2, 4, 6 ou 9 imagens com a legenda e o pé
/// com a clínica e "Página X de Y". Fontes padrão do PDF (Helvetica, WinAnsi: o português sai com acento, sem embutir fonte); as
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
    private const double Margem = 40;
    private const double Rodape = 56;
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public byte[] Gerar(FolhaParaPdf folha)
    {
        ArgumentNullException.ThrowIfNull(folha);
        var pdf = new EscritorDePdf();
        (string Nome, int Largura, int Altura)? logo = _logo is { } lg ? pdf.ImagemFixa(lg.Largura, lg.Altura, false, lg.Zlib) : null;
        var paginas = folha.Paginas.Count == 0 ? [Array.Empty<ImagemParaPdf>()] : folha.Paginas;
        var (colunas, linhas) = RegrasDoExameDicom.Grade(folha.ImagensPorFolha);
        for (var p = 0; p < paginas.Count; p++)
        {
            var c = new Conteudo();
            var y = Altura - Margem;

            // Timbre, como a folha da tela (TimbreDaFolha): o logo (ou o nome da clínica) à esquerda; "Imagens do exame" e
            // "Folha n de N · data" à direita; a linha de contato embaixo e o fio.
            const double AlturaDoLogo = 30;
            var direita = Largura - Margem;
            var titulo = "Imagens do exame";
            c.Texto(direita - LarguraDoTexto(titulo, 13, true), y - 13, 13, true, titulo);
            var folhaN = $"Folha {p + 1} de {paginas.Count} · {folha.GeradoEm.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy", Inv)}";
            c.Texto(direita - LarguraDoTexto(folhaN, 8.5, false), y - 26, 8.5, false, folhaN);
            var larguraDoTitulo = Math.Max(LarguraDoTexto(titulo, 13, true), LarguraDoTexto(folhaN, 8.5, false));
            if (logo is { } l)
            {
                var w = Math.Min(AlturaDoLogo * l.Largura / l.Altura, Largura - 2 * Margem - larguraDoTitulo - 24);
                c.Imagem(l.Nome, Margem, y - AlturaDoLogo, w, w * l.Altura / l.Largura);
                y -= AlturaDoLogo + 4;
            }
            else
            {
                c.Texto(Margem, y - 14, 14, true, Cortar(folha.Clinica, 14, true, Largura - 2 * Margem - larguraDoTitulo - 24));
                y -= 30;
            }

            if (folha.LinhaDaClinica is { } linha)
            {
                c.Texto(Margem, y - 10, 8.5, false, Cortar(linha, 8.5, false, Largura - 2 * Margem));
                y -= 13;
            }

            y -= 6;
            c.Fio(Margem, y, Largura - Margem, y, 0.6);
            y -= 16;

            // O paciente (só o que a ficha tem): o nome na linha toda; o resto em duas colunas. O valor que não cabe na meia coluna
            // ganha a linha toda e quebra em mais linhas (nunca "…": é o documento do paciente).
            var campos = folha.DadosDoPaciente.Where(x => !x.Falta && !string.IsNullOrWhiteSpace(x.Valor)).ToList();
            var cheia = Largura - 2 * Margem;
            var meia = cheia / 2;
            var coluna = 0;
            for (var i = 0; i < campos.Count; i++)
            {
                var rotulo = campos[i].Rotulo + ":";
                var wr = LarguraDoTexto(rotulo, 8.5, true) + 4;
                var valor = campos[i].Valor!.Trim();
                var linhaToda = i == 0 || LarguraDoTexto(valor, 9, false) > meia - 8 - wr;
                if (linhaToda && coluna == 1)
                {
                    y -= 13; // fecha a linha de duas colunas pela metade
                    coluna = 0;
                }

                var x = Margem + (coluna * meia);
                c.Texto(x, y, 8.5, true, rotulo);
                var partes = Quebrar(valor, 9, (linhaToda ? cheia : meia - 8) - wr);
                for (var k = 0; k < partes.Count; k++)
                {
                    c.Texto(x + wr, y - (k * 12), 9, false, partes[k]);
                }

                if (linhaToda)
                {
                    y -= 13 + ((partes.Count - 1) * 12);
                }
                else if (coluna == 1 || i == campos.Count - 1)
                {
                    y -= 13;
                    coluna = 0;
                }
                else
                {
                    coluna = 1;
                }
            }

            // O exame.
            y -= 4;
            var exame = string.Join(" · ", new[]
            {
                folha.Descricao, string.IsNullOrWhiteSpace(folha.Modalidade) ? null : folha.Modalidade,
                folha.DataDoExame?.ToString("dd/MM/yyyy", Inv),
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            c.Texto(Margem, y, 11, true, Cortar(exame, 11, true, Largura - 2 * Margem));
            y -= 10;
            c.Fio(Margem, y, Largura - Margem, y, 0.4);
            y -= 10;

            // A grade das imagens.
            var topo = y;
            var baixo = Margem + Rodape;
            var celulaL = (Largura - 2 * Margem) / colunas;
            var celulaA = (topo - baixo) / linhas;
            var imagens = paginas[p];
            for (var k = 0; k < imagens.Count; k++)
            {
                var (larg, alt, cinza, zlib) = PngSimples.Ler(imagens[k].Png);
                var nome = pdf.Imagem(larg, alt, cinza, zlib);
                var cx = Margem + (k % colunas) * celulaL;
                var cyTopo = topo - (k / colunas) * celulaA;
                var areaL = celulaL - 8;
                var areaA = celulaA - 20;
                var escala = Math.Min(areaL / larg, areaA / alt);
                var w = larg * escala;
                var h = alt * escala;
                var ix = cx + (celulaL - w) / 2;
                var iy = cyTopo - 4 - h;
                c.Imagem(nome, ix, iy, w, h);
                var legenda = Cortar(imagens[k].Legenda, 8, false, celulaL - 8);
                c.Texto(cx + (celulaL - LarguraDoTexto(legenda, 8, false)) / 2, iy - 11, 8, false, legenda);
            }

            // O pé: a clínica e "Página X de Y".
            c.Fio(Margem, Margem + 26, Largura - Margem, Margem + 26, 0.4);
            var pagina = $"Página {p + 1} de {paginas.Count}";
            var wp = LarguraDoTexto(pagina, 8, false);
            c.Texto(Largura - Margem - wp, Margem + 12, 8, false, pagina);
            if (folha.Rodape is { } rodape)
            {
                c.Texto(Margem, Margem + 12, 7.5, false, Cortar(rodape, 7.5, false, Largura - 2 * Margem - wp - 16));
            }

            c.Texto(Margem, Margem, 7, false, $"Gerado em {folha.GeradoEm.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy 'às' HH:mm", Br)}");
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

        public void Texto(double x, double y, double tamanho, bool negrito, string texto)
        {
            Escrever($"BT /{(negrito ? "F2" : "F1")} {N(tamanho)} Tf 0.12 0.14 0.16 rg {N(x)} {N(y)} Td (");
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
