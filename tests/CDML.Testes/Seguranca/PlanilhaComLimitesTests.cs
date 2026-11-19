using System.IO.Compression;
using System.Text;
using CDML.Integracoes.Extrato;
using FluentAssertions;

namespace CDML.Testes.Seguranca;

/// <summary>
/// Auditoria de segurança, ponta 2: o .xlsx é um ZIP, e um arquivo com nome .csv que começa com "PK" vai para o leitor do Excel.
/// Medido no sandbox local com arquivo fictício: 600 KB viraram 1 milhão de linhas, 3,4 s e 234 MB de memória presos. Agora a
/// leitura inteira recusa o que passa de 50.000 linhas, de 200 colunas ou de 100 MB descompactados; a prévia lê só o começo.
/// </summary>
public class PlanilhaComLimitesTests
{
    private static byte[] Xlsx(int linhas, int colunas, int espacosNoFim = 0)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Entrada(string nome, string texto)
            {
                using var s = new StreamWriter(zip.CreateEntry(nome, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                s.Write(texto);
            }

            Entrada("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
            Entrada("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Entrada("xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Extrato\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Entrada("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            using var folha = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
            folha.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            var linha = "<row>" + string.Concat(Enumerable.Repeat("<c t=\"inlineStr\"><is><t>PIX FICTICIO</t></is></c>", colunas)) + "</row>";
            for (var i = 0; i < linhas; i++) folha.Write(linha);
            folha.Write("</sheetData></worksheet>");
            var espacos = new string(' ', 1024 * 1024);
            for (var i = 0; i < espacosNoFim; i++) folha.Write(espacos);
        }

        return memoria.ToArray();
    }

    [Fact]
    public void Extrato_normal_em_xlsx_com_nome_de_csv_continua_abrindo()
    {
        var t = LeitorDePlanilha.Abrir(Xlsx(300, 3), "extrato.csv");

        t.Erro.Should().BeNull();
        t.Linhas.Should().HaveCount(300);
    }

    [Fact]
    public void Leitura_inteira_recusa_mais_de_50_mil_linhas_e_a_previa_le_so_o_comeco()
    {
        var bytes = Xlsx(LeitorDePlanilha.LinhasMaximas + 1, 1);

        LeitorDePlanilha.Abrir(bytes, "extrato.csv").Erro.Should().Be(LeitorDePlanilha.FraseDeLinhasDemais);
        var previa = LeitorDePlanilha.Abrir(bytes, "extrato.csv", maximoDeLinhas: 200);
        previa.Erro.Should().BeNull();
        previa.Linhas.Should().HaveCount(200);
        LeitorDePlanilha.Abrir(Xlsx(LeitorDePlanilha.LinhasMaximas, 1), "extrato.xlsx").Linhas.Should().HaveCount(LeitorDePlanilha.LinhasMaximas, "no limite ainda entra");
    }

    [Fact]
    public void Recusa_planilha_com_colunas_demais()
    {
        LeitorDePlanilha.Abrir(Xlsx(5, LeitorDePlanilha.ColunasMaximas + 1), "extrato.csv").Erro.Should().Be(LeitorDePlanilha.FraseDeColunasDemais);
    }

    [Fact]
    public void Recusa_antes_de_abrir_o_xlsx_que_descompacta_mais_de_100_mb()
    {
        var bytes = Xlsx(3, 3, espacosNoFim: 101);

        bytes.Length.Should().BeLessThan(2 * 1024 * 1024, "o arquivo é pequeno: o tamanho está no que ele descompacta");
        LeitorDePlanilha.Abrir(bytes, "extrato.csv").Erro.Should().Be(LeitorDePlanilha.FraseDeDescompactadoDemais);
    }

    [Fact]
    public void Csv_de_texto_tambem_recusa_mais_de_50_mil_linhas()
    {
        var csv = Encoding.UTF8.GetBytes("data;descricao;valor\n" + string.Concat(Enumerable.Repeat("01/11/2026;PIX FICTICIO;10,00\n", LeitorDePlanilha.LinhasMaximas)));

        LeitorDePlanilha.Abrir(csv, "extrato.csv").Erro.Should().Be(LeitorDePlanilha.FraseDeLinhasDemais);
        LeitorDePlanilha.Abrir(csv, "extrato.csv", maximoDeLinhas: 200).Linhas.Should().HaveCount(200);
    }
}
