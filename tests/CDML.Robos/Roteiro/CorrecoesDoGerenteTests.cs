using CDML.Robos.Apoio;
using static CDML.Robos.Roteiro.ProfissionalDuplicadoTests;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"). Na Recepção do dia, pelo menu real, em 1366, 1024 e 390, como Master: o
/// detalhe de quem passou do horário traz "Corrigir atendimento…"; o pop-out mostra o que acontece e, sem o motivo, não corrige; o
/// "Marcar o dia como atendido…" do alto lista os profissionais com horários por atender. No computador, a correção vai até o
/// fim (o horário fica atendido); nas outras larguras fecha sem gravar, porque a prévia é uma só para todos os robôs. A recepção
/// não vê nenhuma das duas ações (prova negativa). Dados fictícios. Com CDML_CAPTURAS, guarda as telas.
/// </summary>
public sealed class CorrecoesDoGerenteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · correções do gerente ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("como Recepção, a tela não oferece as correções (prova negativa)");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await AbrirARecepcaoAsync(s, largura);
            await Expect(p.Locator("[data-linha]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-acao=corrigir-o-dia]")).ToHaveCountAsync(0);

            s.Passo("como Master: Marcar o dia como atendido lista os profissionais; sem o motivo não marca");
            await s.IrParaAsync("/previa/ver-como?perfil=master");
            await AbrirARecepcaoAsync(s, largura);
            var doDia = p.Locator("[data-acao=corrigir-o-dia]");
            await Expect(doDia).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await SemSobraAsync(p, doDia, "o Marcar o dia como atendido");
            await doDia.ClickAsync();
            var dia = p.Locator("[data-flutuante=corrigir-o-dia]");
            await Expect(dia.Locator("[data-corrigir-o-dia]")).ToBeVisibleAsync();
            await dia.Locator("#cd-profissional").ClickAsync();
            await dia.Locator("[id^=cd-profissional-op-]").First.ClickAsync();
            await Expect(dia.Locator("[data-acao=marcar-o-dia]")).ToContainTextAsync("Marcar ");
            await dia.Locator("[data-acao=marcar-o-dia]").ClickAsync();
            await Expect(dia).ToContainTextAsync("Diga o motivo da correção");
            await SemSobraAsync(p, dia.Locator("[data-acao=marcar-o-dia]"), "o botão de marcar o dia");
            await s.ConferirAsync($"marcar o dia ({largura})");
            await CapturarAsync(p, $"v111-marcar-o-dia-{largura}.png");
            await p.Keyboard.PressAsync("Escape");
            await Expect(dia).ToHaveCountAsync(0);

            s.Passo("o detalhe de quem passou do horário traz Corrigir atendimento; o pop-out diz o que acontece e pede o motivo");
            // A prévia é uma só: o Lucas (convênio) fica para o PerguntaDoPagamentoTests, que precisa dele ainda sem chegada.
            var comFalta = p.Locator("[data-linha]").Filter(new() { Has = p.Locator("[data-acao-rapida=falta]"), HasNotText = "Pacote" })
                .Filter(new() { HasNotText = "Lucas Henrique Barros" }).Last;
            if (!await FaltaNoRelogio.HaQuemPassouDoHorarioAsync(s, comFalta)) return;   // de manhã cedo ninguém passou do horário (lição 17)
            await Expect(comFalta).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var paciente = (await comFalta.Locator("[data-paciente]").InnerTextAsync()).Trim();
            var linha = p.Locator("[data-linha]").Filter(new() { Has = p.Locator("[data-paciente]", new() { HasTextString = paciente }) }).First;
            await linha.Locator("[data-paciente]").ClickAsync();
            var corrigir = p.Locator("[data-acao=correcao-do-gerente]");
            // No celular o pé do detalhe mostra só a ação principal: as outras ficam em "Mais ações" (D014).
            await Expect(corrigir).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            if (!await corrigir.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
            await Expect(corrigir).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await corrigir.ClickAsync();
            var popout = p.Locator("[data-flutuante=correcao-do-gerente]");
            await Expect(popout.Locator("[data-o-que-acontece]")).ToContainTextAsync("Fica como atendido");
            await Expect(popout).ToContainTextAsync(paciente);
            await popout.Locator("[data-acao=corrigir]").ClickAsync();
            await Expect(popout).ToContainTextAsync("Diga o motivo da correção");
            await SemSobraAsync(p, popout.Locator("[data-acao=corrigir]"), "o botão de corrigir");
            await s.ConferirAsync($"corrigir atendimento ({largura})");
            await CapturarAsync(p, $"v111-corrigir-{largura}.png");

            if (largura < 1366)
            {
                await p.Keyboard.PressAsync("Escape");
                await Expect(popout).ToHaveCountAsync(0);
                await Expect(linha.Locator("[data-acao-rapida=falta]")).ToBeVisibleAsync();
                return;
            }

            s.Passo("com o motivo, o horário fica atendido e a linha perde o Chegou e o Faltou");
            await popout.Locator("#cg-motivo").FillAsync("Evolução feita no papel");
            await popout.Locator("[data-acao=corrigir]").ClickAsync();
            await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(linha.Locator("[data-acao-rapida=falta]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(linha).ToHaveAttributeAsync("data-situacao", "atendido");
            await s.ConferirAsync($"atendido fora do sistema ({largura})");
            await CapturarAsync(p, $"v111-corrigido-{largura}.png");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);

    private static async Task AbrirARecepcaoAsync(Sessao s, int largura)
    {
        if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(s.Pagina, "Recepção > Recepção do dia");
    }
}
