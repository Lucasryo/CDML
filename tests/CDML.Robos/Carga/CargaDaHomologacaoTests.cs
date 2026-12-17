using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace CDML.Robos.Carga;

/// <summary>
/// A prova de carga (v98, dono 30/11/2026): 15 a 20 pessoas usando o sistema AO MESMO TEMPO por 10 minutos, cada uma num
/// circuito Blazor de verdade (uma aba do Chromium sem tela), com perfis misturados: recepção (Recepção do dia, Agenda, busca,
/// ficha, chegada, receber), médicos (Meu dia, atendimento com a evolução, ficha), financeiro (Contas e Relatórios/RDO) e o gestor
/// (Indicadores). Mede o tempo até cada tela ficar pronta, as quedas e reconexões do circuito e os erros.
/// <para>
/// Só na homologação (o endereço é conferido) e só lendo: chegada e receber abrem o pop-out e fecham com Esc, sem confirmar; no
/// atendimento, nada é digitado (ele grava sozinho o que se digita). Cada conta entra UMA vez (o limite de entradas por
/// endereço) e as abas do mesmo perfil reaproveitam a sessão, guardada só na memória.
/// </para>
/// </summary>
public sealed class CargaDaHomologacaoTests(ITestOutputHelper saida)
{
    [FatoDaCarga]
    public async Task Usuarios_ao_mesmo_tempo_ficam_dentro_da_meta()
    {
        var endereco = ConfiguracaoDaCarga.EnderecoPermitido();
        var contas = ConfiguracaoDaCarga.Contas();
        var mistura = ConfiguracaoDaCarga.Mistura(ConfiguracaoDaCarga.Usuarios);
        var faltam = mistura.Distinct().Where(p => !contas.ContainsKey(p)).ToList();
        Assert.True(faltam.Count == 0, $"Faltam contas para: {string.Join(", ", faltam)} (CDML_CARGA_CONTAS, uma por perfil).");

        var pasta = Path.Combine(ConfiguracaoDaCarga.PastaDeSaida, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(pasta);
        var medicoes = new MedicoesDaCarga();

        using var playwright = await Playwright.CreateAsync();
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true, Args = ["--disable-dev-shm-usage", "--disable-gpu"] });

        // Uma entrada por conta (o freio de entradas por endereço); as abas do perfil reaproveitam a sessão, só na memória.
        var sessoes = new Dictionary<PerfilDaCarga, string>();
        foreach (var perfil in mistura.Distinct())
        {
            sessoes[perfil] = await EntrarAsync(navegador, endereco, contas[perfil]);
            saida.WriteLine($"entrou: {perfil}");   // só o perfil: o e-mail da conta não vai ao log do Actions
        }

        var inicio = DateTimeOffset.UtcNow;
        var ate = inicio + ConfiguracaoDaCarga.Duracao;
        var semente = Environment.GetEnvironmentVariable("CDML_CARGA_SEMENTE") is { } s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 20261130;
        // CDML_CARGA_FICHAS: ids separados por vírgula, para repetir a carga sobre fichas escolhidas (apuração de um defeito).
        var fichas = Environment.GetEnvironmentVariable("CDML_CARGA_FICHAS") is { Length: > 0 } escolhidas
            ? escolhidas.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : await FichasAsync(navegador, endereco, sessoes[PerfilDaCarga.Recepcao]);
        saida.WriteLine($"fichas para os médicos: {fichas.Count}");
        var usuarios = mistura.Select((perfil, i) => new UsuarioDaCarga(i + 1, perfil, sessoes[perfil], endereco, medicoes, new Random(semente + i), fichas))
            .Select((u, i) => u.RodarAsync(navegador, TimeSpan.FromSeconds(2 * i), ate))
            .ToList();
        await Task.WhenAll(usuarios);

