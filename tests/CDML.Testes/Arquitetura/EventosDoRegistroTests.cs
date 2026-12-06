using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Cada aviso do registro (log) tem o seu número de evento: dois avisos com o mesmo número viram um só no filtro de quem lê o
/// registro (o freio da borda e a consulta lenta no banco já dividiram o 8401).
/// </summary>
public partial class EventosDoRegistroTests
{
    private static readonly string[] Projetos = ["CDML.Dominio", "CDML.Aplicacao", "CDML.Infraestrutura", "CDML.Integracoes", "CDML.Web"];

    [GeneratedRegex(@"\[LoggerMessage\(\s*EventId\s*=\s*(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex Evento();

    [Fact]
    public void Cada_numero_de_evento_do_registro_e_usado_uma_vez_so()
    {
        var achados = Projetos
            .SelectMany(p => FontesDoRepositorio.Fontes(p, ".cs"))
            .SelectMany(f => Evento().Matches(FontesDoRepositorio.SemComentarios(File.ReadAllText(f.Completo))).Select(m => (Numero: m.Groups[1].Value, f.Relativo)))
            .ToList();

        achados.Should().NotBeEmpty();
        var repetidos = achados.GroupBy(a => a.Numero).Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(a => a.Relativo))}").ToList();
        repetidos.Should().BeEmpty("cada aviso do registro precisa de um número próprio: escolha um livre na mesma faixa");
    }
}
