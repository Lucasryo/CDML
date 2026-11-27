using System.Globalization;
using System.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>
/// PDFs FICTÍCIOS de nota (rodada v86), gerados no teste com o PdfPig: o DANFSe nacional (rótulo em cima do valor, em colunas), o DANFE
/// (rótulo e valor na mesma caixa, "Nº", chave em grupos), um escaneado (só desenho, sem texto) e um corrompido. Nenhum dado real.
/// </summary>
internal static class PdfsDeExemplo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>CNPJ 00.000.000/0000-00 ou CPF 000.000.000-00, sem conferir o dígito (a prova negativa usa um errado).</summary>
    public static string Formatado(string d) => d.Length == 14
        ? $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}"
        : $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}";

    /// <summary>A fonte padrão do PDF (Helvetica) não tem as letras acentuadas: o texto vai sem acento (o leitor ignora acento).</summary>
    public static string SemAcento(string s) => new([.. s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);

    private static string Dinheiro(decimal v) => v.ToString("#,##0.00", PtBr);

    /// <summary>Uma página com textos em posições (x, y a partir de baixo, tamanho).</summary>
    public static byte[] Pagina(params (double X, double Y, string Texto, double Tamanho)[] textos)
    {
        using var builder = new PdfDocumentBuilder();
        var fonte = builder.AddStandard14Font(Standard14Font.Helvetica);
        var pagina = builder.AddPage(PageSize.A4);
        foreach (var (x, y, texto, tamanho) in textos)
        {
            pagina.AddText(SemAcento(texto), tamanho, new PdfPoint(x, y), fonte);
        }

        return builder.Build();
    }

    /// <summary>O DANFSe do padrão nacional: cada rótulo em cima do seu valor, em colunas.</summary>
    public static byte[] DANFSe(string prestador, string prestadorNome, string tomador, string tomadorNome, int numero, decimal bruto, decimal liquido,
        string emissao = "12/11/2026 09:00:00", bool comChave = true) => Pagina(
        (40, 805, "DANFSe v1.0", 12), (200, 805, "Documento Auxiliar da NFS-e", 10),
        (40, 780, "Chave de Acesso da NFS-e", 7), (40, 768, comChave ? NotasDeExemplo.ChaveNFSe(prestador, numero) : "—", 9),
        (40, 748, "Número da NFS-e", 7), (200, 748, "Competência da NFS-e", 7), (360, 748, "Data e Hora da emissão da NFS-e", 7),
        (40, 736, numero.ToString(CultureInfo.InvariantCulture), 9), (200, 736, "11/2026", 9), (360, 736, emissao, 9),
        (40, 710, "EMITENTE DA NFS-e", 9),
        (40, 698, "CNPJ / CPF / NIF", 7), (200, 698, "Inscrição Municipal", 7), (360, 698, "Telefone", 7),
        (40, 686, Formatado(prestador), 9), (200, 686, "12345", 9), (360, 686, "(21) 0000-0000", 9),
        (40, 670, "Nome / Nome Empresarial", 7), (360, 670, "E-mail", 7),
        (40, 658, prestadorNome, 9), (360, 658, "contato@exemplo.invalid", 9),
        (40, 630, "TOMADOR DO SERVIÇO", 9),
        (40, 618, "CNPJ / CPF / NIF", 7), (200, 618, "Nome / Nome Empresarial", 7),
        (40, 606, Formatado(tomador), 9), (200, 606, tomadorNome, 9),
        (40, 580, "SERVIÇO PRESTADO", 9), (40, 568, "Serviço de exemplo para teste, sem dado real.", 8),
        (40, 540, "VALOR TOTAL DA NFS-E", 9),
        (40, 528, "Valor do Serviço", 7), (200, 528, "Desconto Incondicionado", 7), (360, 528, "Valor Líquido da NFS-e", 7),
        (40, 516, $"R$ {Dinheiro(bruto)}", 9), (200, 516, "R$ 0,00", 9), (360, 516, $"R$ {Dinheiro(liquido)}", 9));

    /// <summary>O DANFE: emitente sem rótulo de nome, "Nº 000.000.123", chave em grupos de 4, rótulo e valor na mesma caixa.</summary>
    public static byte[] DANFE(string emitente, string emitenteNome, string destinatario, int numero, decimal total, string? vencimento = "10/12/2026",
        bool comChave = true, string? chave = null)
    {
        var k = chave ?? NotasDeExemplo.ChaveNFeValida(emitente, numero);
        var grupos = string.Join(' ', Enumerable.Range(0, (k.Length + 3) / 4).Select(i => k.Substring(i * 4, Math.Min(4, k.Length - (i * 4)))));
        var n = numero.ToString("000,000,000", CultureInfo.InvariantCulture).Replace(',', '.');
        var textos = new List<(double, double, string, double)>
        {
            (40, 805, "DANFE", 14), (120, 805, "Documento Auxiliar da Nota Fiscal Eletrônica", 8),
            (40, 785, "IDENTIFICAÇÃO DO EMITENTE", 7),
            (40, 772, emitenteNome, 10), (330, 772, $"Nº {n}", 9), (450, 772, "SÉRIE 1", 9),
            (40, 716, $"CNPJ: {Formatado(emitente)}", 8), (330, 716, "DATA DA EMISSÃO: 10/11/2026", 8),
            (40, 690, "DESTINATÁRIO / REMETENTE", 8),
            (40, 678, "NOME / RAZÃO SOCIAL: Clínica Exemplo", 8), (330, 678, $"CNPJ / CPF: {Formatado(destinatario)}", 8),
            (40, 610, "CÁLCULO DO IMPOSTO", 8),
            (40, 598, "VALOR TOTAL DOS PRODUTOS", 7), (330, 598, "VALOR TOTAL DA NOTA", 7),
            (40, 586, Dinheiro(total), 9), (330, 586, Dinheiro(total), 9),
        };
        if (comChave)
        {
            textos.Add((330, 750, "CHAVE DE ACESSO", 7));
            textos.Add((330, 738, grupos, 8));
        }

        if (vencimento is not null)
        {
            textos.Add((40, 650, "FATURA / DUPLICATA", 8));
            textos.Add((40, 638, "001", 8));
            textos.Add((120, 638, $"Venc. {vencimento}", 8));
            textos.Add((260, 638, Dinheiro(total), 8));
        }

        return Pagina([.. textos]);
    }

    /// <summary>O "escaneado": uma página só com desenho (a imagem da nota), nenhum texto.</summary>
    public static byte[] Escaneado()
    {
        using var builder = new PdfDocumentBuilder();
        var pagina = builder.AddPage(PageSize.A4);
        pagina.DrawRectangle(new PdfPoint(40, 400), 500, 400, 2);
        pagina.DrawRectangle(new PdfPoint(60, 700), 200, 40, 1);
        return builder.Build();
    }

    /// <summary>Começa como PDF e depois é lixo (download cortado): o leitor não pode cair.</summary>
    public static byte[] Corrompido()
    {
        var lixo = new byte[4096];
        new Random(86).NextBytes(lixo);
        return [.. "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >>\n"u8.ToArray(), .. lixo];
    }
}
