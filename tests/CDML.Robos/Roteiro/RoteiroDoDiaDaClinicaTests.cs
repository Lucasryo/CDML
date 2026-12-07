using System.Text.RegularExpressions;
using FluentAssertions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// "O dia da clínica", por perfil e PELO MENU (trilho e painel do módulo, como a pessoa), sobre a prévia: a recepção cadastra,
/// agenda, registra a chegada e cobra; a enfermagem tria (sinais vitais, queixa e risco); o médico chama, atende, escreve a evolução, a receita e o atestado, pede o retorno e
/// finaliza; a recepção marca o retorno; as entradas do dia mostram quem lançou (o dia fecha sozinho); o gestor vê repasses e indicadores. Cada etapa que falha vira achado no
/// relatório (com captura e passos) e o dia segue, para a varredura mostrar todos os defeitos de uma vez.
/// </summary>
public sealed partial class RoteiroDoDiaDaClinicaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Robo = "Roteiro · o dia da clínica";

    /// <summary>Telas do Financeiro que entraram na v17; o nome é o do item do menu e o do título da tela.</summary>
    private static readonly string[] TelasNovasDoFinanceiro = ["Estoque", "Notas fiscais", "Fechamento do mês", "DMED"];

    [FatoDoRoteiro]
    public Task O_dia_da_clinica_por_perfil_pelo_menu() => RodarAsync(Robo, async s =>
    {
        var p = s.Pagina;
        var falhas = new List<string>();
        var nome = $"Iolanda Fictícia Brandão {Ajuda.Sufixo()}";
        var etapasOk = new HashSet<string>();

        async Task Etapa(string etapa, Func<Task> corpo, params string[] depende)
        {
            if (depende.FirstOrDefault(d => !etapasOk.Contains(d)) is { } faltou)
            {
                falhas.Add($"{etapa}: não rodou (depende de \"{faltou}\")");
                return;
            }

            s.Passo($"── {etapa}");
            try
            {
                // Cada etapa parte do Início (uma janela que ficou aberta pela etapa anterior não tampa o menu).
                await p.GotoAsync("/");
                await s.EsperarAsync();
                await corpo();
                // Nada cortado (padrão do dono): a tela em que a etapa termina não rola de lado nem tem nada cortado pela janela.
                var vistos = (await s.Vigia.ConferirAsync(p)).Concat(await TelaCortada.CortadoPelaJanelaAsync(p)).Distinct().ToList();
                if (vistos.Count > 0)
                {
                    falhas.Add($"{etapa}: {string.Join(" · ", vistos)}");
                    await AnotarAchadoAsync($"{Robo} · {etapa}", s, 1366, vistos);
                }

                etapasOk.Add(etapa);
            }
            catch (EtapaQueNaoCabeAgoraException ex)
            {
                // Não é defeito: a etapa não cabe na hora em que o robô roda (ex.: encaixe de hoje depois das 23h20). O dia segue
                // pelo caminho alternativo, sem reprovar e sem marcar a etapa como feita.
                s.Passo($"{etapa}: pulada ({ex.Message})");
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException or Xunit.Sdk.XunitException)
            {
                var primeira = ex.Message.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? ex.GetType().Name;
                falhas.Add($"{etapa}: {primeira}");
                await AnotarAchadoAsync($"{Robo} · {etapa}", s, 1366, [primeira, .. await s.Vigia.ConferirAsync(p)]);
            }
        }

        // ───── 1. Recepção: cadastra, agenda (hoje, com a Dra. Lívia, encaixe), registra a chegada e cobra ─────
        await Etapa("recepção cadastra", async () =>
        {
            await PerfilAsync(s, "recepcao");
            await Menu.IrAsync(s, "Recepção", "Pacientes");
            s.Passo("Novo paciente");
            await p.GetByRole(AriaRole.Button, new() { Name = "Novo paciente" }).ClickAsync();
            var ficha = Ajuda.Janela(p, "Novo paciente");
            s.Passo($"nome \"{nome}\", nascimento, telefone e CPF");
            await ficha.Locator("#pa-nome").FillAsync(nome);
            await ficha.Locator("#pa-nascimento").FillAsync("04/09/1979");
            await ficha.Locator("#pa-telefone").FillAsync("(00) 90000-7712");
            if (await ficha.Locator("#pa-cpf").CountAsync() > 0)
            {
                await ficha.Locator("#pa-cpf").FillAsync("529.982.247-25");
            }

            await ficha.GetByRole(AriaRole.Button, new() { Name = "Cadastrar", Exact = true }).ClickAsync();
            await Expect(ficha).ToBeHiddenAsync();
        });

        // Feriado do calendário da clínica: a tela diz "é feriado… a clínica não atende" junto do dia (na janela de agendar ou na de
        // encaixe). O texto vem de uma regra do domínio; aqui só se lê.
        // No feriado, o Agendar do topo já vem desligado, com o atalho para o próximo dia útil (dossiê 7).
        async Task<bool> EhFeriadoAsync() => await p.Locator("[role=dialog]").GetByText("é feriado").CountAsync() > 0
            || await p.Locator("[data-acao=proximo-dia-util]").CountAsync() > 0;

        await Etapa("recepção agenda", async () =>
        {
            await Menu.IrAsync(s, "Recepção", "Agenda");
            s.Passo("Encaixar hoje com a Dra. Lívia Moraes, particular, daqui a 10 minutos");
            if (await EhFeriadoAsync())
            {
                throw new EtapaQueNaoCabeAgoraException($"hoje ({Ajuda.Hoje:dd/MM}) é feriado e a clínica não atende; segue com o particular que a prévia marcou");
            }

            // v89: o "Encaixar" da Agenda abre o guia "Paciente novo + agendar" com o encaixe marcado.
            await p.Locator("[data-acoes-da-pagina] [data-acao=encaixar]").ClickAsync();
            var guia = Ajuda.GuiaDeAgendar(p);
            await Expect(guia).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await guia.Locator("#ep-busca").FillAsync(nome);
            await guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).Filter(new() { HasText = nome }).ClickAsync();
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "2");
            await Ajuda.EscolherAsync(guia, "fa-com", "Lívia");
            await Expect(guia.Locator("[data-encaixe]")).ToBeCheckedAsync();
            if (await guia.Locator("#fa-tipo").CountAsync() > 0) await Ajuda.EscolherAsync(guia, "fa-tipo", "Consulta");
            // v108: o dia sai da faixa de dias (a semana de hoje fica a uma seta para trás, no máximo).
            var faixa = guia.Locator("[data-escolha-de-horario=fa-quando]");
            await Expect(faixa).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var hoje = faixa.Locator($"[data-dia-da-faixa='{Ajuda.Hoje.ToString("yyyy-MM-dd", Ajuda.PtBr)}']");
            for (var semana = 0; semana < 8 && await hoje.CountAsync() == 0; semana++) await faixa.Locator("[data-acao=semana-anterior]").ClickAsync();
            // Feriado ou dia em que a médica não atende: a faixa risca o dia (desligado) e a etapa não cabe hoje.
            var hojeRiscado = await EhFeriadoAsync() || await hoje.IsDisabledAsync();
            if (!hojeRiscado && await hoje.GetAttributeAsync("aria-pressed") != "true") await hoje.ClickAsync();
            if (hojeRiscado)
            {
                await Ajuda.FecharOGuiaAsync(p);
                throw new EtapaQueNaoCabeAgoraException($"hoje ({Ajuda.Hoje:dd/MM}) a clínica ou a Dra. Lívia não atende; segue com o particular que a prévia marcou");
            }

            var agora = Ajuda.Agora;
            var hora = agora.AddMinutes(10);
            if (!CabeHoje(agora))
            {
                await Ajuda.FecharOGuiaAsync(p);
                throw new EtapaQueNaoCabeAgoraException($"às {agora:HH:mm} um encaixe de hoje passaria da meia-noite; segue com o particular que a prévia marcou");
            }

            await guia.Locator("#fa-hora-encaixe").FillAsync(hora.ToString("HH:mm", Ajuda.PtBr));
            await guia.Locator("#fa-hora-encaixe").PressAsync("Tab");
            var quando = guia.Locator("[data-resumo-do-fluxo] .resumo-acao__linha").Filter(new() { HasText = "Quando" });
            await Expect(quando).ToContainTextAsync(hora.ToString("HH:mm", Ajuda.PtBr));
            await Ajuda.EscolherAsync(guia, "fa-convenio", "Particular");
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "3");
            await guia.Locator("#fa-pagamento [data-valor=areceber]").ClickAsync();
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            // A recusa do feriado vem do servidor, depois do clique.
            if (await EhFeriadoAsync())
            {
                await Ajuda.FecharOGuiaAsync(p);
                throw new EtapaQueNaoCabeAgoraException($"hoje ({Ajuda.Hoje:dd/MM}) é feriado e a clínica não atende; segue com o particular que a prévia marcou");
            }

            await Expect(guia).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
            await Ajuda.FecharOGuiaAsync(p);
        }, "recepção cadastra");

        await Etapa("recepção registra a chegada e cobra", async () =>
        {
            // Caixa simples (dono, 26/11/2026): receber não pede caixa aberto; nada de abrir caixa antes.
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            await s.EsperarAsync();
            if (!etapasOk.Contains("recepção agenda"))
            {
                // O encaixe falhou (já anotado): o dia segue com um particular da Dra. Lívia que a prévia marcou para hoje.
                var dela = p.Locator("tbody tr").Filter(new() { HasText = "Lívia" }).Filter(new() { HasText = "Particular" }).Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).Filter(new() { HasNotText = Reservados.Marca }).First;
                nome = (await dela.Locator("td").Nth(1).InnerTextAsync()).Split('\n')[0].Trim();
                s.Passo($"sem o encaixe, segue com {nome} (particular da Dra. Lívia marcado para hoje)");
            }

            s.Passo($"abrir {nome}: conferência e recebimento no mesmo pop-out (rodada v13: o particular paga na chegada)");
            await p.Locator("tbody tr").Filter(new() { HasText = nome }).First.Locator("[data-paciente]").ClickAsync();
            var receber = p.Locator("[data-receber-na-chegada]");
            await Ajuda.AbaAsync(receber.Locator("#aba-dinheiro"));
            var valor = await receber.Locator("#rb-valor").CountAsync() > 0 ? await receber.Locator("#rb-valor").InputValueAsync() : "da tabela";
            if (string.IsNullOrWhiteSpace(valor) || valor == "0,00")
            {
                s.Passo("sem preço na tabela: valor e motivo");
                await receber.Locator("#rb-valor").FillAsync("150,00");
                await receber.Locator("#rb-valor").PressAsync("Tab");
                await receber.Locator("#rb-motivo").FillAsync("Valor combinado com a gerência");
                await receber.Locator("#rb-motivo").PressAsync("Tab");
            }

            await receber.GetByRole(AriaRole.Button, new() { NameRegex = new("^Receber R\\$.* e registrar chegada$") }).ClickAsync();
            await s.EsperarAsync();
            await Ajuda.FecharDetalheAsync(p);
        }, "recepção cadastra");

        // ───── 1b. Enfermagem abre a sala de procedimentos pelo menu (a triagem saiu do sistema em 22/11/2026) ─────
        await Etapa("enfermagem abre os procedimentos", async () =>
        {
            await PerfilAsync(s, "enfermagem");
            await Menu.IrAsync(s, "Consultório", "Procedimentos");
            await Expect(p.Locator("main h1")).ToBeVisibleAsync();
            await Expect(p.Locator("nav").GetByRole(AriaRole.Link, new() { Name = "Triagem", Exact = true })).ToHaveCountAsync(0);
        });

        // ───── 2. Médico: chama, atende, evolução, receita, atestado, retorno e finaliza ─────
        await Etapa("médico atende e finaliza", async () =>
        {
            await PerfilAsync(s, "profissional");
            await Menu.IrAsync(s, "Consultório", "Meu dia");
            // Um atendimento por vez (B22): se a prévia já tem outro paciente em atendimento, o médico finaliza esse antes.
            var emCurso = p.Locator("tr[data-situacao]").Filter(new() { HasNotText = nome }).Filter(new() { HasText = "Em atendimento" });
            if (await emCurso.CountAsync() > 0)
            {
                s.Passo("um atendimento por vez: Continuar e finalizar o que estava em curso");
                await emCurso.First.Locator("[data-acao=atender]").ClickAsync();
                await Expect(p).ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
                await s.EsperarAsync();
                if (string.IsNullOrWhiteSpace(await p.Locator("#at-texto").InputValueAsync()))
                {
                    await p.Locator("#at-texto").FillAsync("Retorno sem queixa nova. Orientado.");
                    await p.Locator("#at-texto").PressAsync("Tab");
                    await Expect(p.Locator("[data-salvo]")).ToBeVisibleAsync(new() { Timeout = 10_000 });
                }

                await p.Locator("[data-acao=finalizar]").ClickAsync();
                await p.Locator("[data-sim]").ClickAsync();
                await Expect(p).Not.ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
                await Menu.IrAsync(s, "Consultório", "Meu dia");
            }

            var linha = p.Locator("tr[data-situacao]").Filter(new() { HasText = nome }).First;   // linha-pelo-nome: o paciente que este roteiro marcou ou escolheu acima
            s.Passo($"Chamar {nome}");
            // Dono, 26/11/2026: chamar um paciente fora da vez fica no "…" da linha do Meu dia.
            Assert.True(await MaisDaTela.EscolherAsync(p, linha.Locator("[data-menu-da-linha]"), "chamar", "chamar-sem-chegada"), $"o … da linha de {nome} tem Chamar");
            await s.EsperarAsync();
            s.Passo("Atender");
            // linha-pelo-nome: o paciente que este roteiro marcou ou escolheu acima (nome)
            await p.Locator("tr[data-situacao]").Filter(new() { HasText = nome }).First.Locator("[data-acao=atender]").ClickAsync();
            await Expect(p).ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
            await s.EsperarAsync();
            s.Passo("queixa e evolução");
            await p.Locator("#at-queixa").FillAsync("Dor de cabeça há 3 dias");
            await p.Locator("#at-texto").FillAsync("Cefaleia tensional. Orientada hidratação e pausa nas telas.");
            await p.Locator("#at-texto").PressAsync("Tab");
            s.Passo("espera o \"salvo\" da evolução (ela grava sozinha na pausa; ver defeitos.md D2)");
            await Expect(p.Locator("[data-salvo]")).ToBeVisibleAsync(new() { Timeout = 10_000 });
            s.Passo("receita");
            await p.Locator("#aba-receita").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
            await p.Locator("#at-itens").FillAsync("Paracetamol 750 mg, 1 comprimido de 8/8 h por 3 dias");
            await p.Locator("[data-acao=gerar-receita]").ClickAsync();
            await ConfirmarSePerguntarAsync(s);
            await s.EsperarAsync();
            s.Passo("atestado de 1 dia");
            await p.Locator("#aba-atestado").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
            await p.Locator("#at-dias").FillAsync("1");
            await p.Locator("[data-acao=emitir-atestado]").ClickAsync();
            await ConfirmarSePerguntarAsync(s);
            await s.EsperarAsync();
            // v116 (dono): o cartão Retorno saiu da evolução; o médico pede o retorno escrevendo-o, pela ficha "Pedir retorno".
            s.Passo("retorno em 30 dias, pela ficha do que foi escrito");
            await p.Locator("#aba-evolucao").ClickAsync();
            await p.Locator("#at-texto").FillAsync("Cefaleia tensional. Orientada hidratação e pausa nas telas. Retorno em 30 dias.");
            var fichaDoRetorno = p.Locator("main [data-ficha=Retorno] [data-acao=abrir-ficha]");
            await Expect(fichaDoRetorno).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await fichaDoRetorno.ClickAsync();
            var retorno = p.Locator("[data-ficha-aberta=Retorno]");
            await Expect(retorno.Locator("#ficha-dias")).ToHaveValueAsync("30");
            await retorno.Locator("[data-acao=confirmar-ficha]").ClickAsync();
            await Expect(p.Locator("[data-ficha-aberta]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(p.Locator("main [data-ficha=Retorno]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });

            s.Passo("Finalizar atendimento");
            await p.Locator("[data-acao=finalizar]").ClickAsync();
            await p.Locator("[data-sim]").ClickAsync();
            await Expect(p).Not.ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
            s.Passo("Meu dia mostra o paciente atendido");
            // linha-pelo-nome: o paciente que este roteiro marcou ou escolheu acima (nome)
            await Expect(p.Locator("tr[data-situacao]").Filter(new() { HasText = nome }).First).ToContainTextAsync("Atendido");
            await s.EsperarAsync();
        }, "recepção registra a chegada e cobra");

        // ───── 3. Recepção marca o retorno pedido ─────
        await Etapa("recepção marca o retorno", async () =>
        {
            await PerfilAsync(s, "recepcao");
            await Menu.IrAsync(s, "Recepção", "Recados e pendências");
            // A aba precisa ficar escolhida: logo depois de abrir, a tela ainda se redesenha e um clique cedo se perde (a captura
            // das 00h21 de 19/11 ficou em Recados, e o robô procurava o paciente na tabela errada). Clica até aria-selected.
            var aba = p.Locator("[role=tab]").Filter(new() { HasTextRegex = new Regex("Retornos") }).First;
            await s.EsperarAsync();
            for (var tentativa = 1; tentativa <= 3 && await aba.GetAttributeAsync("aria-selected") != "true"; tentativa++)
            {
                await aba.ClickAsync();
                await p.WaitForTimeoutAsync(500 * tentativa);
            }

            await Expect(aba).ToHaveAttributeAsync("aria-selected", "true");
            await s.EsperarAsync();
            var linha = p.Locator("tbody tr").Filter(new() { HasText = nome });
            if (await linha.CountAsync() == 0)
            {
                // Já tem horário marcado com a mesma profissional depois de hoje: a regra conta como cumprido.
                s.Passo("não está em Devem marcar: procura em Já marcados");
                await p.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Já marcados") }).ClickAsync();
                await s.EsperarAsync();
                await Expect(p.Locator("tbody tr").Filter(new() { HasText = nome }).First).ToBeVisibleAsync();
                return;
            }

            s.Passo($"Agendar o retorno de {nome}");
            await linha.First.ClickAsync();
            await p.Locator("[data-acao=agendar-retorno]").First.ClickAsync();
            // v89: o "Agendar o retorno" abre o guia já no passo 2, com a paciente, a profissional, o dia sugerido e o tipo retorno.
            var guia = Ajuda.GuiaDeAgendar(p);
            await Expect(guia).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });

            // O dia sugerido (o prazo) pode cair num dia em que a profissional não atende (CI v89): o guia já abre no primeiro livre dela
            // a partir do prazo, com as pílulas do dia e o aviso do porquê. Nunca "Sem horário livre nas próximas semanas" sem procurar.
            var livres = guia.Locator("[data-escolha-de-horario=fa-quando] [data-hora-livre]");
            await Expect(livres.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(guia.GetByText("Sem horário livre nas próximas semanas")).ToHaveCountAsync(0);
            await Expect(guia.Locator("[data-escolha-de-horario=fa-quando] [data-dia-da-faixa][aria-pressed=true]")).ToHaveCountAsync(1);

            await livres.First.ClickAsync();
            var principal = guia.Locator("[data-acao=fluxo-principal]");
            await Expect(principal).ToBeEnabledAsync();
            await principal.ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "3");
            var aReceber = guia.Locator("#fa-pagamento [data-valor=areceber]");
            if (await aReceber.CountAsync() > 0) await aReceber.ClickAsync();
            await principal.ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
            await Ajuda.FecharOGuiaAsync(p);
        }, "médico atende e finaliza");

        // ───── 4. Entradas e saídas do dia (caixa simples, 26/11/2026: sem fechar caixa; o dia fecha sozinho à meia-noite) ─────
        await Etapa("entradas e saídas do dia", async () =>
        {
            await PerfilAsync(s, "recepcao");
            await Menu.IrAsync(s, "Recepção", "Caixa");
            s.Passo($"o recebimento de {nome} está nas entradas do dia, com quem lançou; nada de fechar ou contar caixa");
            await Expect(p.Locator("[data-acao=fechar], [data-acao=abrir], #fc-dinheiro")).ToHaveCountAsync(0);
            var entrada = p.Locator("tbody tr[data-lancamento]").Filter(new() { HasText = nome }).First;
            await Expect(entrada).ToBeVisibleAsync(new() { Timeout = 15_000 });
            (await entrada.Locator("[data-lancado-por]").InnerTextAsync()).Trim().Should().NotBeEmpty();
            Ajuda.Dinheiro(await p.Locator("[data-numero=entrou]").First.InnerTextAsync()).Should().BeGreaterThan(0m);
        }, "recepção registra a chegada e cobra");

        // ───── 5. Gestor vê repasses e indicadores ─────
        await Etapa("gestor vê repasses e relatórios", async () =>
        {
            await PerfilAsync(s, "master");
            await Menu.IrAsync(s, "Financeiro", "Repasses");
            await Expect(p.Locator("main h1")).ToContainTextAsync("Repasses");
            await Expect(p.Locator("main tbody tr, main [data-repasse]").First).ToBeVisibleAsync();
            await Menu.IrAsync(s, "Análise", "Indicadores");
            await Expect(p.Locator("main h1")).ToContainTextAsync("Indicadores");
        });

        // ───── 6. Gestor abre as telas novas do Financeiro (v17): estoque, notas, fechamento e DMED ─────
        await Etapa("gestor abre estoque, notas fiscais, fechamento e DMED", async () =>
        {
            await PerfilAsync(s, "master");
            foreach (var tela in TelasNovasDoFinanceiro)
            {
                await Menu.IrAsync(s, "Financeiro", tela);
                await Expect(p.Locator("main h1").First).ToContainTextAsync(tela);
                s.Passo($"{tela}: abriu sem falha ao carregar");
                await Expect(p.Locator("main [data-estado=falha]")).ToHaveCountAsync(0);
            }
        });

        Assert.True(falhas.Count == 0, "O dia da clínica:\n" + string.Join("\n", falhas));
    });

    /// <summary>
    /// Ato sem volta (emitir receita, atestado) pode pedir confirmação antes (v12/ux-atos-sem-volta.md):
    /// se a pergunta aparecer, o robô confirma; se não aparecer, segue.
    /// </summary>
    private static async Task ConfirmarSePerguntarAsync(Sessao s)
    {
        var sim = s.Pagina.Locator("[data-sim]");
        try
        {
            await sim.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 3_000 });
        }
        catch (Exception ex) when (ex is TimeoutException or PlaywrightException)
        {
            return;
        }

        s.Passo("confirmar o ato sem volta");
        await sim.ClickAsync();
        await Expect(sim).ToBeHiddenAsync();
    }

    private static async Task PerfilAsync(Sessao s, string perfil)
    {
        s.Passo($"ver como {perfil}");
        await s.Pagina.GotoAsync($"/previa/ver-como?perfil={perfil}");
        await s.EsperarAsync();
    }

    [GeneratedRegex("^Receber R\\$")]
    private static partial Regex ReceberRs();

    /// <summary>
    /// O encaixe de hoje cabe se começa daqui a 10 minutos e a consulta (até 60 minutos) acaba antes da meia-noite. Começar
    /// no passado a agenda recusa (com razão), e passar da meia-noite também.
    /// </summary>
    internal static bool CabeHoje(DateTimeOffset agora) => agora.AddMinutes(10 + 60).Date == agora.Date;

    /// <summary>A etapa não cabe na hora em que o robô roda: não é defeito do sistema.</summary>
    private sealed class EtapaQueNaoCabeAgoraException(string motivo) : Exception(motivo);
}
