using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão: a hora vem do relógio da clínica (<see cref="CDML.Aplicacao.Portas.IRelogio"/>). Nenhuma regra do Domínio
/// nem da Aplicação lê <c>DateTime.Now</c>, <c>DateTime.UtcNow</c>, <c>DateTime.Today</c> ou <c>DateTimeOffset.Now/UtcNow</c>: com o
/// relógio, o teste controla o tempo (prazo vencendo, virada de mês, fechamento) e o fuso é o da clínica, não o do servidor.
/// </summary>
public partial class RelogioDaClinicaTests
{
    /// <summary>"src/arquivo.cs" que ainda lê a hora do sistema, com o motivo. Hoje vazia; a lista só diminui.</summary>
    private static readonly Dictionary<string, string> Excecoes = new(StringComparer.Ordinal)
    {
    };

    [GeneratedRegex(@"\bDateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)\b")]
    private static partial Regex HoraDoSistema();

    [Theory]
    [InlineData("CDML.Dominio")]
    [InlineData("CDML.Aplicacao")]
    public void Nenhuma_regra_le_a_hora_do_sistema(string projeto)
    {
        var achados = new List<string>();
        foreach (var (relativo, completo) in FontesDoRepositorio.Fontes(projeto, ".cs"))
        {
            if (Excecoes.ContainsKey(relativo)) continue;
            var codigo = FontesDoRepositorio.SemComentarios(File.ReadAllText(completo));
            achados.AddRange(HoraDoSistema().Matches(codigo).Select(m => $"{relativo}:{FontesDoRepositorio.Linha(codigo, m.Index)} {m.Value}"));
        }

        achados.Should().BeEmpty(
            "a hora vem de IRelogio (Agora, Hoje), injetado no serviço; no Domínio, receba a data como parâmetro de quem chama. " +
            "Assim o teste controla o tempo e o fuso é o da clínica (Infraestrutura/RelogioDaClinica.cs). Se o uso for legítimo " +
            "(não é regra de negócio), ponha o arquivo em RelogioDaClinicaTests.Excecoes com o motivo");
    }

    [Fact]
    public void A_regra_pega_a_hora_do_sistema_e_ignora_o_comentario()
    {
        var codigo = FontesDoRepositorio.SemComentarios(
            "var a = DateTime.Now; // DateTime.UtcNow\nvar b = DateOnly.FromDateTime(DateTimeOffset.UtcNow.Date);\n/* DateTime.Today */ var c = relogio.Agora;");
        HoraDoSistema().Matches(codigo).Should().HaveCount(2);
    }
}
