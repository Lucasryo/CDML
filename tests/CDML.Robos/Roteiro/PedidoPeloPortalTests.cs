using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O pedido de agendamento pelo portal (dono, 22/11/2026), ponta a ponta na prévia (dados fictícios): o paciente PEDE um horário
/// no portal (sem PIX), a recepção vê o pedido na lista e o bloco na agenda pelo MENU real, aceita (o portal mostra
/// "Confirmado" com o PIX), propõe outro horário a outro pedido e recusa um terceiro com o motivo; a proposta é aceita no
/// portal; o pedido expirado da semente aparece "Expirou". Em 1366, 1024 e 390: rolagem lateral e o que é cortado. Com
/// CDML_CAPTURAS, guarda as capturas.
/// </summary>
public sealed class PedidoPeloPortalTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string SenhaNova = "Portal-Pedido-2026";
    private static readonly (int Largura, int Altura)[] Tamanhos = [(1366, 800), (1024, 768), (390, 844)];

    [FatoDoRoteiro]
    public async Task Pedir_aceitar_propor_recusar_e_o_pix_so_depois_de_aceito()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        var falhas = new List<string>();
        string usuario = string.Empty, senha = string.Empty;

        async Task ConferirAsync(IPage p, int largura, string tela)
        {
            await p.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await p.WaitForTimeoutAsync(300);
            if (pasta is { Length: > 0 })
            {
                Directory.CreateDirectory(pasta);
                // Captura do tamanho da TELA (como a pessoa vê; a página inteira desenhava a barra de abas fixa no meio) e sem os
                // avisos de passos anteriores empilhados por cima (QA de Design, 22/11/2026).
                // O "Fechar" de cada aviso, pelo próprio botão (com pop-out aberto, o véu cobre a pilha e o clique de ponteiro cairia nele).
                await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
                await p.WaitForTimeoutAsync(300);
                await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{tela}.png"), FullPage = false });
            }

            var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
            if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
            if (problemas.Count > 0) falhas.Add($"{largura} {tela}: {string.Join(" · ", problemas)}");
        }

        // Fecha os pop-outs abertos (Esc, um de cada vez) antes do próximo clique na lista.
        async Task FecharTudoAsync(IPage p)
        {
            for (var i = 0; i < 4 && await p.Locator(".sobreposto, .flutua").CountAsync() > 0; i++)
            {
                // Como a pessoa: o "Fechar" do pop-out de cima (no celular, a folha que sobe); sem ele, clicar fora.
                var fechar = p.Locator(".sobreposto [aria-label=Fechar]:not(.veu), .flutua [aria-label=Fechar]").Last;
                if (await fechar.CountAsync() > 0 && await fechar.IsVisibleAsync()) await fechar.ClickAsync();
                else if (await p.Locator(".sobreposto .veu").CountAsync() > 0) await p.Locator(".sobreposto .veu").Last.ClickAsync(new() { Force = true, Position = new() { X = 8, Y = 8 } });
                else await p.Keyboard.PressAsync("Escape");
                await p.WaitForTimeoutAsync(400);
            }
        }

        async Task PeloMenuAsync(Sessao s, string caminho)
        {
            s.Passo($"menu {caminho}");
            await Menu.ClicarAsync(s.Pagina, caminho);
            await s.EsperarAsync();
        }

        // 1) A recepção gera o acesso da Helena (a semente deixa pedidos dela em cada estado).
        await RodarAsync("Pedido pelo portal · o acesso da paciente", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/pacientes");
            // A prévia tem duas "Helena Prado Nunes" (homônimas, de propósito); a dos pedidos é a do celular 90001-0001.
            await p.Locator("#pa-busca").FillAsync("Helena Prado");
            var linha = p.Locator("main tbody tr[data-linha]", new() { HasText = "90001-0001" });
            await Expect(linha.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await linha.First.ClickAsync();
            await s.EsperarAsync();
            await p.Locator(".sobreposto [data-acao=acesso-portal]").First.ClickAsync();
            await s.EsperarAsync();
            await Ajuda.GerarAcessoAoPortalAsync(p);
            usuario = (await p.Locator("[data-acesso-gerado] [data-usuario]").InnerTextAsync()).Trim();
            senha = (await p.Locator("[data-acesso-gerado] [data-senha]").InnerTextAsync()).Trim();
        });

        // O portal num contexto próprio (sessão do paciente), na largura pedida.
        var primeira = true;
        async Task<(IBrowserContext C, IPage P)> PortalAsync(int largura, int altura)
        {
            var contexto = await Ambiente.Navegador.NewContextAsync(new()
            {
                BaseURL = Ambiente.Servidor.Endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo",
                ViewportSize = new() { Width = largura, Height = altura }, HasTouch = largura < 1024, IsMobile = largura < 768,
            });
            var p = await contexto.NewPageAsync();
            await p.GotoAsync("/portal/entrar");
            await p.Locator("#pe-usuario").FillAsync(usuario);
            await p.Locator("#pe-senha").FillAsync(primeira ? senha : SenhaNova);
            await p.Locator("form.portal__formulario button[type=submit]").ClickAsync();
            if (primeira)
            {
                await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/portal/nova-senha"));
                await p.Locator("#pn-nova").FillAsync(SenhaNova);
                await p.Locator("#pn-confirmacao").FillAsync(SenhaNova);
                await p.Locator("form.portal__formulario button[type=submit]").ClickAsync();
                primeira = false;
            }

            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/portal(\\?.*)?$"));
            await p.GotoAsync("/portal/consultas");
            return (contexto, p);
        }

        // 2) O paciente pede um horário (1366): sem PIX; "Aguardando a clínica confirmar". Guarda o que pediu (dia, hora e
        // profissional) para a recepção aceitar ESTE pedido, não o da semente (v88, sábado 03h30: o .Last pegou o da semente).
        var pedidoDoRobo = string.Empty;
        var profissionalDoRobo = string.Empty;
        {
            var (c, p) = await PortalAsync(1366, 800);
            await using var _ = c;
            await Expect(p.Locator("[data-meus-pedidos]")).ToBeVisibleAsync();
            if (await p.Locator("[data-pedido][data-estado=Expirado]").CountAsync() == 0) falhas.Add("O pedido expirado da semente não aparece como Expirou");
            var prof = await p.Locator("#pc-prof option").First.GetAttributeAsync("value");
            var dia = Ajuda.Hoje.AddDays(2);
            for (var i = 0; i < 10; i++, dia = dia.AddDays(1))
            {
                if (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                await p.GotoAsync($"/portal/consultas?profissional={prof}&dia={dia:yyyy-MM-dd}#marcar");
                if (await p.Locator(".portal__horario").CountAsync() > 0) break;
            }

            await ConferirAsync(p, 1366, "portal-pedir");
            var horario = p.Locator(".portal__horario").First;
            pedidoDoRobo = $"{dia:dd/MM/yyyy} · {(await horario.InnerTextAsync()).Trim()}";
            profissionalDoRobo = (await p.Locator("#pc-prof option:checked").InnerTextAsync()).Split('·')[0].Trim();
            await horario.ClickAsync();
            await Expect(p.Locator("[data-pedido-enviado]")).ToBeVisibleAsync();
            await ConferirAsync(p, 1366, "portal-pedido-enviado");
            if (await p.Locator("[data-pedido-enviado] [data-pix]").CountAsync() > 0) falhas.Add("O PIX apareceu antes de a clínica aceitar");
        }

        // 3) A recepção, pelo menu: a lista, a decisão, o bloco na agenda; aceita, propõe e recusa (1366).
        await RodarAsync("Pedido pelo portal · a recepção decide", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=recepcao");
            await s.EsperarAsync();
            s.Passo("Agenda › Pedidos do portal"); await Ajuda.PelaPortaAsync(s.Pagina, "Recepção", ["Agenda"], "agenda", "Pedidos do portal"); await s.EsperarAsync();
            await Expect(p.Locator("main tr[data-pedido]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await ConferirAsync(p, 1366, "recepcao-pedidos-lista");

            // Aceitar o pedido que a Helena acabou de fazer: o dia, a hora e o profissional que o robô pediu (a lista ordena pelo
            // prazo; o "último da Helena" era às vezes o da semente).
            var daHelena = p.Locator("main tr[data-pedido]", new() { HasText = "Helena" })
                .Filter(new() { HasText = pedidoDoRobo }).Filter(new() { HasText = profissionalDoRobo });
            await Expect(daHelena).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await daHelena.ClickAsync();
            var janela = p.Locator(".sobreposto .modal");
            await Expect(janela.Locator("[data-pedido-do-portal]")).ToBeVisibleAsync();
            await ConferirAsync(p, 1366, "recepcao-pedido-decisao");
            await janela.Locator("[data-acao=aceitar]").ClickAsync();
            await s.EsperarAsync();
            // A recusa da regra (bloqueio, conflito) aparece no pop-out e o pedido continua esperando: falha aqui, com a frase.
            if (await janela.Locator("[data-erro-aceitar]").CountAsync() > 0)
                Assert.Fail("A recepção não conseguiu aceitar o pedido: " + await janela.Locator("[data-erro-aceitar]").InnerTextAsync());
            await FecharTudoAsync(p);

            // Propor outro horário ao pedido de outra paciente.
            var outro = p.Locator("main tr[data-pedido][data-estado=Pendente]", new() { HasNotText = "Helena" });
            if (await outro.CountAsync() > 0)
            {
                await outro.First.ClickAsync();
                await p.Locator(".sobreposto [data-acao=propor]").ClickAsync();
                await Expect(p.Locator("#proposta-hora")).ToBeVisibleAsync();
                // O dia sugerido pode não ter mais horário livre (CI à noite, v82): a recepção passa para o dia seguinte, até uma semana.
                var dia = DateOnly.ParseExact(await p.Locator("#proposta-dia").InputValueAsync(), "dd/MM/yyyy", Ajuda.PtBr);
                for (var tentativa = 1; tentativa <= 7 && await p.Locator("#proposta-hora option").CountAsync() < 2; tentativa++)
                {
                    dia = dia.AddDays(1);
                    await p.Locator("#proposta-dia").FillAsync(dia.ToString("dd/MM/yyyy", Ajuda.PtBr));
                    await p.Locator("#proposta-dia").PressAsync("Tab");
                    await s.EsperarAsync();
                }
                await p.Locator("#proposta-hora").SelectOptionAsync(new SelectOptionValue { Index = 1 });
                await p.Locator("#proposta-recado").FillAsync("Às 14h a doutora atende (robô, fictício)");
                await ConferirAsync(p, 1366, "recepcao-propor");
                await p.Locator("[data-acao=confirmar-proposta]").ClickAsync();
                await s.EsperarAsync();
                await FecharTudoAsync(p);
            }
            else
            {
                falhas.Add("Sem pedido de outra paciente para propor");
            }

            // Recusar o pedido que sobrou da Helena (o da semente), com o motivo.
            var sobra = p.Locator("main tr[data-pedido][data-estado=Pendente]");
            if (await sobra.CountAsync() > 0)
            {
                await sobra.First.ClickAsync();
                await p.Locator(".sobreposto [data-acao=recusar]").ClickAsync();
                await p.Locator("[data-campo-motivo]").FillAsync("A doutora estará em congresso (robô, fictício)");
                await ConferirAsync(p, 1366, "recepcao-recusar");
                await p.Locator("[data-acao=confirmar-recusa]").ClickAsync();
                await s.EsperarAsync();
                await FecharTudoAsync(p);
            }

            await PeloMenuAsync(s, "Recepção > Agenda");
            var bloco = p.Locator("main [data-pedido-portal]");
            // Anda dia a dia esperando a grade de cada dia (a anterior fica à vista enquanto o próximo é lido; contar nela pulava o
            // dia do bloco no CI lento, v86 sexta 17h).
            if (!await Ajuda.NaAgendaAteAcharAsync(p, bloco)) falhas.Add("O bloco \"Pedido do portal\" não apareceu na agenda");
            else
            {
                // O bloco do pedido no meio da tela (a captura é do tamanho da tela; embaixo, ele saía cortado).
                await bloco.First.EvaluateAsync("b => b.scrollIntoView({ block: 'center' })");
                await ConferirAsync(p, 1366, "recepcao-agenda-bloco");
            }
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, 1366, 800, false);

        // 4) As telas da recepção em 1024 e 390 (só ver: nada muda), pelo menu.
        foreach (var (largura, altura) in Tamanhos.Where(t => t.Largura != 1366))
        {
            await RodarAsync($"Pedido pelo portal · recepção em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                s.Passo("Agenda › Pedidos do portal"); await Ajuda.PelaPortaAsync(s.Pagina, "Recepção", ["Agenda"], "agenda", "Pedidos do portal"); await s.EsperarAsync();
                await p.Locator("main [role=tab]", new() { HasText = "Todos" }).First.ClickAsync();
                await Expect(p.Locator("main tr[data-pedido]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync(p, largura, "recepcao-pedidos-lista");
                await p.Locator("main tr[data-pedido]").First.ClickAsync();
                await Expect(p.Locator(".sobreposto [data-pedido-do-portal]")).ToBeVisibleAsync();
                await ConferirAsync(p, largura, "recepcao-pedido-decisao");
                await FecharTudoAsync(p);
                await PeloMenuAsync(s, "Recepção > Agenda");
                var bloco = p.Locator("main [data-pedido-portal]");
                if (await Ajuda.NaAgendaAteAcharAsync(p, bloco)) await bloco.First.EvaluateAsync("b => b.scrollIntoView({ block: 'center' })");
                await ConferirAsync(p, largura, "recepcao-agenda-bloco");
                await p.GotoAsync("/previa/ver-como?perfil=master");
            }, largura, altura, largura < 1024);
        }

        // 5) O portal depois: o aceito com o PIX, a proposta da semente aceita pelo paciente, e os estados, em cada largura.
        foreach (var (largura, altura) in Tamanhos)
        {
            var (c, p) = await PortalAsync(largura, altura);
            await using var _ = c;
            await Expect(p.Locator("[data-pedido][data-estado=Aceito]").First).ToBeVisibleAsync();
            if (await p.Locator("[data-pedido][data-estado=Aceito] [data-pix], [data-pedido][data-estado=Aceito] [data-pagamento-do-pedido]").CountAsync() == 0)
                falhas.Add($"{largura}: o pedido aceito não mostra o pagamento");
            // A captura é do tamanho da tela: rola até "Meus pedidos" (os estados), com o topo fixo do portal fora do caminho.
            await p.EvaluateAsync("() => { const h = document.querySelector('#pc-pedidos'); if (h) { h.scrollIntoView({ block: 'start' }); window.scrollBy(0, -80); } }");
            await ConferirAsync(p, largura, "portal-estados");
            await p.EvaluateAsync("() => window.scrollTo(0, 0)");
            if (largura == 390 && await p.Locator("[data-acao=aceitar-proposta]").CountAsync() > 0)
            {
                await p.Locator("[data-acao=aceitar-proposta]").First.ClickAsync();
                await Expect(p.Locator("[data-resposta-proposta]")).ToBeVisibleAsync();
                await ConferirAsync(p, largura, "portal-proposta-aceita");
            }
        }

        Assert.True(falhas.Count == 0, "Pedido pelo portal com problema:\n" + string.Join("\n", falhas));
    }
}
