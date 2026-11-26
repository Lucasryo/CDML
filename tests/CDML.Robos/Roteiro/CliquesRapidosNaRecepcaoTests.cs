using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Teste de uso 24/11 (achado R2 na homologação): o circuito Blazor caía sob uso rápido da recepção. O Servidor viu que o
/// log da homologação não tinha exceção de circuito e que as quedas batiam com reinícios/deploys do servidor durante o teste.
/// Este robô reproduz os MESMOS cliques rápidos (abrir e fechar os pop-outs de Agendar e de Receber, trocar de aba) na prévia
/// local, onde NÃO há deploy no meio. Se o circuito cair aqui, é código (o Vigia pega "Algo falhou", a reconexão perdida e a
/// exceção no registro do servidor, com a pilha); se não cair, confirma que o R2 é infraestrutura, não a recepção.
/// Vira teste do CI: "cliques rápidos não derrubam o circuito".
/// </summary>
public sealed class CliquesRapidosNaRecepcaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] AbasDaAgenda = ["Semana", "Dia", "Lista de espera", "Dia"];
    private static readonly string[] AbasDaMesa = ["Linha do tempo", "Retornos", "Profissionais", "Linha do tempo"];
    private static readonly string[] TelasDaRecepcao = ["/recepcao/pacientes", "/recepcao/caixa", "/recepcao/agenda", "/recepcao", "/recepcao/mesa", "/recepcao/pendencias", "/recepcao"];

    [FatoDoRoteiro]
    public Task Cliques_rapidos_na_recepcao_nao_derrubam_o_circuito() => RodarAsync("Cliques rápidos · recepção", async s =>
    {
        var p = s.Pagina;

        // 1) Agenda: abrir e fechar o pop-out de Agendar em sequência, sem esperar a tela assentar entre um e outro.
        await s.IrParaAsync("/recepcao/agenda");
        await Ajuda.SairDoFeriadoNaAgendaAsync(p);
        var slots = p.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Agendar com ") });
        var quantosSlots = await slots.CountAsync();
        for (var i = 0; i < 12 && quantosSlots > 0; i++)
        {
            await slots.Nth(i % quantosSlots).ClickAsync();
            var janela = Ajuda.Janela(p, "Agendar");
            await Expect(janela).ToBeVisibleAsync(new() { Timeout = 5000 });
            await janela.GetByRole(AriaRole.Button, new() { Name = "Cancelar", Exact = true }).ClickAsync();
            await Expect(janela).ToBeHiddenAsync(new() { Timeout = 5000 });
            await s.ConferirAsync($"abre/fecha Agendar {i + 1}");
        }

        // 2) Trocar de aba da agenda rapidamente (Dia/Semana/Lista de espera).
        foreach (var aba in AbasDaAgenda)
        {
            var t = p.GetByRole(AriaRole.Tab, new() { NameRegex = new Regex("^" + Regex.Escape(aba)) });
            if (await t.CountAsync() > 0)
            {
                await t.First.ClickAsync();
                await s.ConferirAsync($"aba agenda {aba}");
            }
        }

        // 3) Recepção do dia: abrir e fechar o pop-out de Receber rápido; depois, as abas da Mesa do dia.
        await s.IrParaAsync("/recepcao");
        var receber = p.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Receber de ") });
        var quantosReceber = await receber.CountAsync();
        for (var i = 0; i < 8 && quantosReceber > 0; i++)
        {
            await receber.Nth(i % quantosReceber).ClickAsync();
            var janela = p.Locator("[role=dialog], [role=alertdialog]").First;
            await Expect(janela).ToBeVisibleAsync(new() { Timeout = 5000 });
            // fecha pelo X (o Cancelar... dessa janela cancela o agendamento, não fecha)
            await janela.GetByRole(AriaRole.Button, new() { Name = "Fechar" }).First.ClickAsync();
            await Expect(janela).ToBeHiddenAsync(new() { Timeout = 5000 });
            await s.ConferirAsync($"abre/fecha Receber {i + 1}");
        }

        // A Recepção do dia é uma lista só (26/11/2026): as abas rápidas agora são as da Mesa do dia.
        await s.IrParaAsync("/recepcao/mesa");
        foreach (var aba in AbasDaMesa)
        {
            var t = p.GetByRole(AriaRole.Tab, new() { NameRegex = new Regex("^" + Regex.Escape(aba)) });
            if (await t.CountAsync() > 0)
            {
                await t.First.ClickAsync();
                await s.ConferirAsync($"aba da mesa {aba}");
            }
        }

        // 4) Ida e volta rápida entre telas da recepção, o padrão que mais derrubava (1ª navegação depois de carregar).
        foreach (var tela in TelasDaRecepcao)
        {
            await s.IrParaAsync(tela);
            await s.ConferirAsync($"navegou para {tela}");
        }
    });
}
