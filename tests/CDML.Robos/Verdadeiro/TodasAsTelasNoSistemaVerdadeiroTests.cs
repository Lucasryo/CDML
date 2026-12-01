using CDML.Robos.Apoio;
using CDML.Robos.Carga;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace CDML.Robos.Verdadeiro;

/// <summary>
/// Os robôs também contra o SISTEMA DE VERDADE (v98-2, item 12; pedido do Chefe, 30/11/2026). Os outros robôs andam na prévia,
/// com os serviços falsos e o "ver como"; este sobe o CDML de verdade sobre um banco fictício novo
/// (<see cref="SistemaVerdadeiroDosRobos"/>), entra com cada uma das 4 contas de teste (Recepção, Profissional, Financeiro e
/// Gerente, pela tela de entrada, trocando a senha provisória) e abre TODA tela das rotas em 1366.
/// <para>
/// Para cada tela: ou ela fica pronta (nenhum bloco "carregando" em 30 s), ou o sistema manda para o "acesso negado" (a tela não é
/// do perfil: certo). Reprova com "Algo falhou", parte quebrada, conexão caída, erro no navegador, resposta 5xx, "fail:" no
/// registro do servidor, texto de conta quebrada (NaN, R$ -0,00…), rolagem de lado, ou tela que não fica pronta. É o que a
/// prévia não pega: o SQL, as permissões de verdade e o banco.
/// </para>
/// </summary>
public sealed class TodasAsTelasNoSistemaVerdadeiroTests(ITestOutputHelper saida)
{
    private const string Pronta = """
        () => location.pathname.startsWith('/acesso-negado')
              || (!!document.querySelector('main') && !document.querySelector('main [data-estado=carregando]'))
        """;

    [FatoDoSistemaVerdadeiro]
    public async Task Cada_perfil_abre_todas_as_suas_telas_sem_erro()
    {
        var pasta = Path.Combine(ConfiguracaoDosRobos.PastaDeSaida, "sistema-verdadeiro");
        await using var sistema = await SistemaVerdadeiroDosRobos.SubirAsync(pasta);
        Environment.SetEnvironmentVariable("CDML_CARGA_CONTAS", sistema.ArquivoDasContas);
        Environment.SetEnvironmentVariable("CDML_CARGA_TROCAR_SENHA", "1");
        var endereco = new Uri(sistema.Servidor.Endereco);

        using var playwright = await Playwright.CreateAsync();
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var falhas = new List<string>();
        var abertas = 0;
        string? provaDoNegado = null;
        var primeira = true;
        foreach (var (perfil, conta) in ConfiguracaoDaCarga.Contas().OrderBy(c => c.Key))
        {
            // A 1ª entrada ainda pega o sistema recém-subido (a 1ª gravação compila): prazo de 90 s só nela (CI da v98, da3734cb).
            var sessao = await CargaDaHomologacaoTests.EntrarAsync(navegador, endereco, conta, primeira ? 90_000 : null);
            primeira = false;
            await using var contexto = await navegador.NewContextAsync(new()
            {
                BaseURL = endereco.ToString(), StorageState = sessao, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo",
                ViewportSize = new() { Width = 1366, Height = 768 },
            });
            var p = await contexto.NewPageAsync();
            p.SetDefaultTimeout(30_000);
            var vigia = new Vigia(p, sistema.Servidor);

            // As telas que o MENU deste perfil mostra (o mapa escondido da moldura, o mesmo do G + letra): estas NUNCA podem cair
            // no "acesso negado" (revisão da Clínica, 30/11: menu e tela com regras diferentes é o defeito que este robô pega).
            var doMenu = await TelasDoMenuAsync(p);
            if (doMenu.Count == 0) falhas.Add($"{perfil}: o menu não mostrou nenhuma tela");
            var negadas = new List<string>();
            var doPerfil = 0;
            foreach (var tela in Telas.Todas.Union(doMenu).Distinct())
            {
                var (problemas, negada) = await AbrirAsync(p, vigia, tela);
                if (negada) negadas.Add(tela); else doPerfil++;
                if (negada && doMenu.Contains(tela)) problemas.Add("está no menu do perfil, mas caiu no \"acesso negado\"");
                if (problemas.Count > 0) falhas.Add($"{perfil} · {tela}: {string.Join(" · ", problemas)}");
            }

            // Prova negativa, a cada rodada: uma tela que este perfil NÃO abre, posta à força no menu dele, tem de ser acusada.
            if (provaDoNegado is null && negadas.FirstOrDefault() is { } fora)
            {
                var (_, negada) = await AbrirAsync(p, vigia, fora);
                var acusou = negada && ConferirMenu([.. doMenu, fora], [fora]).Count == 1;
                provaDoNegado = acusou ? $"{perfil}: {fora} posta no menu foi acusada" : $"{perfil}: {fora} posta no menu NÃO foi acusada";
                if (!acusou) falhas.Add("prova negativa do menu falhou: " + provaDoNegado);
            }

            saida.WriteLine($"{perfil}: {doMenu.Count} telas no menu; {doPerfil} abertas e {negadas.Count} negadas de {Telas.Todas.Count}");
            abertas += doPerfil;
        }

        saida.WriteLine("prova negativa: " + (provaDoNegado ?? "não rodou (nenhum perfil teve tela negada)"));
        saida.WriteLine(falhas.Count == 0 ? "nenhum problema" : string.Join('\n', falhas));
        Assert.True(abertas > 0, "nenhuma tela abriu: a entrada das contas de teste falhou");
        Assert.True(provaDoNegado is not null, "a prova negativa do menu não rodou: nenhum perfil teve tela negada");
        Assert.True(falhas.Count == 0, $"{falhas.Count} problemas no sistema de verdade:\n" + string.Join('\n', falhas.Take(40)));
    }

