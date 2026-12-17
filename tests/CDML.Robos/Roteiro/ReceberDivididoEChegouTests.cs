using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Teste de uso 01/12, pelo menu real, em 1366, 768 e 390. U5: na Recepção do dia só um "Chegou" é botão cheio. U4: no receber
/// da chegada, a forma liga em 1 clique e já vem com o que falta; o resumo (com o troco) fica à direita, à vista, e o pé do
/// Receber não cobre nada. Prova negativa: com o dinheiro desligado, o troco some do resumo.
/// </summary>
public sealed class ReceberDivididoEChegouTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, true);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    /// <summary>
    /// v117 (Qualidade, Q14): no detalhe da linha, a 1024×768, Receber › Dividir escondia as formas e o que falta atrás do pé preso
    /// (pix conferido + duas ações). Agora as formas da divisão e o "falta" ficam à vista, fora do pé, e o Receber continua na tela.
    /// </summary>
    private static readonly string[] AlvosDoDividir = ["[data-dividir] .balcao-parte:last-of-type", "[data-falta]"];

    [FatoDoRoteiro]
    public Task No_detalhe_a_1024x768_o_dividir_mostra_as_formas_e_o_que_falta() => RodarAsync("Roteiro · dividir no detalhe (1024×768)", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            await Expect(p.Locator("[data-acao-rapida=chegada]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("o nome de um particular a receber abre o detalhe com o receber da chegada → Dividir");
            var linha = p.Locator("tbody tr").Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).Filter(new() { Has = p.Locator("[data-acao-rapida=receber]") })
                .Filter(new() { HasNot = p.Locator("[data-acao=escolher-o-tipo]") }).Filter(new() { HasNotText = Reservados.Marca }).First;
            await linha.Locator("[data-paciente]").ClickAsync();
            await Ajuda.ParticularSePerguntarAsync(p);
            var receber = p.Locator("[data-receber-na-chegada]");
            await Expect(receber).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await receber.Locator("[data-acao=dividir]").ClickAsync();
            await Expect(receber.Locator("[data-dividir]")).ToBeVisibleAsync();

            s.Passo("a última forma da divisão e o \"falta\" ficam à vista, fora do pé");
            foreach (var alvo in AlvosDoDividir)
            {
                await receber.Locator(alvo).First.ScrollIntoViewIfNeededAsync();
                var coberto = await p.EvaluateAsync<bool>("""
                    (seletor) => {
                      const raiz = document.querySelector('[data-receber-na-chegada]');
                      const pe = raiz.querySelector('[data-pe-do-receber]').getBoundingClientRect();
                      const t = raiz.querySelector(seletor).getBoundingClientRect();
                      return !(t.bottom <= pe.top || t.top >= pe.bottom || t.right <= pe.left || t.left >= pe.right);
                    }
                    """, alvo);
                coberto.Should().BeFalse($"{alvo} não fica atrás do pé do Receber");
            }
            await receber.Locator("[data-acao=receber]").ScrollIntoViewIfNeededAsync();
            await Expect(receber.Locator("[data-acao=receber]")).ToBeVisibleAsync();
            await s.ConferirAsync("receber dividido no detalhe (1024x768)");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: 1024, altura: 768, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · receber dividido e um Chegou cheio ({largura})", async s =>
    {
        var p = s.Pagina;
        // A prévia é uma só para todos os robôs: o "ver como" volta ao Master no fim (outros robôs, como o
        // RoteiroDaRecepcaoTests.Particular_chega_paga, contam com ele; rodados juntos, falhavam).
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            // v120 (lição 111): em toda largura pelo IrAsync, que espera a tela do menu assentar. No tablet e no celular era só o clique:
            // o "Chegou" visível ainda era o da Recepção de antes do clique, e as contas abaixo pegavam a lista sendo trocada.
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            await Expect(p.Locator("[data-acao-rapida=chegada]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("U5: um Chegou cheio só; os outros em contorno");
            // As três contas numa leitura só da página (antes, três leituras: a tela que se redesenha entre elas dava "0 em contorno").
            await Expect(p.Locator("[data-acao-rapida=chegada].botao--principal")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            var botoes = await p.EvaluateAsync<int[]>("""
                () => {
                  const todos = [...document.querySelectorAll('[data-acao-rapida=chegada]')];
                  return [todos.length, todos.filter(b => b.classList.contains('botao--principal')).length,
                          todos.filter(b => b.classList.contains('botao--secundario')).length];
                }
                """);
            botoes[1].Should().Be(1, "um Chegou cheio só");
            botoes[2].Should().Be(botoes[0] - 1, "prova negativa: os outros Chegou existem e ficam em contorno");

            s.Passo("Chegou de um particular a receber → Próximo: receber → Dividir");
            var linha = p.Locator("tbody tr, [data-linha]").Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).Filter(new() { Has = p.Locator("[data-acao-rapida=receber]") })
                .Filter(new() { HasNot = p.Locator("[data-acao=escolher-o-tipo]") }).Filter(new() { HasNotText = Reservados.Marca }).First;   // com preço: o "escolher o tipo" (sem preço) não tem o que dividir, e a ordem dos dois muda com a hora
            await linha.Locator("[data-acao-rapida=chegada]").ClickAsync();
            var fluxo = p.Locator("[data-fluxo=fluxo-chegada]");
            await Expect(fluxo).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Ajuda.ParticularSePerguntarAsync(p);   // v109: com carteirinha no cadastro, a chegada pergunta como vai pagar
            await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(fluxo).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });
            var receber = fluxo.Locator("[data-resumo-ao-lado]");
            await Expect(receber).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await receber.Locator("[data-acao=dividir]").ClickAsync();
            await Expect(receber.Locator("[data-dividir]")).ToBeVisibleAsync();

            s.Passo("U4: desliga as formas da divisão e liga só o Dinheiro: 1 clique, já com o que falta");
            // Uma por vez, esperando a lista das ligadas encolher: o AllAsync devolvia "a 2ª ligada", que deixa de existir quando a
            // 1ª desliga (com duas formas ligadas o robô estourava o prazo sem defeito na tela).
            var ligadas = receber.Locator("[data-usar][aria-pressed=true]");
            for (var n = await ligadas.CountAsync(); n > 0; n--)
            {
                await ligadas.First.ClickAsync();
                await Expect(ligadas).ToHaveCountAsync(n - 1);
            }
            await receber.Locator("[data-usar=dinheiro]").ClickAsync();
            await Expect(receber.Locator("[data-usar=dinheiro]")).ToHaveAttributeAsync("aria-pressed", "true");
            await Expect(receber.Locator("[data-falta]")).ToHaveTextAsync("As formas fecham o total.");

            s.Passo("o valor entregue: o troco aparece no resumo, à vista, e o pé do Receber não cobre o troco");
            await receber.Locator("#rb-entregue").FillAsync("500,00");
            await receber.Locator("#rb-entregue").PressAsync("Tab");
            var troco = receber.Locator("[data-lado-do-receber] [data-resumo=troco]");
            await Expect(troco).ToBeVisibleAsync(new() { Timeout = 5_000 });
            await Expect(receber.Locator("[data-lado-do-receber] [data-acao=receber]")).ToBeVisibleAsync();
            var cobre = await p.EvaluateAsync<bool>("""
                () => {
                  const pe = document.querySelector('[data-lado-do-receber] [data-pe-do-receber]').getBoundingClientRect();
                  const t = document.querySelector('[data-troco]').getBoundingClientRect();
                  return !(t.bottom <= pe.top || t.top >= pe.bottom || t.right <= pe.left || t.left >= pe.right);
                }
                """);
            cobre.Should().BeFalse("o pé do Receber não cobre o troco da forma");

            s.Passo("prova negativa: desligado o Dinheiro, o troco sai do resumo");
            await receber.Locator("[data-usar=dinheiro]").ClickAsync();
            await Expect(troco).ToHaveCountAsync(0);
            await s.ConferirAsync($"receber dividido ({largura})");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);
}
