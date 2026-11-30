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
        foreach (var (perfil, conta) in ConfiguracaoDaCarga.Contas().OrderBy(c => c.Key))
        {
            var sessao = await CargaDaHomologacaoTests.EntrarAsync(navegador, endereco, conta);
            await using var contexto = await navegador.NewContextAsync(new()
            {
                BaseURL = endereco.ToString(), StorageState = sessao, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo",
                ViewportSize = new() { Width = 1366, Height = 768 },
            });
            var p = await contexto.NewPageAsync();
            p.SetDefaultTimeout(30_000);
            var vigia = new Vigia(p, sistema.Servidor);
            var doPerfil = 0;
            foreach (var tela in Telas.Todas)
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

                if (!new Uri(p.Url).AbsolutePath.StartsWith("/acesso-negado", StringComparison.Ordinal)) doPerfil++;
                problemas.AddRange(await vigia.ConferirAsync(p));
                if (problemas.Count > 0) falhas.Add($"{perfil} · {tela}: {string.Join(" · ", problemas)}");
            }

            saida.WriteLine($"{perfil}: {doPerfil} telas do perfil abertas de {Telas.Todas.Count}");
            abertas += doPerfil;
        }

        saida.WriteLine(falhas.Count == 0 ? "nenhum problema" : string.Join('\n', falhas));
        Assert.True(abertas > 0, "nenhuma tela abriu: a entrada das contas de teste falhou");
        Assert.True(falhas.Count == 0, $"{falhas.Count} telas com problema no sistema de verdade:\n" + string.Join('\n', falhas.Take(40)));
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
