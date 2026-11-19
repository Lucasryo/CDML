using System.Globalization;
using System.Text;
using CDML.Robos.Apoio;

namespace CDML.Robos.Roteiro;

/// <summary>
/// "Nada cortado" em 1024, 1366 e 1920 (decisão do dono, telas grandes): cada tela, aberta como a gestora (que vê todas),
/// passa pela <see cref="TelaCortada"/>. Ação fora da tela reprova sempre (a pessoa não alcança). Texto cortado e tabela
/// com rolagem de lado vão para o relatório e para CDML_ROBOS_SAIDA/nada-cortado-LARGURA.md; reprovam quando
/// CDML_NADA_CORTADO=estrito (a ligar quando as telas grandes do #49 entrarem e a lista zerar).
/// </summary>
public sealed class NadaCortadoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Nada_cortado_em_1024() => PassarAsync(1024);

    [FatoDoRoteiro]
    public Task Nada_cortado_em_1366() => PassarAsync(1366);

    [FatoDoRoteiro]
    public Task Nada_cortado_em_1920() => PassarAsync(1920);

    private static bool Estrito => Environment.GetEnvironmentVariable("CDML_NADA_CORTADO") == "estrito";

    private async Task PassarAsync(int largura)
    {
        var robo = $"Roteiro · nada cortado em {largura}";
        var porTela = new List<(string Tela, IReadOnlyList<TelaCortada.Achado> Achados)>();
        await RodarAsync(robo, async s =>
        {
            // O menu, uma vez (é o mesmo em toda tela).
            await s.IrParaAsync("/");
            var doMenu = await TelaCortada.ProcurarAsync(s.Pagina, menu: true);
            if (doMenu.Count > 0)
            {
                porTela.Add(("menu do sistema", doMenu));
            }

            foreach (var tela in Telas.Todas)
            {
                await s.IrParaAsync(tela);
                var achados = await TelaCortada.ProcurarAsync(s.Pagina, menu: false);
                await s.Vigia.ConferirAsync(s.Pagina); // erro de tela é do TodasAsTelas; aqui só o corte
                if (achados.Count == 0)
                {
                    continue;
                }

                porTela.Add((tela, achados));
                var reprova = achados.Where(a => Estrito || a.Tipo == "ação fora da tela").Select(a => a.ToString()).ToList();
                if (reprova.Count > 0)
                {
                    await AnotarAchadoAsync(robo, s, largura, reprova);
                }
            }
        }, largura);

        GravarLista(largura, porTela);
        var falhas = porTela.SelectMany(t => t.Achados.Where(a => Estrito || a.Tipo == "ação fora da tela").Select(a => $"{t.Tela}: {a}")).ToList();
        Assert.True(falhas.Count == 0, $"{falhas.Count} cortes em {largura} px:\n" + string.Join("\n", falhas));
    }

    /// <summary>A lista inteira (inclusive o que ainda não reprova), por tela, para quem conserta.</summary>
    private static void GravarLista(int largura, List<(string Tela, IReadOnlyList<TelaCortada.Achado> Achados)> porTela)
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_ROBOS_SAIDA") is { Length: > 0 } p ? p : Path.Combine("TestResults", "robos");
        Directory.CreateDirectory(pasta);
        var md = new StringBuilder();
        md.Append(CultureInfo.InvariantCulture, $"# Nada cortado em {largura} px\n\n");
        md.Append(CultureInfo.InvariantCulture, $"{porTela.Count} de {Telas.Todas.Count} telas com corte; {porTela.Sum(t => t.Achados.Count)} achados.\n\n");
        foreach (var (tela, achados) in porTela)
        {
            md.Append(CultureInfo.InvariantCulture, $"## `{tela}`\n\n");
            foreach (var a in achados)
            {
                md.Append(CultureInfo.InvariantCulture, $"- {a}\n");
            }

            md.Append('\n');
        }

        File.WriteAllText(Path.Combine(pasta, $"nada-cortado-{largura}.md"), md.ToString());
    }
}
