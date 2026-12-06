using System.Text.RegularExpressions;
using CDML.Aplicacao.Implantacao;
using FluentAssertions;

namespace CDML.Testes.Implantacao;

/// <summary>
/// v98, item 3 (troca de cor com escoamento): a cor velha continua viva até as telas abertas saírem, e as tarefas em
/// segundo plano dela pulam a rodada enquanto o arquivo de pausa existe. Nada de WhatsApp, régua ou fechamento em dobro.
/// </summary>
public partial class PausaDasTarefasTests
{
    /// <summary>Tarefas periódicas que não mexem em nada fora do próprio processo: ficam fora da pausa, com o motivo.</summary>
    private static readonly Dictionary<string, string> SemPausa = new(StringComparer.Ordinal)
    {
        ["TarefaDosExamesDicom.cs"] = "a fila DICOM é da memória do processo: a cor velha só termina os exames enviados a ela.",
        ["CapturaDeErros.cs"] = "cada cor grava só os erros que ELA viu (memória do processo); a soma no banco é por assinatura, com nova tentativa.",
        ["RecusasPorGravar.cs"] = "v114: como a caixa de erros, cada cor grava só as recusas que ELA ouviu; a soma no banco é por dia e assinatura, com nova tentativa.",
    };

    [Fact]
    public void Sem_caminho_configurado_nunca_pausa()
    {
        PausaDasTarefas.EstaPausada(null).Should().BeFalse();
        PausaDasTarefas.EstaPausada("  ").Should().BeFalse();
    }

    [Fact]
    public void Pausa_so_enquanto_o_arquivo_existe()
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-pausa-");
        try
        {
            var arquivo = Path.Combine(pasta.FullName, "escoando");
            PausaDasTarefas.EstaPausada(arquivo).Should().BeFalse("sem o arquivo a cor está no ar");

            File.WriteAllText(arquivo, string.Empty);
            PausaDasTarefas.EstaPausada(arquivo).Should().BeTrue("o script da troca criou o arquivo: a cor está escoando");

            File.Delete(arquivo);
            PausaDasTarefas.EstaPausada(arquivo).Should().BeFalse("voltar-versao.sh apaga o arquivo da cor que volta");
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }

    [GeneratedRegex(@"class\s+\w+[^{]*:\s*BackgroundService")]
    private static partial Regex TarefaEmSegundoPlano();

    [GeneratedRegex(@"PeriodicTimer|Task\.Delay")]
    private static partial Regex Periodica();

    [Fact]
    public void Toda_tarefa_periodica_respeita_a_pausa()
    {
        var src = Path.Combine(Raiz(), "src");
        var semPausa = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => (Arquivo: f, Texto: File.ReadAllText(f)))
            .Where(f => TarefaEmSegundoPlano().IsMatch(f.Texto) && Periodica().IsMatch(f.Texto))
            .Where(f => !f.Texto.Contains("PausaDasTarefas.Pausadas", StringComparison.Ordinal))
            .Select(f => Path.GetFileName(f.Arquivo))
            .Where(nome => !SemPausa.ContainsKey(nome))
            .ToList();

        semPausa.Should().BeEmpty(
            "na troca de cor a tarefa rodaria nas duas cores ao mesmo tempo; pule a rodada com PausaDasTarefas.Pausadas " +
            "ou explique em SemPausa por que ela não mexe em nada fora do processo");
    }

    private static string Raiz()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln")))
        {
            raiz = raiz.Parent;
        }

        raiz.Should().NotBeNull("o teste roda dentro do repositório");
        return raiz!.FullName;
    }
}
