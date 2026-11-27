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
