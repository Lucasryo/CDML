using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// v115, revisão do PR #24: a leitura sem comentários não pode esconder código das regras. No markup do Razor, <c>//</c> é texto
/// (um endereço, "a // b"): lido como comentário, engolia o resto da linha e um <c>Task.WhenAll</c> ou um nome de operadora ali
/// passava. No <c>@code</c>, <c>//</c> continua comentário. Prova negativa (feita): sem o modo Razor, o primeiro teste cai.
/// </summary>
public class FontesDoRepositorioTests
{
    [Fact]
    public void No_markup_do_razor_barra_barra_e_texto_e_o_resto_da_linha_fica_a_vista()
    {
        const string Razor =
            "<a href=https://exemplo.invalid/ajuda>ajuda</a> @(Task.WhenAll(a, b))\n" +
            "<p>de // para @DateTime.Now</p>\n" +
            "@code {\n" +
            "    // Task.WhenAll no comentário não conta\n" +
            "    private int x = 1; // DateTime.Now também não\n" +
            "}\n";

        var codigo = FontesDoRepositorio.SemComentarios(Razor, razor: true);
        codigo.Should().Contain("Task.WhenAll(a, b)").And.Contain("@DateTime.Now</p>");
        codigo.Should().NotContain("no comentário").And.NotContain("também não");
        codigo.Split('\n').Should().HaveCount(Razor.Split('\n').Length, "o número da linha do achado continua certo");
    }

    [Fact]
    public void No_csharp_barra_barra_continua_comentario()
    {
        FontesDoRepositorio.SemComentarios("var a = 1; // Task.WhenAll\nvar u = \"https://exemplo.invalid\";")
            .Should().NotContain("WhenAll").And.Contain("https://exemplo.invalid");
    }

    [Fact]
    public void O_arquivo_razor_e_lido_no_modo_razor()
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"cdml-fontes-{Guid.NewGuid():N}.razor");
        try
        {
            File.WriteAllText(arquivo, "<p>de // para @DateTime.Now</p>\n");
            FontesDoRepositorio.SemComentariosDe(arquivo).Should().Contain("@DateTime.Now");
        }
        finally
        {
            File.Delete(arquivo);
        }
    }
}
