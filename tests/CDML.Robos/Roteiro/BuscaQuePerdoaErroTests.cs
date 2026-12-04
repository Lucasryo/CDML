using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (dono, 04/12/2026): a busca de pacientes que perdoa erro de digitação, no Agendar. "Aruda" (faltou um r) não é trecho de
/// nenhum nome: o paciente vem como parecido, com o selo "Nome parecido". O nome certo vem sem o selo. O robô só olha: não escolhe,
/// não agenda e não grava nada (a prévia é uma só para todos os robôs). Dados fictícios da prévia.
/// </summary>
public sealed class BuscaQuePerdoaErroTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Nome_com_letra_faltando_acha_o_paciente_marcado_como_parecido_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Nome_com_letra_faltando_acha_o_paciente_marcado_como_parecido_em_390() => PassarAsync(390, 844);

    private async Task PassarAsync(int largura, int altura)
    {
        await RodarAsync($"Busca que perdoa erro de digitação em {largura}", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/agenda");
            await Ajuda.SairDoFeriadoNaAgendaAsync(p);

            s.Passo("Agendar: a busca do paciente");
            await p.Locator("[data-acoes-da-pagina] [data-acao=agendar]").ClickAsync();
            var guia = Ajuda.GuiaDeAgendar(p);
            await Expect(guia).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var achados = guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option);

            s.Passo("nome com uma letra faltando: o paciente vem com o selo Nome parecido");
            await guia.Locator("#ep-busca").FillAsync("Aruda");
            // O "Has" é relativo à opção: tem de nascer da página. Nascido do guia, leva o seletor do guia junto e nunca casa dentro da opção.
            var parecido = achados.Filter(new() { Has = p.Locator("[data-parecido]") }).Filter(new() { HasText = "Arruda" });
            await Expect(parecido.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(parecido.First.Locator("[data-parecido]")).ToHaveTextAsync("Nome parecido");
            // Sem rolagem de lado: o selo cabe na linha do achado, também no celular.
            Assert.True(await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1"),
                "a busca com o selo não cria rolagem de lado");

            s.Passo("nome certo: o mesmo paciente vem sem o selo");
            await guia.Locator("#ep-busca").FillAsync("Arruda");
            var exato = achados.Filter(new() { HasText = "Arruda" });
            await Expect(exato.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(exato.First.Locator("[data-parecido]")).ToHaveCountAsync(0);
        }, largura, altura);
    }
}
