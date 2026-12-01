using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Mudancas;

/// <summary>
/// D4 do teste de uso de 01/12 (Pacientes a 390): a paginação de 6 páginas passava da lista e a prévia não tem 6 páginas de
/// pacientes, por isso o TodasAsTelasTests não pegou. Esta prova, numa página plantada a 390 px (sem servidor nem banco), mostra
/// que a regra nova de TelaCortada acusa a paginação que passa e deixa passar a que cabe.
/// </summary>
public sealed class PaginacaoNoCelularProvaTests : IAsyncLifetime
{
    private const string Pagina = """
        <main style="width:358px;margin:0 16px">
          <div class="tabela-rodape" data-paginacao id="pe" style="display:flex;justify-content:space-between;width:358px">
            <span>1–10 de 52</span>
            <nav style="display:flex;gap:4px">
              <button style="min-width:48px">‹</button><button style="min-width:48px">1</button><button style="min-width:48px">2</button>
              <button style="min-width:48px">3</button><button style="min-width:48px">4</button><button style="min-width:48px">5</button>
              <button style="min-width:48px">6</button><button aria-label="Próxima página" style="min-width:48px">›</button>
            </nav>
          </div>
        </main>
        """;

    private IPlaywright _playwright = null!;
    private IBrowser _navegador = null!;
    private IPage _p = null!;

    public async Task InitializeAsync()
    {
        if (!ConfiguracaoDosRobos.AlgumLigado) return;
        _playwright = await Playwright.CreateAsync();
        _navegador = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
        _p = await _navegador.NewPageAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        await _p.SetContentAsync(Pagina);
    }

    public async Task DisposeAsync()
    {
        if (_navegador is not null) await _navegador.DisposeAsync();
        _playwright?.Dispose();
    }

    [FatoDaProvaDoRobo]
    public async Task Paginacao_que_passa_da_lista_reprova_e_a_compacta_passa()
    {
        var antes = await TelaCortada.NumerosPorDentroAsync(_p);
        Assert.Contains(antes, a => a.StartsWith("paginação passa da lista: \"Próxima página\"", StringComparison.Ordinal));

        // O desenho do celular: "‹ 1 de 6 ›" (os números somem).
        await _p.EvaluateAsync("() => { const n = document.querySelector('nav'); n.innerHTML = '<button style=\"min-width:48px\">‹</button><span>1 de 6</span><button aria-label=\"Próxima página\" style=\"min-width:48px\">›</button>'; }");
        var depois = await TelaCortada.NumerosPorDentroAsync(_p);
        Assert.DoesNotContain(depois, a => a.StartsWith("paginação", StringComparison.Ordinal));
    }
}
