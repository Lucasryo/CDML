using System.Diagnostics;
using System.Text.Json;
using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Explorador;

/// <summary>
/// O robô explorador: por um tempo combinado, abre telas ao acaso, em 1366 ou 1024 px, como um perfil ao acaso
/// (gestor, gerente, financeiro, recepção, profissional), e clica, digita valores estranhos, escolhe opções e
/// aperta Esc. Depois de cada ação, o vigia olha a tela e o servidor. O que quebrar vai para o relatório
/// com o passo a passo e a captura; a semente repete o mesmo passeio.
/// </summary>
public sealed class ExploradorTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const int AcoesPorViagem = 15;

    /// <summary>O que uma pessoa com pressa (ou distraída) digita: vazio, zero, negativo, enorme, data que não existe, código, emoji.</summary>
    private static readonly string[] ValoresEstranhos =
    [
        "", " ", "0", "-1", "0,001", "999999999,99", "1.000.000,00", "abc", "31/02/2026", "00/00/0000", "29/02/2025",
        "12/12/1900", "<script>alert('robo')</script>", "' OR 1=1 --", "Conceição Ñandú 😀", new string('x', 300), "(00) 0000",
    ];

    private static readonly string[] Perfis = ["master", "gerente", "financeiro", "recepcao", "profissional"];

    /// <summary>Onde o explorador não clica: sair, mexer no próprio acesso, baixar arquivo, trocar o perfil da prévia por fora.</summary>
    private const string Proibido = @"\bsair\b|encerrar a sessão|zerar|redefinir|desativar o acesso|baixar como arquivo|imprimir";

    [FatoDoExplorador]
    public async Task Passeia_ao_acaso_sem_quebrar_nada()
    {
        var semente = ConfiguracaoDosRobos.Semente;
        var sorte = new Random(semente);
        var relogio = Stopwatch.StartNew();
        var tempo = ConfiguracaoDosRobos.TempoDoExplorador;
        int viagens = 0, acoes = 0, achados = 0;
        var telasVistas = new HashSet<string>();

        while (relogio.Elapsed < tempo)
        {
            viagens++;
            var (feitas, achou) = await ViajarAsync(sorte, viagens, telasVistas);
            acoes += feitas;
            achados += achou ? 1 : 0;
        }

        Ambiente.Relatorio.Anotar($"Explorador: semente {semente} (repita com CDML_ROBOS_SEMENTE={semente}), {tempo.TotalMinutes:0.#} min, " +
                                  $"{viagens} viagens, {acoes} ações, {telasVistas.Count} de {Telas.Todas.Count} telas, {achados} defeitos.");
        Assert.True(achados == 0, $"O explorador achou {achados} defeito(s). Veja relatorio.md em {ConfiguracaoDosRobos.PastaDeSaida} (semente {semente}).");
    }

    /// <summary>Uma viagem: um perfil, uma largura, uma tela de partida e até 15 ações. Para no primeiro defeito.</summary>
    private async Task<(int Acoes, bool Achou)> ViajarAsync(Random sorte, int numero, HashSet<string> telasVistas)
    {
        var largura = sorte.Next(2) == 0 ? 1366 : 1024;
        var perfil = Perfis[sorte.Next(Perfis.Length)];
        await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
        {
            BaseURL = Ambiente.Servidor.Endereco,
            StorageStatePath = Ambiente.ArquivoDaSessao,
            ViewportSize = new() { Width = largura, Height = 800 },
            Locale = "pt-BR",
            TimezoneId = "America/Sao_Paulo",
        });
        contexto.SetDefaultTimeout(5_000);
        var pagina = await contexto.NewPageAsync();
        contexto.Page += async (_, nova) => { if (nova != pagina) await nova.CloseAsync(); };
        var vigia = new Vigia(pagina, Ambiente.Servidor);
        var alertas = new List<string>();
        pagina.Dialog += async (_, d) => { alertas.Add($"janela do navegador apareceu: \"{d.Message}\""); await d.DismissAsync(); };
        var passos = new List<string> { $"viagem {numero}: ver como {perfil}, {largura} px" };

        await pagina.GotoAsync($"/previa/ver-como?perfil={perfil}");
        try
        {
            var tela = Telas.Todas[sorte.Next(Telas.Todas.Count)];
            passos.Add($"abrir {tela}");
            await pagina.GotoAsync(tela);
            for (var i = 0; i < AcoesPorViagem; i++)
            {
                await Assentar(pagina);
                var agora = new Uri(pagina.Url).AbsolutePath;
                telasVistas.Add(agora);
                var problemas = (await vigia.ConferirAsync(pagina)).Concat(alertas).ToList();
                alertas.Clear();
                if (agora.StartsWith("/entrar", StringComparison.Ordinal))
                {
                    problemas.Add("a sessão caiu: o sistema mandou entrar de novo no meio do uso");
                }

                if (problemas.Count > 0)
                {
                    await RegistrarAsync(pagina, largura, problemas, passos);
                    return (i, true);
                }

                passos.Add(await AgirAsync(pagina, sorte, agora));
            }

            await Assentar(pagina);
            var finais = (await vigia.ConferirAsync(pagina)).Concat(alertas).ToList();
            if (finais.Count > 0)
            {
                await RegistrarAsync(pagina, largura, finais, passos);
                return (AcoesPorViagem, true);
            }

            return (AcoesPorViagem, false);
        }
        finally
        {
            await pagina.GotoAsync("/previa/ver-como?perfil=master");
        }
    }

    /// <summary>
    /// Uma ação ao acaso. Devolve a frase do passo. Elemento que sumiu ou não aceita clique não é defeito: segue.
    /// <paramref name="telas"/>: para onde o "ir para outra tela" pode ir (o robô das mudanças prende o passeio às telas do PR).
    /// </summary>
    internal static async Task<string> AgirAsync(IPage pagina, Random sorte, string telaAtual, IReadOnlyList<string>? telas = null, string? proibido = null)
    {
        telas ??= Telas.Todas;
        var soOlhar = Telas.SoOlhar.Contains(telaAtual);
        var dado = sorte.Next(100);
        try
        {
            if (dado < 5 || soOlhar)
            {
                var outra = telas[sorte.Next(telas.Count)];
                await pagina.GotoAsync(outra);
                return $"ir para {outra}";
            }

            if (dado < 15)
            {
                await pagina.Keyboard.PressAsync("Escape");
                return "apertar Esc";
            }

            var tipo = dado < 60 ? "clicar" : dado < 88 ? "digitar" : "escolher";
            var alvos = await MarcarAlvosAsync(pagina, tipo, proibido ?? Proibido);
            if (alvos.Count == 0)
            {
                await pagina.Keyboard.PressAsync("Escape");
                return $"nada para {tipo}: apertar Esc";
            }

            var escolhido = sorte.Next(alvos.Count);
            var alvo = pagina.Locator($"[data-robo-alvo=\"{escolhido}\"]");
            switch (tipo)
            {
                case "clicar":
                    await alvo.ClickAsync(new() { Timeout = 3_000 });
                    return $"clicar em {alvos[escolhido]}";
                case "digitar":
                    var valor = ValoresEstranhos[sorte.Next(ValoresEstranhos.Length)];
                    await alvo.FillAsync(valor, new() { Timeout = 3_000 });
                    var tecla = sorte.Next(3) switch { 0 => "Enter", 1 => "Tab", _ => null };
                    if (tecla is not null)
                    {
                        await alvo.PressAsync(tecla, new() { Timeout = 3_000 });
                    }

                    return $"digitar {JsonSerializer.Serialize(valor.Length > 40 ? valor[..40] + "…" : valor)} em {alvos[escolhido]}" + (tecla is null ? "" : $" e {tecla}");
                default:
                    var opcoes = await alvo.Locator("option").CountAsync();
                    var indice = sorte.Next(Math.Max(1, opcoes));
                    await alvo.SelectOptionAsync(new SelectOptionValue { Index = indice }, new() { Timeout = 3_000 });
                    return $"escolher a opção {indice + 1} em {alvos[escolhido]}";
            }
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            return $"tentou {dado} e o elemento não aceitou ({ex.GetType().Name})";
        }
    }

    /// <summary>Marca na página os elementos visíveis e habilitados do tipo pedido e devolve a descrição de cada um.</summary>
    private static async Task<IReadOnlyList<string>> MarcarAlvosAsync(IPage pagina, string tipo, string proibido) =>
        await pagina.EvaluateAsync<string[]>(
            """
            ([tipo, proibido]) => {
              document.querySelectorAll('[data-robo-alvo]').forEach(e => e.removeAttribute('data-robo-alvo'));
              const seletores = {
                clicar: 'button, a[href], [role=tab], [role=option], [role=menuitem], tbody tr, summary, input[type=checkbox], input[type=radio]',
                digitar: 'input:not([type]), input[type=text], input[type=search], input[type=number], input[type=tel], input[type=email], input[type=date], textarea',
                escolher: 'select'
              };
              const proibe = new RegExp(proibido, 'i');
              const visivel = e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(e).visibility !== 'hidden'; };
              const alvos = [...document.querySelectorAll(seletores[tipo])].filter(e => {
                if (!visivel(e) || e.disabled || e.readOnly || e.closest('[aria-disabled=true]')) return false;
                if (e.id === 'previa-ver-como' || e.closest('#blazor-error-ui')) return false;
                const href = e.getAttribute('href') || '';
                if (href.startsWith('http') || href.includes('sair') || href.includes('entrar') || href.includes('previa') || e.target === '_blank' || e.hasAttribute('download')) return false;
                const texto = (e.innerText || e.getAttribute('aria-label') || '').trim();
                return !proibe.test(texto);
              });
              return alvos.map((e, i) => {
                e.setAttribute('data-robo-alvo', i);
                const rotulo = (e.labels && e.labels[0] ? e.labels[0].innerText : '') || e.getAttribute('aria-label') || e.innerText || e.placeholder || e.name || e.id || e.tagName;
                return `${e.tagName.toLowerCase()} "${rotulo.replace(/\s+/g, ' ').trim().slice(0, 60)}"`;
              });
            }
            """, new object[] { tipo, proibido });

    private static async Task Assentar(IPage pagina)
    {
        try
        {
            await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle, new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            // tela que relê sozinha (painel da TV): segue
        }

        await pagina.WaitForTimeoutAsync(250);
    }

    private async Task RegistrarAsync(IPage pagina, int largura, IReadOnlyList<string> problemas, List<string> passos)
    {
        var captura = Path.Combine(Ambiente.Relatorio.PastaDasCapturas, $"explorador-{DateTime.UtcNow:HHmmssfff}-{largura}.png");
        await pagina.ScreenshotAsync(new() { Path = captura, FullPage = true });
        Ambiente.Relatorio.Registrar(new Achado("Explorador", new Uri(pagina.Url).AbsolutePath, largura, problemas, passos.ToList(), captura, pagina.Url));
    }
}
