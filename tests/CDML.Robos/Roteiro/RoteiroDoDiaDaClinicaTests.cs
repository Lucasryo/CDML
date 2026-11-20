using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// "O dia da clínica", por perfil e PELO MENU (trilho e painel do módulo, como a pessoa), sobre a prévia: a recepção cadastra,
/// agenda, registra a chegada e cobra; a enfermagem tria (sinais vitais, queixa e risco); o médico chama, atende, escreve a evolução, a receita e o atestado, pede o retorno e
/// finaliza; a recepção marca o retorno; o caixa fecha; o gestor vê repasses e indicadores. Cada etapa que falha vira achado no
/// relatório (com captura e passos) e o dia segue, para a varredura mostrar todos os defeitos de uma vez.
/// </summary>
public sealed partial class RoteiroDoDiaDaClinicaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Robo = "Roteiro · o dia da clínica";
    private static readonly string[] CamposDaContagem = ["#fc-dinheiro", "#fc-pix", "#fc-debito", "#fc-credito"];

    /// <summary>Telas do Financeiro que entraram na v17; o nome é o do item do menu e o do título da tela.</summary>
    private static readonly string[] TelasNovasDoFinanceiro = ["Estoque", "Notas fiscais", "Fechamento do mês", "DMED"];

    /// <summary>Sinais de adulto sem alarme: a classificação sugerida é a mais leve, e assinar não pede justificativa.</summary>
    private static readonly (string Campo, string Valor)[] SinaisNormais =
        [("#tr-pas", "120"), ("#tr-pad", "80"), ("#tr-fc", "78"), ("#tr-fr", "16"), ("#tr-temp", "36,7"), ("#tr-sat", "98"), ("#tr-dor", "2")];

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

            await p.GetByRole(AriaRole.Button, new() { Name = "Agendar", Exact = true }).ClickAsync();
            var agendar = Ajuda.Janela(p, "Agendar");
            await agendar.Locator("#ep-busca").FillAsync(nome);
            await agendar.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).Filter(new() { HasText = nome }).ClickAsync();
            await Ajuda.EscolherAsync(agendar, "ag-profissional", "Lívia");
            await s.EsperarAsync();
            await Ajuda.EscolherAsync(agendar, "ag-tipo", "Consulta");
            await s.EsperarAsync();
            await agendar.Locator("#ag-data").FillAsync(Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr));
            await agendar.Locator("#ag-data").PressAsync("Tab");
            await s.EsperarAsync();
            // Feriado (do calendário da clínica): a tela recusa marcar hoje, e está certa ("20/11 é feriado…: a clínica não atende").
            // Como a meia-noite, é etapa que não cabe hoje: segue com o particular que a prévia marcou (CI de 20/11/2026).
            if (await EhFeriadoAsync())
            {
                await p.Keyboard.PressAsync("Escape");
                throw new EtapaQueNaoCabeAgoraException($"hoje ({Ajuda.Hoje:dd/MM}) é feriado e a clínica não atende; segue com o particular que a prévia marcou");
            }

            await agendar.Locator("[data-encaixe]").CheckAsync();
            await s.EsperarAsync();
            var encaixe = Ajuda.Janela(p, "Encaixar paciente");
            var agora = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
            var hora = agora.AddMinutes(10);
            if (!CabeHoje(agora))
            {
                await p.Keyboard.PressAsync("Escape");
                throw new EtapaQueNaoCabeAgoraException($"às {agora:HH:mm} um encaixe de hoje passaria da meia-noite; segue com o particular que a prévia marcou");
            }

            await encaixe.Locator("#ag-hora").FillAsync(hora.ToString("HH:mm", Ajuda.PtBr));
            await encaixe.Locator("#ag-hora").PressAsync("Tab");
            await s.EsperarAsync();
            await Ajuda.EscolherAsync(encaixe, "ag-convenio", "Particular");
            await encaixe.GetByRole(AriaRole.Button, new() { Name = "Encaixar", Exact = true }).ClickAsync();
            await s.EsperarAsync();
            // A recusa do feriado vem do servidor, junto do dia, depois do clique.
            if (await EhFeriadoAsync())
            {
                await p.Keyboard.PressAsync("Escape");
                throw new EtapaQueNaoCabeAgoraException($"hoje ({Ajuda.Hoje:dd/MM}) é feriado e a clínica não atende; segue com o particular que a prévia marcou");
            }

            await Expect(encaixe).ToBeHiddenAsync();
        }, "recepção cadastra");

        await Etapa("recepção registra a chegada e cobra", async () =>
        {
            await Menu.IrAsync(s, "Recepção", "Caixa do balcão");
            if (await p.Locator("[data-acao=abrir]").CountAsync() > 0)
            {
                s.Passo("Abrir o caixa com R$ 100,00 na gaveta");
                await p.Locator("[data-acao=abrir]").ClickAsync();
                await p.Locator("#cx-gaveta").FillAsync("100,00");
                await p.Locator("#cx-gaveta").PressAsync("Tab");
                await p.Locator("[data-acao=confirmar-abrir]").ClickAsync();
                await Expect(p.Locator("[data-acao=fechar]")).ToBeVisibleAsync();
            }

            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            await Ajuda.AbaAsync(p.Locator("#aba-a-chegar"));
            await s.EsperarAsync();
            if (!etapasOk.Contains("recepção agenda"))
            {
                // O encaixe falhou (já anotado): o dia segue com um particular da Dra. Lívia que a prévia marcou para hoje.
                var dela = p.Locator("tbody tr").Filter(new() { HasText = "Lívia" }).Filter(new() { HasText = "Particular" }).First;
                nome = (await dela.Locator("td").Nth(1).InnerTextAsync()).Split('\n')[0].Trim();
                s.Passo($"sem o encaixe, segue com {nome} (particular da Dra. Lívia marcado para hoje)");
            }

            s.Passo($"abrir {nome}: conferência e recebimento no mesmo pop-out (rodada v13: o particular paga na chegada)");
            await p.Locator("tbody tr").Filter(new() { HasText = nome }).First.ClickAsync();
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

        // ───── 1b. Enfermagem tria quem chegou (perfil Enfermagem, Consultório > Triagem) ─────
        // A fila da triagem é a de quem chegou na Recepção do dia (B15); a enfermagem tria a primeira pessoa ainda sem triagem
        // (pode ou não ser a paciente que a recepção cadastrou neste roteiro).
        // Não depende das etapas anteriores: o médico segue mesmo se a triagem falhar.
        await Etapa("enfermagem tria", async () =>
        {
            await PerfilAsync(s, "enfermagem");
            await Menu.IrAsync(s, "Consultório", "Triagem");
            await Expect(p.Locator("main h1")).ToContainTextAsync("Triagem");
            await Expect(p.Locator("tbody tr[data-triagem]").First).ToBeVisibleAsync();
            await s.EsperarAsync();
            var semTriagem = p.Locator("tbody tr[data-triagem='sem-triagem']");
            var eraNova = await semTriagem.CountAsync() > 0;
            var escolhida = (eraNova ? semTriagem : p.Locator("tbody tr[data-triagem]")).First;
            var paciente = (await escolhida.Locator("[data-paciente]").InnerTextAsync()).Trim();
            s.Passo($"abrir {paciente} ({(eraNova ? "sem triagem" : "já triado: refaz")})");
            await escolhida.ClickAsync();
            var detalhe = p.Locator("[data-detalhe-grande]");
            await Expect(detalhe.Locator("[data-form-triagem]")).ToBeVisibleAsync();

            s.Passo("sinais vitais normais e a queixa");
            foreach (var (campo, valor) in SinaisNormais)
            {
                await detalhe.Locator(campo).FillAsync(valor);
                await detalhe.Locator(campo).PressAsync("Tab");
            }

            await detalhe.Locator("#tr-queixa").FillAsync("Dor de cabeça há 3 dias");
            await detalhe.Locator("#tr-queixa").PressAsync("Tab");

            s.Passo("assinar com a classificação que o sistema sugeriu");
            var assinar = detalhe.Locator("[data-acao=gravar-triagem]");
            await Expect(assinar).ToBeEnabledAsync();
            await assinar.ClickAsync();
            // Estado mudou: o detalhe passa a dizer quem triou e quando, e a linha sai de "Sem triagem".
            await Expect(detalhe.Locator("[data-triagem-anterior]")).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(detalhe.Locator("[data-recusa]")).ToHaveCountAsync(0);
            await Ajuda.FecharDetalheAsync(p);
            await Expect(p.Locator("tbody tr[data-triagem]").Filter(new() { HasText = paciente }).First)
                .Not.ToHaveAttributeAsync("data-triagem", "sem-triagem");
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

            var linha = p.Locator("tr[data-situacao]").Filter(new() { HasText = nome }).First;
            s.Passo($"Chamar {nome}");
            await linha.Locator("[data-acao=chamar]").ClickAsync();
            await s.EsperarAsync();
            s.Passo("Atender");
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
            await p.Locator("#at-itens").FillAsync("Paracetamol 750 mg, 1 comprimido de 8/8 h por 3 dias");
            await p.Locator("[data-acao=gerar-receita]").ClickAsync();
            await ConfirmarSePerguntarAsync(s);
            await s.EsperarAsync();
            s.Passo("atestado de 1 dia");
            await p.Locator("#at-dias").FillAsync("1");
            await p.Locator("[data-acao=emitir-atestado]").ClickAsync();
            await ConfirmarSePerguntarAsync(s);
            await s.EsperarAsync();
            if (await p.Locator("[data-dias='30']").CountAsync() > 0)
            {
                s.Passo("retorno em 30 dias");
                await p.Locator("[data-dias='30']").ClickAsync();
                await p.Locator("[data-acao=pedir-retorno]").ClickAsync();
                await Expect(p.Locator("[data-retorno-pedido]")).ToBeVisibleAsync();
            }

            s.Passo("Finalizar atendimento");
            await p.Locator("[data-acao=finalizar]").ClickAsync();
            await p.Locator("[data-sim]").ClickAsync();
            await Expect(p).Not.ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
            s.Passo("Meu dia mostra o paciente atendido");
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
            var agendar = Ajuda.Janela(p, "Agendar");
            await Expect(agendar).ToBeVisibleAsync();
            await s.EsperarAsync();

            // O dia sugerido pode cair num dia em que a profissional não atende (19/11 depois da meia-noite: sábado, 12/12;
            // defeito D8). A recepção passa para o dia seguinte até achar horário, no máximo uma semana. O horário é o pop-out
            // de escolha (CampoEscolha, #51): sem opção livre, fecha no × e troca o dia.
            var livres = agendar.Locator("[data-escolha-popout='ag-hora'] [role=option]:not([aria-disabled=true])");
            for (var dia = 1; dia <= 7; dia++)
            {
                if (await agendar.Locator("[data-escolha-popout='ag-hora']").CountAsync() == 0) await agendar.Locator("#ag-hora").ClickAsync();
                if (await livres.CountAsync() > 0) break;
                await agendar.Locator("[data-escolha-popout='ag-hora'] .popout__fechar").ClickAsync();
                var data = DateOnly.ParseExact(await agendar.Locator("#ag-data").InputValueAsync(), "dd/MM/yyyy", Ajuda.PtBr).AddDays(1);
                s.Passo($"sem horário livre no dia sugerido: tenta {data:dd/MM}");
                await agendar.Locator("#ag-data").FillAsync(data.ToString("dd/MM/yyyy", Ajuda.PtBr));
                await agendar.Locator("#ag-data").PressAsync("Tab");
                await s.EsperarAsync();
            }

            await Ajuda.EscolherAsync(agendar, "ag-hora");
            await agendar.GetByRole(AriaRole.Button, new() { Name = "Agendar", Exact = true }).ClickAsync();
            await Expect(agendar).ToBeHiddenAsync();
        }, "médico atende e finaliza");

        // ───── 4. O caixa fecha ─────
        await Etapa("caixa fecha", async () =>
        {
            await PerfilAsync(s, "recepcao");
            await Menu.IrAsync(s, "Recepção", "Caixa do balcão");
            s.Passo("Fechar o caixa com a contagem cega");
            await p.Locator("[data-acao=fechar]").ClickAsync();
            await p.Locator("#fc-dinheiro").WaitForAsync();
            foreach (var campo in CamposDaContagem)
            {
                if (await p.Locator(campo).CountAsync() > 0)
                {
                    await p.Locator(campo).FillAsync(campo == "#fc-dinheiro" ? "450,00" : "0,00");
                    await p.Locator(campo).PressAsync("Tab");
                }
            }

            await p.Locator("[data-acao=confirmar-fechar]").ClickAsync();
            await Expect(p.Locator("[data-acao=abrir]")).ToBeVisibleAsync();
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
