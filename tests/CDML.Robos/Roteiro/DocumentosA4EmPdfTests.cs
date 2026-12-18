using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A prova dos documentos A4 (dono, 23/11/2026: "documento de verdade, não página da web impressa"): o robô abre cada folha da
/// recepção, do financeiro, do portal e do consultório pelo caminho real da prévia (dados fictícios) e gera o PDF como o navegador
/// imprime (page.pdf, A4, preferCSSPageSize). Em cada uma confere, no que vai ao papel: nada da moldura do app (menu, barras,
/// "Início", abas do portal), nada do endereço e nada de "de 1" da paginação da tela; o timbre com a clínica; o @page A4 com o pé
/// "Página X de Y" só quando há mais de uma página, e sem "Impresso por" (dono, 02/12/2026). Um caso tem 2 páginas ou mais (várias evoluções). Com CDML_DOCUMENTOS_A4, guarda cada PDF ali (&lt;tipo&gt;.pdf).
/// </summary>
public sealed partial class DocumentosA4EmPdfTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] Moldura = ["Início", "Menu", "Pular para", "Prévia · ver como", "Minha conta", "Voltar aos documentos", "Imprimir ou salvar em PDF"];

    private readonly List<string> _falhas = [];

    [FatoDoRoteiro]
    public async Task Folhas_da_recepcao_saem_como_documento_A4()
    {
        await RodarAsync("Documentos A4 · recepção", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();

            s.Passo("comprovante de pagamento (Caixa do balcão › Reimprimir)");
            await PeloMenuAsync(s, "/recepcao/caixa");
            await AcharNasLinhasAsync(s, "main tbody tr", "a[href*='recepcao/comprovante/']");
            await AbrirAsync(s, p.Locator("a[href*='recepcao/comprovante/']").First, "comprovante-de-pagamento");

            s.Passo("declaração de comparecimento (Recepção do dia › paciente que chegou)");
            await PeloMenuAsync(s, "/recepcao");
            await s.EsperarAsync();
            await AcharNasLinhasAsync(s, "main tbody tr:has([data-slot=chegada] [data-feito])", "a[href*='recepcao/declaracao/']");
            await AbrirAsync(s, p.Locator("a[href*='recepcao/declaracao/']").First, "declaracao-de-comparecimento");

            s.Passo("comprovante do agendamento (Agenda › horário marcado)");
            await PeloMenuAsync(s, "/recepcao/agenda");
            await AcharNasLinhasAsync(s, "main [data-agendamento]:is([data-situacao=agendado], [data-situacao=confirmado])", "a[href*='/comprovante'][href*='recepcao/agendamento/']");
            await AbrirAsync(s, p.Locator("a[href*='/comprovante'][href*='recepcao/agendamento/']").First, "comprovante-do-agendamento");

            // v89 (dono, ponto 6): Orçamentos saiu do menu e nasce desligado. A clínica que quer liga em Configuração › Recursos e
            // abre pelo endereço; o robô faz o mesmo e desliga de novo no fim, para não mudar a prévia dos outros robôs.
            s.Passo("orçamento (liga o recurso › recepcao/orcamentos › Novo › Salvar e imprimir)");
            await RecursoAsync(s, "orcamentos", ligar: true);
            await PeloMenuAsync(s, "/recepcao/orcamentos");
            await p.Locator("[data-acao=novo-orcamento]").ClickAsync();
            var janela = p.Locator("[data-form-orcamento]");
            await Expect(janela).ToBeVisibleAsync();
            await p.Locator("#or-nome").FillAsync("Paciente Fictício do Orçamento");
            for (var i = 0; i < 3; i++)
            {
                // A escolha do item (CampoEscolha): abre a lista e clica uma opção diferente a cada volta.
                await p.Locator("#or-preco").ClickAsync();
                var opcoes = p.Locator("[role=option]:visible");
                await Expect(opcoes.First).ToBeVisibleAsync();
                await opcoes.Nth(Math.Min(i, await opcoes.CountAsync() - 1)).ClickAsync();
                await p.WaitForTimeoutAsync(400);
            }

            await p.Locator("#or-obs").FillAsync("Orçamento fictício para a prova do documento A4. Valores da Tabela do particular de hoje.");
            await p.Locator("[data-acao=salvar-orcamento]").ClickAsync();
            // A tela navega sem recarregar (Blazor): o "Load" não vem de novo. Confere o endereço, não o evento (CI v67, 08h46).
            await Expect(p).ToHaveURLAsync(OrcamentoImprimir(), new() { Timeout = 20_000 });
            await s.EsperarAsync();
            await Expect(p.Locator("[data-form-orcamento]")).ToHaveCountAsync(0, new() { Timeout = 10_000 });
            await ProvarAsync(s, "orcamento");
            await RecursoAsync(s, "orcamentos", ligar: false);

            s.Passo("termo, recibo de IR e folha de acesso (Pacientes › paciente)");
            await PacienteAsync(s);
            await AbrirAsync(s, p.Locator(".sobreposto [data-acao=imprimir-termo]").First, "termo-de-dados");
            await ReciboAnualAsync(s);
            await PacienteAsync(s);
            await p.Locator(".sobreposto [data-acao=acesso-portal]").First.EvaluateAsync("e => e.click()");
            await s.EsperarAsync();
            var gerar = p.Locator("[data-no-lugar=portal] [data-acao=gerar-portal], [data-flutuante=portal] [data-acao=gerar-portal]");
            if (await p.Locator("a[href$='acesso-ao-portal']").CountAsync() == 0 && await gerar.CountAsync() > 0) await Ajuda.GerarAcessoAoPortalAsync(p);
            await s.EsperarAsync();
            await AbrirAsync(s, p.Locator("a[href$='acesso-ao-portal']").First, "folha-de-acesso-ao-portal");
        });

        Assert.True(_falhas.Count == 0, "Folha que ainda parece página da web:\n" + string.Join("\n", _falhas));
    }

    [FatoDoRoteiro]
    public async Task Recibo_do_financeiro_e_documento_do_portal_saem_como_documento_A4()
    {
        string usuario = string.Empty, senha = string.Empty;
        await RodarAsync("Documentos A4 · financeiro", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();

            s.Passo("recibo do particular (Contas a receber › Recebidas › Recibo)");
            await PeloMenuAsync(s, "/receber");
            // Contas simples (v84): o recibo formal está na linha da conta recebida, na aba Recebidas (e no detalhe, e no aviso logo depois de receber).
            await p.Locator("#aba-Pagas").ClickAsync();
            await s.EsperarAsync();
            // Direto na linha: clicar a linha abriria o detalhe, e o véu dele tomaria o clique do Recibo da linha.
            // v116 (lição 91): a prévia é uma só para todos os robôs. Um recebimento de HOJE pode ter sido mexido por outro robô antes deste
            // (o DevolverParte devolve R$ 5 do recebimento do Otávio, que vira a 1ª linha). O recibo é de uma conta recebida em outro dia,
            // que nenhum robô toca (as sementes de ontem e antes), e não da 1ª linha.
            var hoje = ConfiguracaoDosRobos.AgoraDaClinica.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy", Ajuda.PtBr);
            var deOutroDia = p.Locator("main tbody tr").Filter(new() { Has = p.Locator("[data-acao=recibo]"), HasNotText = hoje });
            await Expect(deOutroDia.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await deOutroDia.First.Locator("[data-acao=recibo]").ClickAsync();
            await Expect(p.Locator("[data-recibo-formal]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.EsperarAsync();
            await ProvarAsync(s, "recibo-do-particular");

            s.Passo("acesso ao portal de um paciente (para o documento do portal)");
            await p.Keyboard.PressAsync("Escape");
            await PeloMenuAsync(s, "/recepcao/pacientes");
            await p.Locator("main tbody tr[data-linha]").Nth(1).ClickAsync();
            await s.EsperarAsync();
            await p.Locator(".sobreposto [data-acao=acesso-portal]").First.EvaluateAsync("e => e.click()");
            await s.EsperarAsync();
            await Ajuda.GerarAcessoAoPortalAsync(p);
            usuario = (await p.Locator("[data-acesso-gerado] [data-usuario]").InnerTextAsync()).Trim();
            senha = (await p.Locator("[data-acesso-gerado] [data-senha]").InnerTextAsync()).Trim();
        });

        await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
        {
            BaseURL = Ambiente.Servidor.Endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo", ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true, IsMobile = true,
        });
        var portal = await contexto.NewPageAsync();
        await portal.GotoAsync("/portal/entrar");
        await portal.Locator("#pe-usuario").FillAsync(usuario);
        await portal.Locator("#pe-senha").FillAsync(senha);
        await portal.Locator("form.portal__formulario button[type=submit]").ClickAsync();
        await portal.WaitForLoadStateAsync(LoadState.NetworkIdle);
        if (portal.Url.Contains("/portal/nova-senha", StringComparison.Ordinal))
        {
            await portal.Locator("#pn-nova").FillAsync("Portal-Ficticio-2026");
            await portal.Locator("#pn-confirmacao").FillAsync("Portal-Ficticio-2026");
            await portal.Locator("form.portal__formulario button[type=submit]").ClickAsync();
            await portal.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        await portal.GotoAsync("/portal/documentos");
        var doc = portal.Locator("a[href*='/portal/documentos/']").First;
        if (await doc.CountAsync() == 0)
        {
            // A prévia guarda os documentos em memória e o portal lê o motor de verdade: sem documento aqui. A prova do documento do
            // portal roda sobre a prévia no banco (tools/previa.sh --motor-real, com o semeador fictício).
            Console.WriteLine("portal: sem documento na prévia (o portal lê o motor real); prova feita à parte na prévia sobre o banco");
        }
        else
        {
            await doc.ClickAsync();
            await portal.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await ProvarPaginaAsync(portal, "documento-do-portal");
        }

        Assert.True(_falhas.Count == 0, "Folha que ainda parece página da web:\n" + string.Join("\n", _falhas));
    }

    [FatoDoRoteiro]
    public async Task Folhas_do_consultorio_saem_como_documento_A4_e_varias_evolucoes_em_varias_paginas()
    {
        await RodarAsync("Documentos A4 · consultório", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await PeloMenuAsync(s, "/consultorio");
            // Como no robô das evoluções: chama quem chegou; senão atende quem ainda não chegou (o Atender registra a chegada).
            var atender = p.Locator("main [data-acao=atender]:not([disabled])");
            if (await atender.CountAsync() == 0 && await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").CountAsync() > 0)
            {
                await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").First.ClickAsync();
                await s.EsperarAsync();
            }

            var semChegada = p.Locator("main [data-acao=atender-sem-chegada]:not([disabled])");
            if (await atender.CountAsync() > 0) await atender.First.ClickAsync();
            else await Ajuda.AbrirAtendimentoAsync(p, semChegada.First);
            await Expect(p.Locator("main [data-ferramentas-da-evolucao]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.EsperarAsync();
            var atendimento = p.Url;

            s.Passo("receita, atestado e pedido de exame");
            await p.Locator("#aba-receita").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
            await p.Locator("#at-itens").FillAsync("Paracetamol 750 mg, 1 comprimido de 8 em 8 horas se dor\nOmeprazol 20 mg, 1 cápsula em jejum, por 14 dias");
            await p.Locator("[data-acao=gerar-receita]").ClickAsync();
            await ConfirmarSePerguntarAsync(p);
            await p.Locator("#aba-atestado").ClickAsync();
            await p.Locator("#at-dias").FillAsync("2");
            await p.Locator("[data-acao=emitir-atestado]").ClickAsync();
            await ConfirmarSePerguntarAsync(p);

            foreach (var (acao, nome) in new[]
            {
                ("folha-da-evolucao", "evolucao"), ("imprimir-receita", "receita"), ("imprimir-atestado", "atestado"), ("declaracao", "declaracao-do-consultorio"),
            })
            {
                await p.GotoAsync(atendimento);
                await s.EsperarAsync();
                // v116: a parte do documento; só com a aba escolhida se procura o botão.
                await EscolherAbaAsync(p, acao == "imprimir-receita" ? "#aba-receita" : "#aba-atestado");
                var botao = p.Locator($"[data-acao={acao}]").First;
                if (await botao.CountAsync() == 0) { _falhas.Add($"{nome}: o botão [data-acao={acao}] não apareceu no atendimento"); continue; }
                await AbrirAsync(s, botao, nome);
            }

            // Chefe, 02/12/2026: o paciente em linha corrida nunca parte um par por dentro ("Data de / nascimento", "AUR-0042- / 1190"),
            // nem com nome e convênio longos (fictícios, postos na folha só para a prova).
            s.Passo("atestado com nome e convênio longos");
            await p.GotoAsync(atendimento);
            await s.EsperarAsync();
            await EscolherAbaAsync(p, "#aba-atestado");
            var atestado = p.Locator("[data-acao=imprimir-atestado]").First;
            if (await atestado.CountAsync() > 0)
            {
                var antes = p.Url;
                await atestado.ClickAsync();
                try { await p.WaitForURLAsync(u => u != antes, new() { Timeout = 15_000, WaitUntil = WaitUntilState.Commit }); }
                catch (TimeoutException) { }
                await s.EsperarAsync();
                // v122: a folha ainda não estava na página e a troca não acontecia (o PDF saía igual ao do atestado comum).
                await Expect(p.Locator(".documento-clinico > [data-cabecalho-do-paciente]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await p.EvaluateAsync("""
                    () => {
                      const dl = document.querySelector('.documento-clinico > [data-cabecalho-do-paciente]');
                      if (!dl) return;
                      const nome = dl.querySelector('[data-paciente]'); if (nome) nome.textContent = 'Maria Aparecida dos Santos Albuquerque Figueiredo de Vasconcellos';
                      let conv = [...dl.querySelectorAll('dt')].find(d => d.textContent.trim() === 'Convênio');
                      if (!conv) { const par = document.createElement('div'); par.className = 'dados__par'; conv = document.createElement('dt'); conv.textContent = 'Convênio'; par.append(conv, document.createElement('dd')); dl.append(par); }
                      conv.nextElementSibling.textContent = 'Convênio Fictício Nacional de Saúde Suplementar · carteirinha FIC-0099-7723-0001-55';
                    }
                    """);
                await ProvarAsync(s, "atestado-nome-e-convenio-longos");
            }

            s.Passo("várias evoluções numa impressão só (2 páginas ou mais)");
            await PeloMenuAsync(s, "/consultorio");
            // As evoluções do paciente ficam no "Mais" da linha do Meu dia (dono, 26/11/2026: só Chamar próximo e Atender à vista).
            var maisDaLinha = p.Locator("main tbody [data-menu-da-linha]").First;
            if (await maisDaLinha.CountAsync() == 0) { _falhas.Add("várias evoluções: sem o Mais da linha no Meu dia"); return; }
            // CI v78: o item só existe com o menu aberto; contar logo depois do clique dava zero. Espera o menu abrir.
            if (!await MaisDaTela.EscolherAsync(p, maisDaLinha, "evolucoes-do-paciente")) { _falhas.Add("várias evoluções: sem Evoluções do paciente no Mais da linha"); return; }
            await Expect(p.Locator("main [data-escolha-evolucoes]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var imprimir = p.Locator("main [data-acao=imprimir-evolucoes]:not([disabled])");
            await imprimir.ClickAsync();
            await Expect(p.Locator("main .declaracao").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var paginas = await ProvarAsync(s, "varias-evolucoes");
            if (paginas is > 0 and < 2) _falhas.Add($"várias evoluções: o PDF saiu com {paginas} página (esperado 2 ou mais)");
        });

        Assert.True(_falhas.Count == 0, "Folha que ainda parece página da web:\n" + string.Join("\n", _falhas));
    }

    /// <summary>
    /// A agenda impressa (dono, 25/11/2026), pelo botão "Imprimir agenda": o dia de todos (um profissional por página), a semana de
    /// um profissional (um bloco por dia) e o dia de um profissional; e a Minha agenda do profissional. Sem dado clínico na folha.
    /// </summary>
    [FatoDoRoteiro]
    public async Task Agenda_impressa_sai_como_documento_A4()
    {
        await RodarAsync("Documentos A4 · agenda", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=recepcao");
            await s.EsperarAsync();

            s.Passo("Agenda › Dia › Imprimir agenda (todos, um por página)");
            await PeloMenuAsync(s, "/recepcao/agenda");
            await Ajuda.SairDoFeriadoNaAgendaAsync(p);
            await AbrirAsync(s, p.Locator("[data-acao=imprimir-agenda]").First, "agenda-dia-todos");
            var paginas = await p.Locator("article.folha-agenda").CountAsync();
            if (paginas < 2) _falhas.Add($"agenda do dia de todos: {paginas} folha (esperado um profissional por página)");
            await ConferirSemDadoClinicoAsync(p, "agenda-dia-todos");

            s.Passo("Agenda › Semana de um profissional › Imprimir agenda");
            await PeloMenuAsync(s, "/recepcao/agenda");
            await Ajuda.SairDoFeriadoNaAgendaAsync(p);
            await p.Locator(".grade-agenda__nome--botao").First.ClickAsync();
            await s.EsperarAsync();
            // v116 (lição 91): o link só vira o da semana depois que a tela troca de vista. Lido antes (servidor carregado), ele ainda era
            // o do dia de todos ("imprimir?dia=…"), e o "dia de um profissional" abria a folha de todos. Espera o link da semana.
            await Expect(p.Locator("[data-acao=imprimir-agenda]").First).ToHaveAttributeAsync("href", new Regex("semana=1&profissional="), new() { Timeout = 15_000 });
            var semana = await p.Locator("[data-acao=imprimir-agenda]").First.GetAttributeAsync("href") ?? string.Empty;
            await AbrirAsync(s, p.Locator("[data-acao=imprimir-agenda]").First, "agenda-semana");
            if (await p.Locator("article.folha-agenda[data-semana] .folha-agenda__cab-dia").CountAsync() < 2) _falhas.Add("agenda da semana: sem um bloco por dia");

            s.Passo("o dia de um profissional");
            await s.IrParaAsync("/" + semana.Replace("&semana=1", string.Empty, StringComparison.Ordinal));
            await Expect(p.Locator("article.folha-agenda")).ToHaveCountAsync(1);
            await ProvarAsync(s, "agenda-dia-um-profissional");

            s.Passo("Minha agenda do profissional › Imprimir agenda");
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await PeloMenuAsync(s, "/minha-agenda");
            await AbrirAsync(s, p.Locator("[data-acao=imprimir-agenda]").First, "agenda-minha-agenda");
            if (await p.Locator("article.folha-agenda").CountAsync() != 1) _falhas.Add("Minha agenda: a folha não é só a do profissional");
        });

        Assert.True(_falhas.Count == 0, "Agenda impressa que ainda parece página da web:\n" + string.Join("\n", _falhas));
    }

    /// <summary>A agenda no papel não leva dado clínico: nem evolução, nem CID, nem queixa.</summary>
    private async Task ConferirSemDadoClinicoAsync(IPage p, string nome)
    {
        var texto = await p.Locator("article.folha-agenda").First.InnerTextAsync();
        foreach (var proibido in new[] { "CID", "Evolução", "Queixa", "Diagnóstico" })
        {
            if (texto.Contains(proibido, StringComparison.OrdinalIgnoreCase)) _falhas.Add($"{nome}: a folha traz \"{proibido}\"");
        }
    }

    // ───────────────────────── apoio ─────────────────────────

    /// <summary>Pelo menu da moldura (o caminho real), com a gaveta no celular; sem o item, pelo endereço.</summary>
    private static async Task PeloMenuAsync(Sessao s, string tela)
    {
        await FecharTudoAsync(s.Pagina);
        var item = s.Pagina.Locator($".nav a[href='{tela.TrimStart('/')}'], .nav a[href='{tela}']").First;
        if (await item.CountAsync() > 0)
        {
            // O item do menu real, clicado como o navegador clica (em 1366 o menu está aberto; o véu de um pop-out não atrapalha).
            s.Passo($"menu → {tela}");
            var antes = s.Pagina.Url;
            await item.EvaluateAsync("e => e.click()");
            try { await s.Pagina.WaitForURLAsync(u => u != antes, new() { Timeout = 10_000, WaitUntil = WaitUntilState.Commit }); }
            catch (TimeoutException) { }
            await s.EsperarAsync();
            return;
        }

        await s.IrParaAsync(tela);
    }

    /// <summary>Liga ou desliga um recurso neste ambiente pelo interruptor de Configuração › Recursos (desligar pede confirmação).</summary>
    private static async Task RecursoAsync(Sessao s, string chave, bool ligar)
    {
        var p = s.Pagina;
        await FecharTudoAsync(p);
        await s.IrParaAsync("/configuracao/recursos");
        var interruptor = p.Locator($"[data-interruptor='{chave}']");
        await Expect(interruptor).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var esperado = ligar ? "true" : "false";
        if (await interruptor.GetAttributeAsync("aria-checked") == esperado) return;
        s.Passo($"recurso {chave}: {(ligar ? "ligar" : "desligar")}");
        await interruptor.ClickAsync();
        if (!ligar) await p.Locator("[data-sim]").First.ClickAsync();
        await Expect(interruptor).ToHaveAttributeAsync("aria-checked", esperado, new() { Timeout = 15_000 });
        await s.EsperarAsync();
    }

    /// <summary>Clica as linhas uma a uma até achar a ação (no pop-out da linha ou no detalhe); com clicar, clica nela.</summary>
    private static async Task<bool> AcharNasLinhasAsync(Sessao s, string linhas, string acao, bool clicar = false)
    {
        var p = s.Pagina;
        var n = await p.Locator(linhas).CountAsync();
        for (var i = 0; i < n; i++)
        {
            await p.Locator(linhas).Nth(i).ClickAsync();
            await s.EsperarAsync();

            // O pop-out da linha pode chegar depois da ida e volta ao servidor. Sem esperar por ele, o robô decidia "não tem
            // a ação", não achava nada para fechar e o clique seguinte caía na camada do clique-fora do pop-out que abriu
            // atrasado (CI v67, 09h05: "popout-fora ... intercepts pointer events"). Espera o pop-out (ou a ação) aparecer.
            try { await p.Locator($"{AbertosVisiveis}, {acao}").First.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 5_000 }); }
            catch (TimeoutException) { }

            var achada = p.Locator(acao).First;
            if (await achada.CountAsync() > 0 && await achada.IsVisibleAsync())
            {
                if (clicar) await achada.ClickAsync();
                return true;
            }

            await FecharTudoAsync(p);
        }

        return false;
    }

    /// <summary>
    /// O recibo anual de um paciente das sementes, achado pela busca: a ordem da lista muda a cada prévia, e "os 8 primeiros" ora
    /// tinham pagamento, ora não (o recibo ficava sem prova, ou mudava de tamanho de um CI para o outro). A Rosângela pagou ao
    /// longo do ano; o Otávio é a reserva dos primeiros dias de janeiro. O vazio não tem folha nem botão de imprimir.
    /// </summary>
    private async Task ReciboAnualAsync(Sessao s)
    {
        if (await AbrirReciboAnualAsync(s)) await ProvarAsync(s, "recibo-anual-ir");
        else _falhas.Add("recibo-anual-ir: os pacientes das sementes não têm pagamento no balcão");
    }

    private static async Task<bool> AbrirReciboAnualAsync(Sessao s)
    {
        var p = s.Pagina;
        foreach (var nome in new[] { "Rosângela Vilar Pacheco", "Otávio Rezende Lima" })
        {
            await PeloMenuAsync(s, "/recepcao/pacientes");
            await FecharTudoAsync(p);
            await p.GetByLabel("Nome, CPF, fone ou nascimento").First.FillAsync(nome);
            var linha = p.Locator("main tbody tr[data-linha]").Filter(new() { HasText = nome });
            await Expect(linha.First).ToBeVisibleAsync(new() { Timeout = 20_000 });
            await linha.First.ClickAsync();
            await s.EsperarAsync();
            var link = p.Locator(".sobreposto [data-acao=recibo-ir]").First;
            await Expect(link).ToBeAttachedAsync(new() { Timeout = 20_000 });
            await link.EvaluateAsync("e => e.click()");
            await Expect(p).ToHaveURLAsync(ReciboIr(), new() { Timeout = 20_000 });
            await s.EsperarAsync();
            // A folha (ou o vazio) chega depois da navegação; contar antes disso dizia "sem pagamento".
            await Expect(p.Locator("article.recibo-ir, [data-recibo-vazio]")).ToHaveCountAsync(1, new() { Timeout = 20_000 });
            if (await p.Locator("article.recibo-ir").CountAsync() > 0) return true;
        }

        return false;
    }

    /// <summary>Pacientes pelo menu, com o pop-out do primeiro paciente aberto (a tela pode reabrir sozinha o último escolhido).</summary>
    private static async Task PacienteAsync(Sessao s)
    {
        var p = s.Pagina;
        await PeloMenuAsync(s, "/recepcao/pacientes");
        if (await p.Locator(".sobreposto [data-acao=acesso-portal]").CountAsync() == 0)
        {
            await p.Locator("main tbody tr[data-linha]").First.ClickAsync();
        }

        await Expect(p.Locator(".sobreposto [data-acao=acesso-portal]").First).ToBeAttachedAsync();
        await s.EsperarAsync();
    }

    /// <summary>Fecha os pop-outs abertos (pelo × de cada um; sem ele, Esc), para a próxima linha receber o clique.</summary>
    private static async Task FecharTudoAsync(IPage p)
    {
        // Só o que está à vista conta (um × escondido de outro pop-out não fecha nada); sem ×, a camada do clique-fora; por fim, Esc.
        for (var i = 0; i < 6 && await p.Locator(AbertosVisiveis).CountAsync() > 0; i++)
        {
            var fechar = p.Locator(".sobreposto [aria-label=Fechar]:not(.veu):visible, .flutua [aria-label=Fechar]:visible, [data-detalhe-grande] [aria-label=Fechar]:visible, .popout--detalhe [aria-label=Fechar]:visible").Last;
            var fora = p.Locator("[data-clique-fora]").Last;
            try
            {
                if (await fechar.CountAsync() > 0) await fechar.ClickAsync(new() { Timeout = 5_000 });
                else if (await fora.CountAsync() > 0) await fora.ClickAsync(new() { Force = true, Timeout = 5_000 });
                else await p.Keyboard.PressAsync("Escape");
            }
            catch (Exception e) when (e is TimeoutException or PlaywrightException)
            {
                // O pop-out fechou entre achar o × e clicar (um Esc anterior já o fechava: "element was detached", CI 28/11, lição 31).
                // Não é falha: o laço confere de novo o que ainda está aberto.
            }
            await p.WaitForTimeoutAsync(400);
        }
    }

    /// <summary>Os pop-outs, detalhes e flutuantes abertos e à vista.</summary>
    private const string AbertosVisiveis = ".sobreposto:visible, .flutua:visible, [data-detalhe-grande]:visible, .popout--detalhe:visible";

    private async Task AbrirAsync(Sessao s, ILocator botao, string nome)
    {
        var p = s.Pagina;
        if (await botao.CountAsync() == 0) { _falhas.Add($"{nome}: o caminho até a folha não apareceu na prévia"); return; }
        var antes = p.Url;
        await botao.ClickAsync();
        try { await p.WaitForURLAsync(u => u != antes, new() { Timeout = 15_000, WaitUntil = WaitUntilState.Commit }); }
        catch (TimeoutException) { }
        await s.EsperarAsync();
        await ProvarAsync(s, nome);
    }

    private async Task<int> ProvarAsync(Sessao s, string nome)
    {
        s.Passo($"prova em PDF: {nome}");
        return await ProvarPaginaAsync(s.Pagina, nome);
    }

    /// <summary>Confere o que vai ao papel e gera o PDF de verdade; devolve o número de páginas.</summary>
    private async Task<int> ProvarPaginaAsync(IPage p, string nome)
    {
        var folha = p.Locator(":is(.declaracao, .recibo-ir)").First;
        try { await Expect(folha).ToBeAttachedAsync(new() { Timeout = 15_000 }); }
        catch (PlaywrightException) { _falhas.Add($"{nome}: a página não tem a folha (.declaracao ou .recibo-ir) — {new Uri(p.Url).AbsolutePath}"); return 0; }

        await p.EmulateMediaAsync(new() { Media = Media.Print });
        try
        {
            var texto = await p.EvaluateAsync<string>("() => document.body.innerText");
            // Fora da folha: o que é conteúdo do documento (o endereço do portal na folha de acesso) não conta como moldura.
            var foraDaFolha = await p.EvaluateAsync<string>("""
                () => [...document.body.querySelectorAll('*')].filter(e => !e.closest('.declaracao, .recibo-ir') && !e.querySelector('.declaracao, .recibo-ir')
                      && e.children.length === 0 && getComputedStyle(e).display !== 'none' && e.getClientRects().length > 0).map(e => e.innerText || '').join('\n')
                """);
            foreach (var m in Moldura.Where(m => Regex.IsMatch(texto, $@"(^|\n)\s*{Regex.Escape(m)}\s*(\n|$)"))) _falhas.Add($"{nome}: o papel traz \"{m}\"");
            if (DeUm().IsMatch(texto)) _falhas.Add($"{nome}: o papel traz a paginação da tela (\"de 1\")");
            var uri = new Uri(p.Url);
            if (foraDaFolha.Contains(uri.GetLeftPart(UriPartial.Authority), StringComparison.Ordinal) || foraDaFolha.Contains(uri.AbsolutePath, StringComparison.Ordinal))
                _falhas.Add($"{nome}: o papel traz o endereço da página");

            var visiveis = await p.EvaluateAsync<string[]>("""
                () => [...document.querySelectorAll('.trilho, .barra-setor, .barra-app, .gaveta-setores, .topo, .pagina__cab, .declaracao-acoes, .paginacao, .notificacao, .portal__topo, .portal__abas, .portal__acoes-documento')]
                      .filter(e => getComputedStyle(e).display !== 'none' && e.getClientRects().length > 0).map(e => e.className)
                """);
            foreach (var v in visiveis) _falhas.Add($"{nome}: vai ao papel a peça da tela \"{v}\"");
            if (await p.Locator(":is(.declaracao, .recibo-ir) [data-timbre]").CountAsync() == 0) _falhas.Add($"{nome}: sem o timbre da clínica");
            // O paciente em linha corrida: o rótulo numa linha só e na mesma linha do começo do valor (o par não parte por dentro);
            // o valor só quebra por dentro quando é maior que a linha inteira.
            var partidos = await p.EvaluateAsync<string[]>("""
                () => [...document.querySelectorAll('.documento-clinico > .dados dt')].flatMap(dt => {
                  const dd = dt.nextElementSibling; if (!dd) return [];
                  const r = dt.getClientRects(), v = dd.getClientRects(), dl = dt.closest('.dados').getBoundingClientRect();
                  if (r.length !== 1) return [dt.textContent + ': o rótulo quebrou'];
                  if (!v.length) return [];
                  if (Math.abs(v[0].top - r[0].top) > r[0].height) return [dt.textContent + ': o valor desceu sem o rótulo'];
                  const fim = Math.max(...[...v].map(x => x.right));
                  if (fim > dl.right + 1) return [dt.textContent + ': o valor passa da margem'];
                  const par = dt.parentElement.getBoundingClientRect();
                  if (dd.getBoundingClientRect().height > r[0].height * 1.8 && par.width < dl.width - 2) return [dt.textContent + ': o valor quebrou por dentro sem precisar'];
                  return [];
                })
                """);
            foreach (var x in partidos) _falhas.Add($"{nome}: {x}");

            var pagina = await p.EvaluateAsync<string>("""
                () => [...document.styleSheets, ...document.adoptedStyleSheets].flatMap(f => { try { return [...f.cssRules]; } catch { return []; } })
                      .filter(r => r.cssText.startsWith('@page')).map(r => r.cssText).join('\n')
                """);
            if (!pagina.Contains("size: a4", StringComparison.OrdinalIgnoreCase)) _falhas.Add($"{nome}: o @page não é A4");
            // Dono, 02/12/2026: sem rodapé com a clínica nem "Impresso por" na folha; "Página X de Y" só com mais de uma página.
            if (pagina.Contains("Impresso p", StringComparison.Ordinal)) _falhas.Add($"{nome}: o pé traz \"Impresso por\"");
            if (await p.Locator(":is(.declaracao, .recibo-ir) [data-rodape-da-clinica]:visible").CountAsync() > 0) _falhas.Add($"{nome}: o pé traz os dados da clínica");

            var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
            var bruto = Encoding.Latin1.GetString(pdf);
            if (!MediaBoxA4().IsMatch(bruto)) _falhas.Add($"{nome}: o PDF não sai em A4");
            var paginas = Pagina().Matches(bruto).Count;
            if (paginas == 0) _falhas.Add($"{nome}: o PDF saiu sem página");
            var numera = pagina.Contains("counter(pages)", StringComparison.Ordinal);
            if (paginas > 1 && !numera) _falhas.Add($"{nome}: {paginas} páginas sem \"Página X de Y\"");
            if (paginas == 1 && numera) _falhas.Add($"{nome}: uma página só com \"Página 1 de 1\"");
            if (Environment.GetEnvironmentVariable("CDML_DOCUMENTOS_A4") is { Length: > 0 } pasta)
            {
                Directory.CreateDirectory(pasta);
                await File.WriteAllBytesAsync(Path.Combine(pasta, $"{nome}.pdf"), pdf);
            }

            return paginas;
        }
        finally
        {
            await p.EmulateMediaAsync(new() { Media = Media.Screen });
        }
    }

    private static async Task ConfirmarSePerguntarAsync(IPage p)
    {
        await p.WaitForTimeoutAsync(600);
        var pergunta = p.Locator("[role=alertdialog]");
        if (await pergunta.CountAsync() > 0 && await pergunta.First.IsVisibleAsync())
            await pergunta.First.Locator("button").Last.ClickAsync();
        await p.WaitForTimeoutAsync(400);
    }

    [GeneratedRegex(@"\bde 1\b(?! de)")]
    private static partial Regex DeUm();

    [GeneratedRegex("/recepcao/orcamentos/[^/]+/imprimir")]
    private static partial Regex OrcamentoImprimir();

    [GeneratedRegex("/recibo-ir")]
    private static partial Regex ReciboIr();

    [GeneratedRegex(@"/MediaBox \[0 0 59[45]\.\d+ 84[12]\.\d+\]")]
    private static partial Regex MediaBoxA4();

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex Pagina();

    // v122: o 1º clique logo depois do GotoAsync se perde antes do circuito ligar (lição do véu): repete até a aba ficar escolhida.
    private static async Task EscolherAbaAsync(IPage p, string seletor)
    {
        var aba = p.Locator(seletor);
        for (var tentativa = 0; tentativa < 4 && await aba.GetAttributeAsync("aria-selected") != "true"; tentativa++)
        {
            await aba.ClickAsync();
            try { await Expect(aba).ToHaveAttributeAsync("aria-selected", "true", new() { Timeout = 3_000 }); }
            catch (PlaywrightException) { }
        }
    }
}
