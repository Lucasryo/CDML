using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Dossiê 6 (UX), no celular (390) e no computador (1366):
/// D063, o "Novo paciente" fecha quando o cadastro dá certo depois de um erro (não fica aberto por trás, com o erro velho);
/// D036, o nome vazio e o e-mail errado voltam juntos; D064, no feriado o botão de encaixar fica desligado, com o motivo.
/// </summary>
public sealed class DossieSeisDaRecepcaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (1366, 800)];

    [FatoDoRoteiro]
    public async Task Novo_paciente_fecha_ao_cadastrar_depois_de_um_erro()
    {
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Dossiê 6 · Novo paciente depois de um erro em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao/pacientes");
                await p.Locator("[data-acao=novo-paciente]").First.ClickAsync();
                var ficha = Ajuda.Janela(p, "Novo paciente");

                s.Passo("D036: nome vazio e e-mail errado, juntos");
                await ficha.Locator("#pa-email").FillAsync("teste@");
                await ficha.Locator("[data-acao=salvar-paciente]").ClickAsync();
                await Expect(ficha.GetByText("Informe o nome completo, como no documento.")).ToBeVisibleAsync();
                await Expect(ficha.GetByText("E-mail inválido", new() { Exact = false })).ToBeVisibleAsync();

                s.Passo("D063: corrige e cadastra");
                await ficha.Locator("#pa-nome").FillAsync($"Olívia Fictícia Dossiê {Ajuda.Sufixo()}");
                await ficha.Locator("#pa-nascimento").FillAsync("12/03/1985");
                await ficha.Locator("#pa-telefone").FillAsync("(00) 90000-6363");
                await ficha.Locator("#pa-email").FillAsync("olivia.ficticia@exemplo.com.br");
                await ficha.Locator("[data-acao=salvar-paciente]").ClickAsync();
                await Expect(ficha).ToBeHiddenAsync();
                await p.WaitForTimeoutAsync(600);   // a saída do pop-out (160 ms) e a abertura do acesso ao portal terminam
                Assert.True((await SobrasAsync(p)).Length == 0, $"Em {largura}, sobrou do formulário: {string.Join(" | ", await SobrasAsync(p))}");

                s.Passo("fecha o acesso ao portal: atrás dele, a lista (nunca o formulário velho)");
                await p.Locator("[data-flutuante=portal]").GetByRole(AriaRole.Button, new() { Name = "Pronto", Exact = true }).ClickAsync();
                await p.WaitForTimeoutAsync(600);
                var depois = await SobrasAsync(p);
                Assert.True(depois.Length == 0, $"Em {largura}, depois de fechar o portal, sobrou do formulário: {string.Join(" | ", depois)}");
            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>O que está À VISTA do formulário do novo paciente (título ou o erro velho), com a origem: o formulário do Blazor
    /// ou a cópia de saída da camada de movimento.</summary>
    private static Task<string[]> SobrasAsync(IPage p) => p.EvaluateAsync<string[]>("""
        () => [...document.querySelectorAll('h2, [data-recusa], .aviso')]
          .filter(e => /^Novo paciente$|Nada foi gravado/.test(e.textContent.trim()) && e.getClientRects().length > 0
            && getComputedStyle(e).visibility !== 'hidden')
          .map(e => (e.closest('[data-fantasma]') ? 'cópia de saída' : 'formulário') + ': ' + e.textContent.trim().slice(0, 80))
        """);

    /// <summary>O próximo Natal (feriado nacional do calendário) e o dia útil depois dele (segunda a sexta, fora de 01/01).</summary>
    private static (DateOnly Natal, DateOnly Util) NatalEDiaUtil()
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var natal = new DateOnly(hoje.Year, 12, 25);
        if (natal <= hoje.AddDays(1)) natal = natal.AddYears(1);
        var util = natal.AddDays(1);
        while (util.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || (util.Month == 1 && util.Day == 1)) util = util.AddDays(1);
        return (natal, util);
    }

    [FatoDoRoteiro]
    public async Task Encaixe_no_feriado_fica_desligado_com_o_motivo()
    {
        var (natal, util) = NatalEDiaUtil();
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Dossiê 6 · encaixe no feriado em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                // A véspera (dia que atende): o Agendar do topo está ligado; o feriado entra pelo campo Dia do formulário.
                await s.IrParaAsync($"/recepcao/agenda?dia={natal.AddDays(-1):yyyy-MM-dd}");
                await p.Locator("[data-acoes-da-pagina] [data-acao=agendar]").ClickAsync();
                await s.EsperarAsync();
                await p.Locator("[data-encaixe]").CheckAsync();   // o encaixe, como a recepção faz no balcão
                await p.Locator("#ag-data").FillAsync(natal.ToString("dd/MM/yyyy", Ajuda.PtBr));
                await p.Locator("#ag-data").PressAsync("Tab");
                var botao = p.Locator("[data-acao=salvar-agendamento]");
                await Expect(botao).ToHaveTextAsync("Encaixar");
                await Expect(p.Locator("[data-feriado-no-formulario]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-feriado-no-formulario]")).ToContainTextAsync("a clínica não atende");
                await Expect(botao).ToBeDisabledAsync();

                s.Passo("o atalho leva ao próximo dia útil e o botão volta");
                await Expect(p.Locator("[data-acao=dia-seguinte]")).ToHaveTextAsync($"Ir para {util:dd/MM}");
                await p.Locator("[data-acao=dia-seguinte]").ClickAsync();
                await Expect(p.Locator("[data-feriado-no-formulario]")).ToHaveCountAsync(0);
                await Expect(botao).ToBeEnabledAsync();
            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>D064 no topo (dossiê 7): no feriado, o Agendar do topo da Agenda fica desligado, com o motivo, e o atalho leva ao
    /// próximo dia útil, onde ele volta a ligar.</summary>
    [FatoDoRoteiro]
    public async Task Agendar_do_topo_no_feriado_fica_desligado_e_leva_ao_proximo_dia_util()
    {
        var (natal, util) = NatalEDiaUtil();
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Dossiê 7 · Agendar do topo no feriado em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync($"/recepcao/agenda?dia={natal:yyyy-MM-dd}");
                var agendar = p.Locator("[data-acoes-da-pagina] [data-acao=agendar]");
                await Expect(agendar).ToBeDisabledAsync();
                var atalho = p.Locator("[data-acao=proximo-dia-util]");
                await Expect(atalho).ToHaveTextAsync($"Ir para {util:dd/MM}");
                var cortado = await TelaCortada.CortadoPelaJanelaAsync(p);
                Assert.True(cortado.Count == 0, $"Em {largura}, o topo da Agenda no feriado saiu da tela: {string.Join(" · ", cortado)}");

                s.Passo("o atalho abre o próximo dia útil");
                await atalho.ClickAsync();
                await Expect(p.Locator("h2.pagina__nav-dia")).ToHaveAttributeAsync("data-dia", util.ToString("yyyy-MM-dd", Ajuda.PtBr));
                await Expect(agendar).ToBeEnabledAsync();
                await Expect(atalho).ToHaveCountAsync(0);
            }, largura, altura, toque: largura < 1024);
        }
    }
}
