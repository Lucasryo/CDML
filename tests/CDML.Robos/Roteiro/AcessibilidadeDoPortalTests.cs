using System.Globalization;
using System.Text;
using CDML.Robos.Apoio;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113, acessibilidade do portal do paciente (é a parte do CDML que vai ao público). O axe-core olha cada tela do portal, no
/// celular (390 px) e no computador (1366 px), pelas regras da WCAG 2.2 nível AA: contraste, nome de botão e de campo, rótulo,
/// ordem dos títulos, idioma, foco. Tudo roda dentro do navegador do robô: nada sai da máquina.
/// A regra é a da catraca: o que já se conhece está em tests/CDML.Robos/Acessibilidade/conhecidos.txt (a lista que foi para o
/// Design e UX). Defeito NOVO reprova; defeito da lista que já não aparece também reprova, pedindo para tirar a linha: a lista só
/// diminui, e o que foi consertado não volta. A lista completa de cada rodada sai em acessibilidade-do-portal.md.
/// </summary>
public sealed class AcessibilidadeDoPortalTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string SenhaNova = "Portal-Ficticio-2026";
    private static readonly string[] Regras = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (1366, 800)];

    /// <summary>Um defeito: a tela, a regra do axe e o que ele achou.</summary>
    private sealed record Defeito(string Tela, string Regra, string Gravidade, string OQue, int Largura, IReadOnlyList<string> Onde)
    {
        public string Chave => $"{Tela} | {Regra}";
    }

    [FatoDoRoteiro]
    public async Task O_portal_do_paciente_nao_ganha_defeito_novo_de_acessibilidade()
    {
        string usuario = string.Empty, senha = string.Empty;
        await RodarAsync("Acessibilidade do portal · a recepção gera o acesso", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/pacientes");
            await p.Locator("main tbody tr[data-linha]").First.ClickAsync();   // qualquer paciente serve: o robô gera um acesso novo para ele
            await s.EsperarAsync();
            await p.Locator(".sobreposto [data-acao=acesso-portal]").First.ClickAsync();
            await s.EsperarAsync();
            await Ajuda.GerarAcessoAoPortalAsync(p);
            usuario = (await p.Locator("[data-acesso-gerado] [data-usuario]").InnerTextAsync()).Trim();
            senha = (await p.Locator("[data-acesso-gerado] [data-senha]").InnerTextAsync()).Trim();
        });

        var defeitos = new List<Defeito>();
        var telas = new List<string>();
        var primeira = true;
        foreach (var (largura, altura) in Tamanhos)
        {
            await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
            {
                BaseURL = Ambiente.Servidor.Endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo",
                ViewportSize = new() { Width = largura, Height = altura }, HasTouch = largura < 1024, IsMobile = largura < 768,
            });
            var p = await contexto.NewPageAsync();

            async Task OlharAsync(string tela)
            {
                await p.WaitForLoadStateAsync(LoadState.NetworkIdle);
                await ImagemDaTela.TelaParadaAsync(p);   // o contraste se mede com a animação de entrada terminada
                if (!telas.Contains(tela)) telas.Add(tela);
                var resultado = await p.RunAxe(Opcoes());
                defeitos.AddRange(resultado.Violations.Select(v => new Defeito(tela, v.Id, v.Impact ?? "?", v.Help, largura,
                    v.Nodes.Select(n => Curto(n.Html)).Distinct().Take(5).ToList())));
            }

            await p.GotoAsync("/portal/entrar");
            await OlharAsync("entrar");
            await p.Locator("#pe-usuario").FillAsync(usuario);
            await p.Locator("#pe-senha").FillAsync(primeira ? senha : SenhaNova);
            await p.Locator("form.portal__formulario button[type=submit]").ClickAsync();
            if (primeira)
            {
                await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/portal/nova-senha"));
                await OlharAsync("nova-senha");
                await p.Locator("#pn-nova").FillAsync(SenhaNova);
                await p.Locator("#pn-confirmacao").FillAsync(SenhaNova);
                await p.Locator("form.portal__formulario button[type=submit]").ClickAsync();
                primeira = false;
            }

            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/portal(\\?.*)?$"));
            await OlharAsync("inicio");
            await p.GotoAsync("/portal/consultas");
            await OlharAsync("consultas");
            if (await p.Locator("#pc-prof option").CountAsync() > 0)
            {
                var prof = await p.Locator("#pc-prof option").First.GetAttributeAsync("value");
                var dia = Ajuda.Hoje.AddDays(1);
                while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) dia = dia.AddDays(1);
                await p.GotoAsync($"/portal/consultas?profissional={prof}&dia={dia:yyyy-MM-dd}#marcar");
                await OlharAsync("marcar");
            }

            await p.GotoAsync("/portal/documentos");
            await OlharAsync("documentos");
            await p.GotoAsync("/portal/pagar");
            await OlharAsync("pagar");

            // Prova negativa: com uma figura sem descrição e um botão sem nome plantados na página, o axe TEM de acusar os dois.
            // Sem isto, "nenhum defeito" poderia ser só o axe sem rodar.
            await p.EvaluateAsync(
                """
                () => {
                  const onde = document.querySelector('main') || document.body;
                  const figura = document.createElement('img');
                  figura.src = 'data:image/gif;base64,R0lGODlhAQABAAAAACwAAAAAAQABAAA=';
                  onde.appendChild(figura);
                  onde.appendChild(document.createElement('button'));
                }
                """);
            var prova = (await p.RunAxe(Opcoes())).Violations.Select(v => v.Id).ToList();
            Assert.True(prova.Contains("image-alt") && prova.Contains("button-name"),
                $"O axe não acusou os dois defeitos plantados em {largura} px (acusou: {string.Join(", ", prova)}): a conferência não está valendo.");
        }

        // Um por tela e regra (a mesma falha nas duas larguras é um defeito só).
        var unicos = defeitos.GroupBy(d => d.Chave, StringComparer.Ordinal).Select(g => g.First()).OrderBy(d => d.Chave, StringComparer.Ordinal).ToList();
        var conhecidos = Conhecidos();
        var novos = unicos.Where(d => !conhecidos.Contains(d.Chave)).ToList();
        var consertados = conhecidos.Where(c => telas.Contains(c.Split('|')[0].Trim()) && unicos.All(d => d.Chave != c)).Order(StringComparer.Ordinal).ToList();
        Relatar(unicos, novos, consertados, telas);

        Assert.True(novos.Count == 0,
            $"O portal ganhou {novos.Count} defeito(s) de acessibilidade (WCAG 2.2 AA):\n" + string.Join("\n", novos.Select(Linha)) +
            "\nConserte a tela. Só entra em tests/CDML.Robos/Acessibilidade/conhecidos.txt com a decisão do Design e UX.");
        Assert.True(consertados.Count == 0,
            "Defeito(s) de acessibilidade da lista de conhecidos que já não aparecem (foram consertados): tire a linha de " +
            "tests/CDML.Robos/Acessibilidade/conhecidos.txt, para o defeito não poder voltar:\n" + string.Join("\n", consertados.Select(c => "- " + c)));
    }

    private static AxeRunOptions Opcoes() => new() { RunOnly = new RunOnlyOptions { Type = "tag", Values = [.. Regras] } };

    private static string Linha(Defeito d) =>
        $"- {d.Chave} [{d.Gravidade}] {d.OQue} ({d.Largura} px). Onde: {string.Join(" ; ", d.Onde)}";

    private static string Curto(string? html)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(html ?? string.Empty, @"\s+", " ").Trim();
        return t.Length > 160 ? t[..160] + "…" : t;
    }

    /// <summary>"tela | regra" por linha; "#" é comentário.</summary>
    private static HashSet<string> Conhecidos()
    {
        var arquivo = Path.Combine(ConfiguracaoDosRobos.RaizDoRepositorio, "tests", "CDML.Robos", "Acessibilidade", "conhecidos.txt");
        Assert.True(File.Exists(arquivo), $"Falta a lista de conhecidos em {arquivo}.");
        return File.ReadAllLines(arquivo).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0)
            .Select(l => string.Join(" | ", l.Split('|').Select(p => p.Trim()))).ToHashSet(StringComparer.Ordinal);
    }

    private void Relatar(List<Defeito> unicos, List<Defeito> novos, List<string> consertados, List<string> telas)
    {
        var texto = new StringBuilder();
        texto.AppendLine("# Acessibilidade do portal do paciente (axe-core, WCAG 2.2 AA)");
        texto.AppendLine();
        texto.AppendLine(CultureInfo.InvariantCulture, $"Telas olhadas em 390 e 1366 px: {string.Join(", ", telas)}.");
        texto.AppendLine(CultureInfo.InvariantCulture, $"Defeitos: {unicos.Count} (novos: {novos.Count}; consertados que ainda estão na lista: {consertados.Count}).");
        texto.AppendLine();
        foreach (var d in unicos) texto.AppendLine(Linha(d) + (novos.Contains(d) ? " **NOVO**" : string.Empty));
        foreach (var c in consertados) texto.AppendLine(CultureInfo.InvariantCulture, $"- {c}: consertado, tirar da lista");
        File.WriteAllText(Path.Combine(ConfiguracaoDosRobos.PastaDeSaida, "acessibilidade-do-portal.md"), texto.ToString());
        Ambiente.Relatorio.Anotar($"Acessibilidade do portal: {telas.Count} telas, {unicos.Count} defeito(s) conhecidos ou novos, {novos.Count} novo(s).");
    }
}
