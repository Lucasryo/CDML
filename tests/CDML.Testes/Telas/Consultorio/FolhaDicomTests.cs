using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Web.Telas.Consultorio.Dicom;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>As imagens do exame DICOM em folhas A4 (rodada v84): uma folha por página, a grade do layout, o cabeçalho do paciente.</summary>
public sealed class FolhaDicomTests : ContextoDasTelas
{
    private static List<FolhaDicom.ImagemDaFolha> Imagens(int n) =>
        Enumerable.Range(1, n).Select(i => new FolhaDicom.ImagemDaFolha($"img/{i}.png", $"Série 2 · imagem {i}")).ToList();

    [Theory]
    [InlineData(1, 5, 5)]
    [InlineData(2, 5, 3)]
    [InlineData(4, 5, 2)]
    [InlineData(6, 5, 1)]
    [InlineData(9, 10, 2)]
    public void Divide_as_imagens_em_folhas_do_layout(int porFolha, int imagens, int folhas)
    {
        var paginas = FolhaDicom.Dividir(Imagens(imagens), porFolha);
        paginas.Should().HaveCount(folhas);
        paginas.Sum(p => p.Count).Should().Be(imagens);
        paginas.Should().OnlyContain(p => p.Count <= porFolha);
    }

    [Fact]
    public void Cada_folha_tem_o_timbre_o_paciente_o_exame_e_a_grade()
    {
        var dados = new List<CampoDaFicha>
        {
            new("nome", "Nome do paciente", "Helena Prado Nunes", false, null),
            new("cpf", "CPF", "000.000.001-91", false, null),
            new("endereco", "Endereço", null, true, "/pacientes/x"),
        };
        var f = RenderComponent<FolhaDicom>(p => p
            .Add(x => x.Paciente, "Helena Prado Nunes").Add(x => x.Dados, dados).Add(x => x.Descricao, "RM do joelho direito")
            .Add(x => x.Modalidade, "MR").Add(x => x.DataDoExame, new DateOnly(2026, 11, 20)).Add(x => x.Hoje, new DateOnly(2026, 11, 27))
            .Add(x => x.PorFolha, 4).Add(x => x.Paginas, FolhaDicom.Dividir(Imagens(6), 4)));

        var folhas = f.FindAll("[data-folha-dicom]");
        folhas.Should().HaveCount(2, "6 imagens, 4 por folha");
        folhas[0].QuerySelector("[data-folha-numero]")!.TextContent.Should().StartWith("Folha 1 de 2");
        folhas[0].QuerySelectorAll("figure").Should().HaveCount(4);
        folhas[1].QuerySelectorAll("figure").Should().HaveCount(2);
        folhas[0].QuerySelector("[data-cpf], [data-dado=cpf]")!.TextContent.Should().Be("000.000.001-91");
        folhas[0].QuerySelectorAll("[data-dado=endereco]").Should().BeEmpty("o que falta na ficha não sai na folha");
        folhas[0].QuerySelector("[data-exame]")!.TextContent.Should().Contain("RM do joelho direito").And.Contain("MR").And.Contain("20/11/2026");
        folhas[0].QuerySelector(".folha-dicom__grade")!.ClassList.Should().Contain("folha-dicom__grade--4");
    }

    [Fact]
    public void Na_previa_so_a_primeira_folha()
    {
        var f = RenderComponent<FolhaDicom>(p => p.Add(x => x.Paciente, "Ana").Add(x => x.PorFolha, 2)
            .Add(x => x.Paginas, FolhaDicom.Dividir(Imagens(5), 2)).Add(x => x.SoAPrimeira, true));
        f.FindAll("[data-folha-dicom]").Should().ContainSingle();
        f.Find("[data-folha-numero]").TextContent.Should().StartWith("Folha 1 de 3");
    }
}