        var cabecalho = $"# Prova de carga · {endereco.Host} · {mistura.Count} usuários ({Contagem(mistura)}) · {ConfiguracaoDaCarga.Duracao.TotalMinutes:0} min · "
                        + $"{inicio.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm} a {DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)):HH:mm} (Brasília) · semente {semente}";
        var (aprovado, resumo) = medicoes.Gravar(pasta, ConfiguracaoDaCarga.MetaDoP95EmMs, cabecalho);
        saida.WriteLine(resumo);
        saida.WriteLine("pasta: " + pasta);
        Assert.True(aprovado, resumo);
    }

    /// <summary>Antes da carga, a recepção busca "Fict" e guarda os ids das fichas (data-linha) para os médicos abrirem.</summary>
    private static async Task<IReadOnlyList<string>> FichasAsync(IBrowser navegador, Uri endereco, string sessao)
    {
        await using var contexto = await navegador.NewContextAsync(new() { BaseURL = endereco.ToString(), StorageState = sessao, Locale = "pt-BR" });
        var p = await contexto.NewPageAsync();
        p.SetDefaultTimeout(ScriptsDaCarga.EsperaDaTela);
        await p.GotoAsync("/recepcao/pacientes");
        // A busca só vale com o circuito de pé: digitada na página ainda pré-renderizada, ela se perde. Repete até a lista responder.
        for (var tentativa = 1; ; tentativa++)
        {
            await p.Locator("#pa-busca").FillAsync(string.Empty);
            await p.Locator("#pa-busca").FillAsync("Fict");
            try
            {
                await p.WaitForFunctionAsync("() => (document.querySelector('main')?.innerText || '').includes('achados na busca')", null, new() { Timeout = 10_000 });
                break;
            }
            catch (TimeoutException) when (tentativa < 4)
            {
                // o circuito ainda subia: digita de novo
            }
        }

        var ids = await p.Locator("main tbody tr[data-linha]").EvaluateAllAsync<string[]>("l => l.map(e => e.getAttribute('data-linha'))");
        return ids.Where(i => Guid.TryParse(i, out _)).Take(20).ToList();
    }

    private static string Contagem(IReadOnlyList<PerfilDaCarga> mistura) =>
        string.Join(", ", mistura.GroupBy(p => p).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"));

    /// <summary>Entra pela tela de entrada e devolve a sessão (cookies) em memória. A senha só vai ao campo, nunca ao log.</summary>
    /// <param name="espera">O prazo de cada passo (nulo: <see cref="ScriptsDaCarga.EsperaDaTela"/>). A 1ª entrada num sistema que acabou de
    /// subir (o CI) passa um prazo maior: a primeira gravação ainda compila (CI da v98, da3734cb).</param>
    internal static async Task<string> EntrarAsync(IBrowser navegador, Uri endereco, Conta conta, int? espera = null)
    {
        await using var contexto = await navegador.NewContextAsync(new() { BaseURL = endereco.ToString(), Locale = "pt-BR", TimezoneId = "America/Sao_Paulo" });
        var p = await contexto.NewPageAsync();
        p.SetDefaultTimeout(espera ?? ScriptsDaCarga.EsperaDaTela);
        p.SetDefaultNavigationTimeout(espera ?? ScriptsDaCarga.EsperaDaTela);
        await p.GotoAsync("/entrar", new() { WaitUntil = WaitUntilState.DOMContentLoaded });
        // A tela de entrada pronta: o campo do e-mail à vista (nunca "network idle", que o Blazor nem sempre alcança).
        await p.Locator("#e-email").WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await p.Locator("#e-email").FillAsync(conta.Email);
        await p.Locator("#e-senha").FillAsync(conta.Senha);
        await p.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true }).ClickAsync();
        // Saiu da tela de entrada (ou foi à troca de senha): lido do endereço na própria página. Nunca WaitForURL: quando o endereço
        // já mudou, ele espera o "load" e pode perder o evento que chegou no meio (CI da v120, 65a6b3e6: só o NetworkIdle disparou).
        await p.WaitForFunctionAsync("() => location.pathname !== '/entrar'", null, new() { PollingInterval = 100 });
        var caminho = new Uri(p.Url).AbsolutePath;
        if (caminho == "/entrar/nova-senha" && ConfiguracaoDaCarga.TrocarSenhaProvisoria)
        {
            // A senha provisória da conta de TESTE (homologação) é trocada uma vez por uma forte, que volta só ao arquivo 0600.
            var nova = ConfiguracaoDaCarga.SenhaForte();
            await p.Locator("#e-nova").FillAsync(nova);
            await p.Locator("#e-conf").FillAsync(nova);
            await p.GetByRole(AriaRole.Button, new() { Name = "Salvar e continuar", Exact = true }).ClickAsync();
            await p.WaitForFunctionAsync("() => !location.pathname.startsWith('/entrar')", null, new() { PollingInterval = 100 });
            ConfiguracaoDaCarga.GuardarSenha(conta.Email, nova);
            caminho = new Uri(p.Url).AbsolutePath;
        }

        if (caminho.StartsWith("/entrar", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"A conta {conta.Email} não entrou direto: parou em {caminho} (troca de senha, código ou bloqueio). Resolva antes da prova.");
        }

        return await contexto.StorageStateAsync();
    }
}
