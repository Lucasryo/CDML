using CDML.Robos.Apoio;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro.Recusas;

/// <summary>
/// v114 (Bloco 3i): Gestão › Auditoria › Recusas pelo caminho da pessoa, com o perfil Master, no celular, no notebook e no
/// computador: a aba está na porta Auditoria, a tela abre com o total de hoje e do período, troca para 30 dias, nada cortado nem
/// rolagem de lado; quem não é Master (a gerente) não vê a aba nem abre pelo endereço. O conteúdo da lista (frase, vezes,
/// motivo, perfil) é coberto pelo teste de tela (RecusasTelaTests).
/// </summary>
public sealed class RecusasDoSistemaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Recusas_abrem_para_o_master_pela_porta_da_auditoria_em_todo_aparelho()
    {
        foreach (var (largura, altura) in new[] { (390, 844), (1024, 768), (1366, 800) })
        {
            await RodarAsync($"Recusas do sistema · {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
                await s.IrParaAsync("/gestao/auditoria");
                await p.Locator("[data-porta=auditoria] a[href$='gestao/recusas']").ClickAsync();
                await Expect(p.Locator("[data-resumo-das-recusas]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-numero=hoje]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^[\d.]+$"));
                await Expect(p.Locator("[data-resumo-das-recusas]")).ToContainTextAsync("últimos 7 dias");
                await Expect(p.Locator("[data-dia-das-recusas], [data-estado=vazio], .estado-vazio").First).ToBeVisibleAsync();
                await ConferirNadaCortadoAsync(s, "recusas");

                await p.Locator("[data-acao=ultimos-30-dias]").First.ClickAsync();
                await Expect(p.Locator("[data-resumo-das-recusas]")).ToContainTextAsync("últimos 30 dias");
                await ConferirNadaCortadoAsync(s, "recusas-30-dias");
            }, largura, altura, toque: largura < 1024);
        }
    }

    [FatoDoRoteiro]
    public async Task Quem_nao_e_master_nao_ve_a_aba_nem_abre_pelo_endereco()
    {
        await RodarAsync("Recusas do sistema · gerente não vê", async s =>
        {
            var p = s.Pagina;
            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=gerente");
                await s.EsperarAsync();
                await s.IrParaAsync("/gestao/auditoria");
                await Expect(p.Locator("[data-porta=auditoria]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-porta=auditoria] a[href$='gestao/recusas']")).ToHaveCountAsync(0);
                await s.IrParaAsync("/gestao/recusas");
                await Expect(p.Locator("[data-resumo-das-recusas]")).ToHaveCountAsync(0);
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
        var cortes = (await TelaCortada.ProcurarAsync(s.Pagina, menu: false)).Select(a => a.ToString()).Concat(await TelaCortada.CortadoPelaJanelaAsync(s.Pagina)).ToList();
        Assert.True(cortes.Count == 0, $"{tela} em {s.Pagina.ViewportSize?.Width} px: {string.Join(" · ", cortes)}");
    }
}
