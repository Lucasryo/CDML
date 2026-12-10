using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (.NET 10): o que o médico digitou e ainda não emitiu volta depois da queda da conexão, sem recarregar a página.
/// O robô abre um atendimento, digita a receita e o pedido de exame (sem emitir), pausa o circuito (o servidor guarda o estado e
/// descarta o circuito, como faz com quem ficou minutos sem rede) e retoma: o Blazor abre um circuito NOVO e a tela devolve o que
/// estava digitado (Design/GuardaDoDigitado). Prova também que, pausado, o aviso bloqueia a tela, e que a página não recarregou.
/// </summary>
public sealed class DigitadoVoltaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Receita = "Paracetamol 750 mg, 1 comprimido de 8 em 8 horas se dor, por 3 dias"; // sem alerta de alergia na semente
    private const string Exame = "Hemograma completo";

    [FatoDoRoteiro]
    public Task Receita_digitada_volta_depois_da_queda_em_1366() => VoltaAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Receita_digitada_volta_depois_da_queda_em_390() => VoltaAsync(390, 844);

    private Task VoltaAsync(int largura, int altura) => RodarAsync($"Digitado volta · {largura}", async s =>
    {
        var p = s.Pagina;
        await p.GotoAsync("/previa/ver-como?perfil=profissional");
        await s.EsperarAsync();
        await s.IrParaAsync("/consultorio");

        s.Passo("abrir um atendimento");
        await Ajuda.AbrirAtendimentoAsync(p, p.Locator("[data-acao=atender-proximo]:not([disabled]), [data-acao=atender]:not([disabled]), [data-acao=atender-sem-chegada]:not([disabled])").First);
        await p.WaitForURLAsync("**/consultorio/atendimento/**");
        await s.EsperarAsync();

        s.Passo("digitar a receita e o exame, sem emitir");
        await p.Locator("#aba-receita").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
        await p.Locator("#at-itens").FillAsync(Receita);
        await p.Locator("#aba-exames").ClickAsync();
        await p.Locator("#at-exame").FillAsync(Exame);
        await p.Locator("#at-exame").PressAsync("Tab"); // o campo grava o valor na tela ao sair dele
        await s.EsperarAsync();
        // A marca fica no campo do circuito ANTIGO: o circuito novo desenha a tela de novo, com um campo novo, sem a marca.
        await p.EvaluateAsync("() => { window.cdmlAntesDaQueda = true; document.querySelector('#at-itens').setAttribute('data-antes-da-queda', ''); }");

        s.Passo("pausar o circuito: o servidor guarda o estado e descarta o circuito");
        (await p.EvaluateAsync<bool>("() => Blazor.pauseCircuit()")).Should().BeTrue("o servidor aceita pausar o circuito");
        await Expect(p.Locator("#components-reconnect-modal")).ToBeVisibleAsync();
        (await p.EvaluateAsync<bool>("() => !!document.querySelector('#at-itens').closest('[inert]')")).Should().BeTrue("pausado, nada atrás do aviso recebe clique");

        s.Passo("retomar: circuito novo com o que estava digitado");
        (await p.EvaluateAsync<bool>("() => Blazor.resumeCircuit()")).Should().BeTrue("o servidor devolve o estado guardado");
        await Expect(p.Locator("#components-reconnect-modal")).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("#at-itens:not([data-antes-da-queda])")).ToHaveValueAsync(Receita, new() { Timeout = 15_000 });
        await Expect(p.Locator("#at-exame")).ToHaveValueAsync(Exame);
        await Expect(p.Locator("#aba-exames")).ToHaveAttributeAsync("aria-selected", "true"); // volta na parte em que estava
        (await p.EvaluateAsync<bool>("() => window.cdmlAntesDaQueda === true")).Should().BeTrue("a página não recarregou: o circuito foi retomado");
        await p.WaitForFunctionAsync("() => document.querySelector('[inert]') === null"); // nada fica bloqueado depois de voltar (a folga é de menos de 1 s)

        s.Passo("a tela retomada grava: emitir a receita");
        await p.Locator("#aba-receita").ClickAsync();
        await p.Locator("[data-acao=gerar-receita]").ClickAsync();
        await p.Locator("[data-flutuante=confirmacao] [data-sim]").ClickAsync(new() { Timeout = 15_000 }); // "Emitir a receita de …?"
        await Expect(p.Locator("[data-acao=imprimir-receita]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("#at-itens")).ToHaveValueAsync(string.Empty);

        // A pausa provocada deixa no console os avisos de conexão do Blazor: são deste robô, não defeito.
        var restantes = (await s.Vigia.ConferirAsync(p))
            .Where(x => !Regex.IsMatch(x, "negotiat|connection|conex|WebSocket|circuit|reconnect|paus|resum", RegexOptions.IgnoreCase))
            .ToList();
        restantes.Should().BeEmpty();
    }, largura, altura, toque: largura < 1024);
}