    /// <summary>As telas do menu que estão nas listas: as que caíram no negado (a regra pura, para a prova negativa).</summary>
    internal static IReadOnlyList<string> ConferirMenu(IReadOnlyCollection<string> doMenu, IReadOnlyCollection<string> negadas) =>
        [.. doMenu.Where(negadas.Contains)];

    /// <summary>Os endereços (só o caminho) do mapa do menu da moldura deste perfil.</summary>
    private static async Task<IReadOnlyList<string>> TelasDoMenuAsync(IPage p)
    {
        await p.GotoAsync("/");
        await p.Locator("[data-mapa-do-menu]").WaitForAsync(new() { State = WaitForSelectorState.Attached });
        var hrefs = await p.Locator("[data-mapa-do-menu] a[href]").EvaluateAllAsync<string[]>("l => l.map(a => new URL(a.href).pathname)");
        return [.. hrefs.Where(h => h.Length > 1).Distinct()];
    }

    private static async Task<(List<string> Problemas, bool Negada)> AbrirAsync(IPage p, Vigia vigia, string tela)
    {
        var problemas = new List<string>();
        try
        {
            await p.GotoAsync(tela);
            await p.WaitForFunctionAsync(Pronta, null, new() { Timeout = 30_000, PollingInterval = 50 });
        }
        catch (Exception e) when (e is PlaywrightException or TimeoutException)
        {
            problemas.Add("não ficou pronta em 30 s: " + e.Message.Split('\n')[0]);
        }

        var negada = new Uri(p.Url).AbsolutePath.StartsWith("/acesso-negado", StringComparison.Ordinal);
        problemas.AddRange(await vigia.ConferirAsync(p));
        return (problemas, negada);
    }
}

/// <summary>Só com CDML_ROBOS=verdadeiro (ou todos) e o PostgreSQL (CDML_TESTES_POSTGRES).</summary>
public sealed class FatoDoSistemaVerdadeiroAttribute : FactAttribute
{
    public FatoDoSistemaVerdadeiroAttribute()
    {
        Skip = ConfiguracaoDosRobos.Modo is not ("verdadeiro" or "todos") ? "Robô do sistema verdadeiro desligado: defina CDML_ROBOS=verdadeiro."
            : ConfiguracaoDosRobos.ConexaoDoPostgres is null ? "Sem banco: defina CDML_TESTES_POSTGRES."
            : null;
    }
}
