using CDML.Robos.Apoio;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113: as duas visões novas da porta Auditoria (Situação do sistema e Erros do sistema), pelo caminho da pessoa, no celular,
/// no tablet, no notebook e no computador: abrem para o Master, mostram os números, nada cortado nem rolagem de lado, e quem
/// não é Master (a gerente) não vê as abas nem abre pelo endereço.
/// </summary>
public sealed class SituacaoEErrosDoSistemaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] Telas = ["/gestao/situacao", "/gestao/erros"];

    [FatoDoRoteiro]
    public async Task Situacao_e_erros_abrem_para_o_master_em_todo_aparelho()
    {
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 800) })
        {
            await RodarAsync($"Situação e erros do sistema · {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
                await s.IrParaAsync("/gestao/auditoria");
                await p.Locator("[data-porta=auditoria] a[href$='gestao/situacao']").ClickAsync();
                await Expect(p.Locator("[data-numero=sessoes]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-numero=sessoes] .num")).Not.ToHaveTextAsync("0", new() { Timeout = 15_000 });   // este navegador é uma sessão aberta
                await Expect(p.Locator("[data-tempo-por-tela] [data-tela]").First).ToBeVisibleAsync(new() { Timeout = 20_000 });   // as telas abertas até aqui já mediram (relê em 15 s)
                await Expect(p.Locator("[data-lido-em]")).ToContainTextAsync("versão");
                await ConferirNadaCortadoAsync(s, "situação");

                await p.Locator("[data-porta=auditoria] a[href$='gestao/erros']").ClickAsync();
                await Expect(p.Locator("[data-resumo-da-caixa]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-numero=abertos]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^\d+$"));
                await ConferirNadaCortadoAsync(s, "erros");
            }, largura, altura, toque: largura < 1024);
        }
    }

    [FatoDoRoteiro]
    public async Task Quem_nao_e_master_nao_ve_as_abas_nem_abre_pelo_endereco()
    {
        await RodarAsync("Situação e erros do sistema · gerente não vê", async s =>
        {
            var p = s.Pagina;
            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=gerente");
                await s.EsperarAsync();
                await s.IrParaAsync("/gestao/auditoria");
                await Expect(p.Locator("[data-porta=auditoria]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-porta=auditoria] a[href$='gestao/situacao'], [data-porta=auditoria] a[href$='gestao/erros']")).ToHaveCountAsync(0);
                foreach (var tela in Telas)
                {
                    await s.IrParaAsync(tela);
                    await Expect(p.Locator("[data-numero=sessoes], [data-resumo-da-caixa]")).ToHaveCountAsync(0);
                }
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
            }
        });
    }

    private static async Task ConferirNadaCortadoAsync(Sessao s, string tela)
    {
        await s.EsperarAsync();
        await s.ConferirAsync(tela);   // rolagem de lado, erro no navegador ou no servidor
        var cortes = (await Apoio.TelaCortada.ProcurarAsync(s.Pagina, menu: false)).Select(a => a.ToString()).Concat(await Apoio.TelaCortada.CortadoPelaJanelaAsync(s.Pagina)).ToList();
        Assert.True(cortes.Count == 0, $"{tela} em {s.Pagina.ViewportSize?.Width} px: {string.Join(" · ", cortes)}");
    }
}
