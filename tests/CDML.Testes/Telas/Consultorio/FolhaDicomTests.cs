using Bunit;
using CDML.Web.Telas.Consultorio.Dicom;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// As imagens do exame DICOM num arquivo só (dono, 28/11/2026): uma página por série, a grade densa automática (2×2, 3×3, 4×5) ou a
/// escolhida, e o cabeçalho compacto em toda página.
/// </summary>
public sealed class FolhaDicomTests : ContextoDasTelas
{
    private static IEnumerable<FolhaDicom.ImagemDaSerie> Serie(int numero, int n) =>
        Enumerable.Range(1, n).Select(i => new FolhaDicom.ImagemDaSerie($"s{numero}", $"Série {numero}", new FolhaDicom.ImagemDaFolha($"img/{numero}/{i}.png", $"S{numero} · {i}")));

    private static List<FolhaDicom.ImagemDaSerie> Series(params IEnumerable<FolhaDicom.ImagemDaSerie>[] series) => series.SelectMany(x => x).ToList();

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(3, 2, 2)]
    [InlineData(4, 2, 2)]
    [InlineData(5, 3, 3)]
    [InlineData(9, 3, 3)]
    [InlineData(10, 4, 5)]
    [InlineData(400, 4, 5)]
    public void A_grade_automatica_vai_pela_quantidade_da_serie(int naSerie, int colunas, int linhas) =>
        CDML.Dominio.Consultorio.RegrasDoExameDicom.GradeAutomatica(naSerie).Should().Be((colunas, linhas));

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 1, 2)]
    [InlineData(4, 2, 2)]
    [InlineData(6, 2, 3)]
    [InlineData(9, 3, 3)]
    [InlineData(20, 4, 5)]
    public void A_grade_escolhida_vale_para_toda_serie(int porFolha, int colunas, int linhas) =>
        FolhaDicom.Montar(Series(Serie(1, 50)), porFolha)[0].Should().Match<FolhaDicom.PaginaDaFolha>(p => p.Colunas == colunas && p.Linhas == linhas);

    [Fact]
    public void Uma_pagina_por_serie_e_a_serie_longa_continua_na_seguinte()
    {
        // 40 imagens em 3 séries (o teste do Chefe): 4 (2×2), 9 (3×3) e 27 (4×5, duas folhas) = 4 folhas, um arquivo.
        var paginas = FolhaDicom.Montar(Series(Serie(1, 4), Serie(2, 9), Serie(3, 27)), 0);
        paginas.Select(p => (p.Colunas, p.Linhas, p.Imagens.Count)).Should().Equal((2, 2, 4), (3, 3, 9), (4, 5, 20), (4, 5, 7));
        paginas[0].Serie.Should().Be("Série 1");
        paginas[2].Serie.Should().StartWith("Série 3").And.NotBe(paginas[3].Serie, "a continuação diz a parte (1/2, 2/2)");
    }

    [Fact]
    public void O_exame_de_400_imagens_da_20_folhas_e_nao_400()
    {
        FolhaDicom.Montar(Series(Serie(1, 400)), 0).Should().HaveCount(20);
        FolhaDicom.Montar(Series(Serie(1, 200), Serie(2, 200)), 0).Should().HaveCount(20, "cada série começa numa folha, 10 + 10");
    }

    [Fact]
    public void Cada_folha_tem_o_cabecalho_compacto_a_serie_e_a_grade()
    {
        var f = RenderComponent<FolhaDicom>(p => p
            .Add(x => x.Paciente, "Helena Prado Nunes").Add(x => x.Nascimento, "14/03/1985").Add(x => x.Descricao, "RM do joelho direito")
            .Add(x => x.Modalidade, "MR").Add(x => x.DataDoExame, new DateOnly(2026, 11, 20)).Add(x => x.NumeroDoExame, "FIC-0042")
            .Add(x => x.Paginas, FolhaDicom.Montar(Series(Serie(1, 3), Serie(2, 12)), 0)));

        var folhas = f.FindAll("[data-folha-dicom]");
        folhas.Should().HaveCount(2);
        folhas[0].QuerySelector("[data-folha-numero]")!.TextContent.Should().Be("Folha 1 de 2");
        folhas[0].QuerySelector("[data-serie]")!.TextContent.Should().Be("Série 1");
        folhas[0].QuerySelector("[data-paciente]")!.TextContent.Should().Be("Helena Prado Nunes · nasc. 14/03/1985");
        folhas[0].QuerySelector("[data-exame]")!.TextContent.Should().Be("RM do joelho direito · MR");
        folhas[0].QuerySelector("[data-data-do-exame]")!.TextContent.Should().Be("20/11/2026");
        folhas[0].QuerySelector("[data-numero-do-exame]")!.TextContent.Should().Be("FIC-0042");
        folhas[0].QuerySelectorAll("figure").Should().HaveCount(3);
        folhas[0].QuerySelector(".folha-dicom__grade")!.ClassList.Should().Contain("folha-dicom__grade--2x2");
        folhas[1].QuerySelector(".folha-dicom__grade")!.ClassList.Should().Contain("folha-dicom__grade--4x5");
        folhas[1].QuerySelector("figcaption")!.TextContent.Should().Be("S2 · 1", "o rótulo pequeno do canto, sem legenda grande embaixo");
        f.FindAll(".timbre, dl.dados").Should().BeEmpty("o cabeçalho é compacto: sem o timbre nem a lista de dados dos documentos");
    }

    [Fact]
    public void Sem_numero_do_exame_a_linha_some()
    {
        var f = RenderComponent<FolhaDicom>(p => p.Add(x => x.Paciente, "Ana").Add(x => x.Paginas, FolhaDicom.Montar(Series(Serie(1, 2)), 0)));
        f.FindAll("[data-numero-do-exame]").Should().BeEmpty();
        f.Find("[data-paciente]").TextContent.Should().Be("Ana");
    }

    [Fact]
    public void Na_previa_so_a_primeira_folha()
    {
        var f = RenderComponent<FolhaDicom>(p => p.Add(x => x.Paciente, "Ana")
            .Add(x => x.Paginas, FolhaDicom.Montar(Series(Serie(1, 5), Serie(2, 2)), 2)).Add(x => x.SoAPrimeira, true));
        f.FindAll("[data-folha-dicom]").Should().ContainSingle();
        f.Find("[data-folha-numero]").TextContent.Should().Be("Folha 1 de 4");
    }
}
