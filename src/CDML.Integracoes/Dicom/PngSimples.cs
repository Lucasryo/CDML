using System.Buffers.Binary;
using System.IO.Compression;

namespace CDML.Integracoes.Dicom;

/// <summary>
/// Um PNG mínimo, sem biblioteca (v84: nada de licença comercial nem nativo a mais): 8 bits, cinza (tipo 0) ou RGB (tipo 2), sem
/// entrelaçamento, filtro 0 em toda linha, um IDAT com zlib. A leitura de volta (<see cref="Ler"/>) só aceita os PNG daqui — é o que
/// o PDF embute direto (o mesmo zlib com Predictor 15).
/// </summary>
public static class PngSimples
{
    private static readonly byte[] Assinatura = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] TabelaCrc = CriarTabela();

    /// <summary><paramref name="pixels"/>: linha a linha, 1 byte por pixel (cinza) ou 3 (RGB).</summary>
    public static byte[] Gravar(int largura, int altura, bool cinza, ReadOnlySpan<byte> pixels)
    {
        var canais = cinza ? 1 : 3;
        if (largura <= 0 || altura <= 0 || pixels.Length != largura * altura * canais)
        {
            throw new ArgumentException("Tamanho dos pixels não confere com a imagem.", nameof(pixels));
        }

        using var dados = new MemoryStream();
        using (var z = new ZLibStream(dados, CompressionLevel.Optimal, leaveOpen: true))
        {
            var linha = largura * canais;
            for (var y = 0; y < altura; y++)
            {
                z.WriteByte(0);
                z.Write(pixels.Slice(y * linha, linha));
            }
        }

        using var png = new MemoryStream();
        png.Write(Assinatura);
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, largura);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], altura);
        ihdr[8] = 8;
        ihdr[9] = (byte)(cinza ? 0 : 2);
        ihdr[10] = ihdr[11] = ihdr[12] = 0;
        Pedaco(png, "IHDR", ihdr);
        Pedaco(png, "IDAT", dados.GetBuffer().AsSpan(0, (int)dados.Length));
        Pedaco(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A imagem de um PNG gravado aqui: tamanho, se é cinza e o zlib dos dados (IDAT juntos), para o PDF.</summary>
    public static (int Largura, int Altura, bool Cinza, byte[] Zlib) Ler(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Assinatura))
        {
            throw new ArgumentException("Não é um PNG.", nameof(png));
        }

        int largura = 0, altura = 0;
        var cinza = false;
        using var idat = new MemoryStream();
        var pos = 8;
        while (pos + 8 <= png.Length)
        {
            var tamanho = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            var tipo = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var corpo = png.AsSpan(pos + 8, tamanho);
            if (tipo == "IHDR")
            {
                largura = BinaryPrimitives.ReadInt32BigEndian(corpo);
                altura = BinaryPrimitives.ReadInt32BigEndian(corpo[4..]);
                if (corpo[8] != 8 || corpo[9] is not (0 or 2) || corpo[12] != 0)
                {
                    throw new ArgumentException("PNG fora do formato do sistema (8 bits, cinza ou RGB, sem entrelaçar).", nameof(png));
                }

                cinza = corpo[9] == 0;
            }
            else if (tipo == "IDAT")
            {
                idat.Write(corpo);
            }

            pos += 12 + tamanho;
        }

        return (largura, altura, cinza, idat.ToArray());
    }

    /// <summary>
    /// Lê um PNG qualquer de 8 bits (cinza, RGB, com ou sem transparência; não entrelaçado) para RGB sobre fundo branco: o logo da
    /// clínica (RGBA) entra na folha em PDF.
    /// </summary>
    /// <summary>Os pixels de um PNG de 8 bits (cinza, RGB, com ou sem transparência; não entrelaçado), já sem os filtros.</summary>
    private static (int Largura, int Altura, int Canais, byte[] Pixels) Decodificar(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Assinatura))
        {
            throw new ArgumentException("Não é um PNG.", nameof(png));
        }

        int largura = 0, altura = 0, tipo = 0;
        using var idat = new MemoryStream();
        var pos = 8;
        while (pos + 8 <= png.Length)
        {
            var tamanho = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            var nome = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var corpo = png.AsSpan(pos + 8, tamanho);
            if (nome == "IHDR")
            {
                largura = BinaryPrimitives.ReadInt32BigEndian(corpo);
                altura = BinaryPrimitives.ReadInt32BigEndian(corpo[4..]);
                tipo = corpo[9];
                if (corpo[8] != 8 || tipo is not (0 or 2 or 4 or 6) || corpo[12] != 0)
                {
                    throw new ArgumentException("PNG não suportado (só 8 bits, sem paleta, sem entrelaçar).", nameof(png));
                }
            }
            else if (nome == "IDAT")
            {
                idat.Write(corpo);
            }

            pos += 12 + tamanho;
        }

        var canais = tipo switch { 0 => 1, 2 => 3, 4 => 2, _ => 4 };
        var linha = largura * canais;
        var bruto = new byte[(linha + 1) * altura];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            var lidos = 0;
            int n;
            while (lidos < bruto.Length && (n = z.Read(bruto, lidos, bruto.Length - lidos)) > 0) lidos += n;
        }

        var pixels = new byte[linha * altura];
        for (var y = 0; y < altura; y++)
        {
            var filtro = bruto[y * (linha + 1)];
            for (var x = 0; x < linha; x++)
            {
                var v = bruto[(y * (linha + 1)) + 1 + x];
                int a = x >= canais ? pixels[(y * linha) + x - canais] : 0;
                int b = y > 0 ? pixels[((y - 1) * linha) + x] : 0;
                int c = x >= canais && y > 0 ? pixels[((y - 1) * linha) + x - canais] : 0;
                pixels[(y * linha) + x] = (byte)(filtro switch
                {
                    1 => v + a,
                    2 => v + b,
                    3 => v + ((a + b) / 2),
                    4 => v + Paeth(a, b, c),
                    _ => v,
                });
            }
        }

        return (largura, altura, canais, pixels);
    }

    public static (int Largura, int Altura, byte[] Rgb) LerParaRgb(byte[] png)
    {
        var (largura, altura, canais, pixels) = Decodificar(png);
        var rgb = new byte[largura * altura * 3];
        for (var i = 0; i < largura * altura; i++)
        {
            int r, g, bl, alfa;
            switch (canais)
            {
                case 1: r = g = bl = pixels[i]; alfa = 255; break;
                case 2: r = g = bl = pixels[2 * i]; alfa = pixels[(2 * i) + 1]; break;
                case 3: r = pixels[3 * i]; g = pixels[(3 * i) + 1]; bl = pixels[(3 * i) + 2]; alfa = 255; break;
                default: r = pixels[4 * i]; g = pixels[(4 * i) + 1]; bl = pixels[(4 * i) + 2]; alfa = pixels[(4 * i) + 3]; break;
            }

            // Sobre o branco do papel.
            rgb[3 * i] = (byte)(((r * alfa) + (255 * (255 - alfa))) / 255);
            rgb[(3 * i) + 1] = (byte)(((g * alfa) + (255 * (255 - alfa))) / 255);
            rgb[(3 * i) + 2] = (byte)(((bl * alfa) + (255 * (255 - alfa))) / 255);
        }

        return (largura, altura, rgb);
    }

    /// <summary>
    /// O PNG com o lado maior até <paramref name="ladoMaximo"/> (média de cada caixa de pixels), no mesmo formato: cinza fica cinza, RGB
    /// fica RGB. Menor que isso, volta o mesmo. Para o PDF não carregar 1024 px numa célula de 4×5.
    /// </summary>
    public static byte[] Reduzir(byte[] png, int ladoMaximo)
    {
        var (l, a, canais, pixels) = Decodificar(png);
        if (Math.Max(l, a) <= ladoMaximo || canais is 2 or 4)
        {
            return png;
        }

        var escala = ladoMaximo / (double)Math.Max(l, a);
        var nl = Math.Max(1, (int)Math.Round(l * escala));
        var na = Math.Max(1, (int)Math.Round(a * escala));
        var saida = new byte[nl * na * canais];
        for (var y = 0; y < na; y++)
        {
            var y0 = (int)((long)y * a / na);
            var y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * a / na));
            for (var x = 0; x < nl; x++)
            {
                var x0 = (int)((long)x * l / nl);
                var x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * l / nl));
                for (var k = 0; k < canais; k++)
                {
                    long soma = 0;
                    for (var yy = y0; yy < y1; yy++)
                    {
                        for (var xx = x0; xx < x1; xx++) soma += pixels[(((yy * l) + xx) * canais) + k];
                    }

                    saida[(((y * nl) + x) * canais) + k] = (byte)(soma / ((y1 - y0) * (x1 - x0)));
                }
            }
        }

        return Gravar(nl, na, canais == 1, saida);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void Pedaco(Stream s, string tipo, ReadOnlySpan<byte> dados)
    {
        Span<byte> cabeca = stackalloc byte[8];
        BinaryPrimitives.WriteInt32BigEndian(cabeca, dados.Length);
        System.Text.Encoding.ASCII.GetBytes(tipo, cabeca[4..]);
        s.Write(cabeca);
        s.Write(dados);
        var crc = Crc(Crc(0xFFFFFFFFu, cabeca[4..]), dados) ^ 0xFFFFFFFFu;
        Span<byte> fim = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(fim, crc);
        s.Write(fim);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> dados)
    {
        foreach (var b in dados)
        {
            crc = TabelaCrc[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] CriarTabela()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            t[n] = c;
        }

        return t;
    }
}
