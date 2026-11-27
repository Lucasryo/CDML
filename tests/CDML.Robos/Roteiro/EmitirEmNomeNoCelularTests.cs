using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Rodada v84, o defeito do print do dono (27/11/2026): no celular, no pop-out "Documentos de &lt;paciente&gt;", o botão "Emitir em nome
/// de &lt;NOME LONGO&gt;" passava da tela e espremia o aviso (uma palavra por linha). O robô entra como Master por Consultório › Documentos,
/// abre um paciente e, com o nome do profissional esticado para um nome longo em MAIÚSCULAS (a prévia só tem nomes curtos; a medida é do
/// CSS), confere: o botão cabe na tela e na largura do aviso, o nome quebra dentro do botão e o texto do aviso não fica espremido.
/// </summary>
public sealed class EmitirEmNomeNoCelularTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string NomeLongo = "DRA. MARIA APARECIDA DOS SANTOS FIGUEIREDO DE ALBUQUERQUE CAVALCANTI";

    [FatoDoRoteiro]
    public Task Botao_emitir_em_nome_com_nome_longo_cabe_em_360() => PassarAsync(360, 780);

    [FatoDoRoteiro]
    public Task Botao_emitir_em_nome_com_nome_longo_cabe_em_390() => PassarAsync(390, 844);

    [FatoDoRoteiro]
    public Task Botao_emitir_em_nome_com_nome_longo_cabe_em_428() => PassarAsync(428, 926);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"v84 · Emitir em nome (nome longo) em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Consultório", "Documentos");

        s.Passo("abrir os documentos de um paciente (o Master vê o aviso e o botão Emitir em nome)");
        var botao = p.Locator("[data-acao=emitir-em-nome]");
        var linhas = p.Locator("main tbody tr[data-paciente]");
        await Expect(linhas.First).ToBeVisibleAsync(new() { Timeout = 20_000 });
        for (var i = 0; i < Math.Min(5, await linhas.CountAsync()) && !await botao.First.IsVisibleAsync(); i++)
        {
            if (i > 0) await Ajuda.FecharDetalheAsync(p);
            await linhas.Nth(i).ClickAsync();
            await s.EsperarAsync();
            await p.WaitForTimeoutAsync(400); // a entrada do pop-out
        }

        await Expect(botao.First).ToBeVisibleAsync(new() { Timeout = 10_000 });

        s.Passo($"o nome do profissional esticado: {NomeLongo}");
        await botao.First.EvaluateAsync(
            """
            (b, nome) => {
              const aviso = b.closest('.aviso');
              const nos = [...b.childNodes].filter(n => n.nodeType === 3 && n.textContent.trim().length > 0);
              nos.forEach((n, i) => n.textContent = i === nos.length - 1 ? 'Emitir em nome de ' + nome : '');
              const texto = aviso && aviso.querySelector('.aviso__texto');
              if (texto) texto.textContent = nome + ' assina os documentos de PACIENTE FICTÍCIA DO ROBÔ COM NOME BEM COMPRIDO.';
            }
            """, NomeLongo);
        await p.WaitForTimeoutAsync(200);

        var m = System.Text.Json.JsonSerializer.Deserialize<Medida>(await botao.First.EvaluateAsync<string>(
            """
            b => {
              const aviso = b.closest('.aviso'), texto = aviso.querySelector('.aviso__texto');
              const rb = b.getBoundingClientRect(), ra = aviso.getBoundingClientRect(), rt = texto.getBoundingClientRect();
              const linha = parseFloat(getComputedStyle(texto).lineHeight) || 20;
              return JSON.stringify({ janela: document.documentElement.clientWidth, botaoEsq: rb.left, botaoDir: rb.right, botaoLarg: rb.width, botaoAlt: rb.height,
                       avisoEsq: ra.left, avisoDir: ra.right, avisoLarg: ra.width, textoLarg: rt.width, textoLinhas: Math.round(rt.height / linha),
                       transborda: b.scrollWidth > b.clientWidth + 1 });
            }
            """), Json)!;

        s.Passo($"medidas: botão {m.BotaoLarg:0}×{m.BotaoAlt:0} de {m.BotaoEsq:0} a {m.BotaoDir:0}; aviso {m.AvisoLarg:0}; texto {m.TextoLarg:0} px em {m.TextoLinhas} linhas");
        m.BotaoDir.Should().BeLessThanOrEqualTo(m.Janela + 0.5, "o botão não passa da tela");
        m.BotaoEsq.Should().BeGreaterThanOrEqualTo(m.AvisoEsq - 0.5, "o botão fica dentro do aviso");
        m.BotaoDir.Should().BeLessThanOrEqualTo(m.AvisoDir + 0.5, "o botão fica dentro do aviso");
        m.Transborda.Should().BeFalse("o nome longo quebra em linhas dentro do botão, sem passar da borda");
        m.BotaoLarg.Should().BeGreaterThanOrEqualTo(m.AvisoLarg * 0.75, "no celular o botão vai embaixo, em largura total");
        m.BotaoAlt.Should().BeGreaterThanOrEqualTo(44, "o alvo de toque do botão");
        m.TextoLarg.Should().BeGreaterThanOrEqualTo(m.AvisoLarg * 0.6, "o texto do aviso usa a largura toda, não fica espremido ao lado do botão");
        m.TextoLinhas.Should().BeLessThanOrEqualTo(8, "uma palavra por linha era o defeito do print");

        var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
        problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
        problemas.Should().BeEmpty("o pop-out inteiro cabe em {0}", largura);
        await s.ConferirAsync($"Emitir em nome com nome longo em {largura}");
    }, largura, altura, toque: true);

    private static readonly System.Text.Json.JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record Medida(double Janela, double BotaoEsq, double BotaoDir, double BotaoLarg, double BotaoAlt, double AvisoEsq, double AvisoDir,
        double AvisoLarg, double TextoLarg, int TextoLinhas, bool Transborda);
}
