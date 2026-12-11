using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão (v119, defeito da produção de 10/12/2026: o cursor do laudo pulava para o fim do texto). Um campo escrito à
/// mão com <c>value="@x"</c> + <c>@oninput</c> é regravado pelo servidor a cada tecla com o valor que ele processou; com a rede
/// lenta esse valor chega velho, o navegador põe o cursor no fim e as letras digitadas nesse meio tempo vão para lá. Só o
/// <c>@bind</c> (ou <c>@bind:get</c>/<c>@bind:set</c> com <c>@bind:event="oninput"</c>) faz o servidor saber o que o navegador já
/// tem. Por isso, nas telas interativas: nenhum <c>@oninput</c> em campo, e todo texto longo é o <c>AreaDeTexto</c> do Design.
/// O Portal fica de fora: é página de servidor (formulário com <c>name</c>), sem circuito e sem esse eco.
/// </summary>
public partial class CampoQueOServidorNaoRegravaTests
{
    [GeneratedRegex(@"@oninput\b")]
    private static partial Regex OnInput();

    [GeneratedRegex(@"<textarea\b")]
    private static partial Regex AreaCrua();

    private static IEnumerable<(string Relativo, string Codigo)> TelasInterativas() =>
        FontesDoRepositorio.Fontes("CDML.Web", ".razor")
            .Where(f => !f.Relativo.StartsWith("src/CDML.Web/Portal/", StringComparison.Ordinal))
            .Select(f => (f.Relativo, FontesDoRepositorio.SemComentarios(File.ReadAllText(f.Completo), razor: true)));

    [Fact]
    public void Nenhum_campo_usa_oninput_a_mao()
    {
        var achados = TelasInterativas()
            .SelectMany(t => OnInput().Matches(t.Codigo).Select(m => $"{t.Relativo}:{FontesDoRepositorio.Linha(t.Codigo, m.Index)}"))
            .ToList();

        achados.Should().BeEmpty(
            "value=\"@x\" + @oninput deixa o servidor regravar o campo com um valor velho enquanto a pessoa digita (o cursor pula " +
            "para o fim). Texto longo: <AreaDeTexto @bind-Valor=\"_x\" .../>. Campo de uma linha: CampoTexto, ou " +
            "@bind:get=\"_x\" @bind:set=\"MudarAsync\" @bind:event=\"oninput\"");
    }

    [Fact]
    public void Todo_texto_longo_e_o_AreaDeTexto()
    {
        var achados = TelasInterativas()
            .Where(t => t.Relativo != "src/CDML.Web/Design/Escrita/AreaDeTexto.razor")
            .SelectMany(t => AreaCrua().Matches(t.Codigo).Select(m => $"{t.Relativo}:{FontesDoRepositorio.Linha(t.Codigo, m.Index)}"))
            .ToList();

        achados.Should().BeEmpty(
            "o campo de texto longo existe uma vez (Design/Escrita/AreaDeTexto.razor), com a guarda contra o eco do servidor: use " +
            "<AreaDeTexto class=\"entrada\" id=\"...\" @bind-Valor=\"_x\" rows=\"6\" />");
    }
}
