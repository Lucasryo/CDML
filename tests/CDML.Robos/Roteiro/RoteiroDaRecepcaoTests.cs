using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O dia da recepção, de ponta a ponta: cadastrar e agendar quem é novo; receber quem chega, cobrar no
/// balcão (um clique duplo não cobra duas vezes) e levar até o atendido; e a regra de que a recepção não
/// vê dinheiro fora da cobrança dela.
/// </summary>
public sealed class RoteiroDaRecepcaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] TelasDoDinheiro = ["/pagar", "/receber", "/caixa", "/faturamento/guias"];

    [FatoDoRoteiro]
    public Task Paciente_novo_e_cadastrado_agendado_e_achado_na_busca() => RodarAsync("Roteiro · paciente novo", async s =>
    {
        var p = s.Pagina;
        var nome = $"Teodoro Fictício Andrade {Ajuda.Sufixo()}";

        // CI da v98 (dc969420): o "ver como" da prévia é de todos os robôs; sem escolher o perfil aqui, o robô herdava o do anterior
        // (o médico das Evoluções) e caía no acesso negado. Cada robô escolhe o seu.
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/recepcao/pacientes");
        s.Passo("Novo paciente");
        await p.GetByRole(AriaRole.Button, new() { Name = "Novo paciente" }).ClickAsync();
        var ficha = Ajuda.Janela(p, "Novo paciente");
        s.Passo($"preencher nome \"{nome}\", nascimento e telefone");
        await ficha.Locator("#pa-nome").FillAsync(nome);
        await ficha.Locator("#pa-nascimento").FillAsync("12/03/1985");
        await ficha.Locator("#pa-telefone").FillAsync("(00) 90000-4321");
        s.Passo("Cadastrar");
        await ficha.GetByRole(AriaRole.Button, new() { Name = "Cadastrar", Exact = true }).ClickAsync();
        await Expect(ficha).ToBeHiddenAsync();
        await s.ConferirAsync("depois de cadastrar");

        s.Passo($"buscar \"{nome}\"");
        await p.Locator("#pa-busca").FillAsync(nome);
        await Expect(p.GetByRole(AriaRole.Row).Filter(new() { HasText = nome })).ToHaveCountAsync(1);

        await s.IrParaAsync("/recepcao/agenda");
        await Ajuda.SairDoFeriadoNaAgendaAsync(p);   // hoje feriado: o Agendar do topo fica desligado (dossiê 7)
        s.Passo("Agendar (v89: abre o guia Paciente novo + agendar)");
        await p.Locator("[data-acoes-da-pagina] [data-acao=agendar]").ClickAsync();
        s.Passo("paciente pela busca, Dra. Lívia Moraes, o próximo horário livre, tipo Consulta, particular, a receber no dia");
        var (quando, com) = await Ajuda.AgendarPeloGuiaAsync(p, nome, "Dra. Lívia Moraes", "Consulta", "Particular");
        s.Passo($"agendado: {quando} com {com}");
        var diaEMes = System.Text.RegularExpressions.Regex.Match(quando, "[0-9]{2}/[0-9]{2}").Value;
        await Ajuda.FecharOGuiaAsync(p);
        await s.ConferirAsync("depois de agendar");

        await s.IrParaAsync("/recepcao/pacientes");
        s.Passo("a ficha mostra o próximo horário");
        await p.Locator("#pa-busca").FillAsync(nome);
        await Expect(p.GetByRole(AriaRole.Row).Filter(new() { HasText = nome })).ToContainTextAsync(diaEMes);
    });

    [FatoDoRoteiro]
    public Task Particular_chega_paga_no_balcao_uma_vez_so_e_e_atendido() => RodarAsync("Roteiro · chegada e balcão", async s =>
    {
        var p = s.Pagina;

        // CI da v98 (dc969420): o "ver como" da prévia é de todos os robôs; sem escolher o perfil aqui, o robô herdava o do anterior
        // (o médico das Evoluções) e caía no acesso negado. Cada robô escolhe o seu.
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/recepcao");
        s.Passo("a lista do dia: o primeiro particular ainda a chegar (com o Chegou) cujo profissional vem hoje");
        // v109: fora o coberto por pacote (não recebe na chegada), como nos outros roteiros do particular; rodado depois do
        // PrimeiroUsoSemTravas, a primeira linha era a "Paciente Fictícia do Pacote" e o recebimento não aparecia.
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "Particular" }).Filter(new() { HasNotText = "não vem" }).Filter(new() { HasNotText = "Pacote" })
            .Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).Filter(new() { HasNotText = Reservados.Marca }).First;
        var nome = (await linha.Locator("td").Nth(1).InnerTextAsync()).Split('\n')[0].Trim();
        nome.Should().NotBeNullOrWhiteSpace("a prévia tem particulares a chegar hoje");
        // Lição 64: a linha é a DESTE horário. O mesmo paciente pode ter dois horários hoje (sexta à tarde: a Bianca das 10:00, já
        // recebida por outro robô, e a das 13:30); só pelo nome, o robô abria a linha já recebida e não achava a chegada.
        var horario = (await linha.Locator("td").Nth(0).InnerTextAsync()).Trim()[..5];
        ILocator Dele() => p.Locator("tbody tr").Filter(new() { HasText = nome }).Filter(new() { HasTextRegex = new System.Text.RegularExpressions.Regex(@"^\s*" + System.Text.RegularExpressions.Regex.Escape(horario)) });

        await s.IrParaAsync("/recepcao/caixa");
        var recebimentosAntes = await p.Locator("tbody tr").Filter(new() { HasText = nome }).CountAsync();

        await s.IrParaAsync("/recepcao");
        s.Passo($"abrir {nome}: a conferência em cima e o recebimento embaixo, no mesmo pop-out (rodada v13: paga na chegada)");
        await Dele().First.Locator("[data-paciente]").ClickAsync();
        await Ajuda.ParticularSePerguntarAsync(p);   // v109: com carteirinha no cadastro, a chegada pergunta como vai pagar
        var receber = p.Locator("[data-receber-na-chegada]");
        await Expect(receber).ToBeVisibleAsync();
        s.Passo("forma Dinheiro");
        await Ajuda.AbaAsync(receber.Locator("#aba-dinheiro"));
        var valor = await receber.Locator("#rb-valor").InputValueAsync();
        if (string.IsNullOrWhiteSpace(valor) || valor == "0,00")
        {
            // Sem preço na tabela, a tela pede o valor e o motivo (fica no comprovante e na trilha).
            s.Passo("sem preço na tabela: valor 150,00 e o motivo");
            await receber.Locator("#rb-valor").FillAsync("150,00");
            await receber.Locator("#rb-valor").PressAsync("Tab");
            await receber.Locator("#rb-motivo").FillAsync("Valor combinado com a gerência");
            await receber.Locator("#rb-motivo").PressAsync("Tab");
        }

        s.Passo("clique DUPLO em \"Receber R$ X e registrar chegada\" (não pode cobrar duas vezes)");
        await receber.GetByRole(AriaRole.Button, new() { NameRegex = new("^Receber R\\$.* e registrar chegada$") }).DblClickAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de receber e registrar a chegada");

        await s.IrParaAsync("/recepcao/caixa");
        s.Passo("o Caixa do balcão tem exatamente um recebimento novo do paciente");
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = nome })).ToHaveCountAsync(recebimentosAntes + 1);

        await s.IrParaAsync("/recepcao");
        s.Passo("Iniciar atendimento e Marcar atendido (no detalhe do paciente: a linha só tem Receber, Chegou e Faltou)");
        await Dele().First.Locator("[data-paciente]").ClickAsync();
        // No detalhe grande: a linha também tem a próxima ação (coluna da ação rápida), por isso o botão é o do detalhe.
        await p.Locator("[data-detalhe-grande]").GetByRole(AriaRole.Button, new() { Name = "Iniciar atendimento", Exact = true }).ClickAsync();
        // A tela grava, anima e relê antes de aceitar o próximo clique (um clique durante a gravação é ignorado, de propósito,
        // contra o duplo clique): espera a linha mudar antes de "Marcar atendido".
        var linhaDoPaciente = Dele().First;
        await Expect(linhaDoPaciente).ToContainTextAsync(new System.Text.RegularExpressions.Regex("em atendimento", System.Text.RegularExpressions.RegexOptions.IgnoreCase), new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await p.Locator("[data-detalhe-grande]").GetByRole(AriaRole.Button, new() { Name = "Marcar atendido", Exact = true }).ClickAsync();
        await Expect(Dele().Filter(new() { HasTextRegex = new("em atendimento", System.Text.RegularExpressions.RegexOptions.IgnoreCase) })).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await Ajuda.FecharDetalheAsync(p);
        s.Passo("a linha do paciente diz que ele foi atendido");
        await Expect(Dele().First).ToContainTextAsync(new System.Text.RegularExpressions.Regex("atendido|saiu às"));
    });

    /// <summary>
    /// Achado do explorador: uma busca de 300 letras virava um chip mais largo que a tela (Recepção, Contas a receber).
    /// Passa por toda tela que tem a barra de filtros, em 1024 px.
    /// </summary>
    [FatoDoRoteiro]
    public Task Busca_longa_nao_empurra_nenhuma_tela_para_o_lado() => RodarAsync("Roteiro · busca longa", async s =>
    {
        var falhas = new List<string>();
        foreach (var tela in Telas.Todas)
        {
            await s.IrParaAsync(tela);
            var busca = s.Pagina.Locator(".barra-filtros input[id$='-busca']").First;
            if (await busca.CountAsync() == 0 || !await busca.IsVisibleAsync())
            {
                continue;
            }

            s.Passo($"{tela}: digitar 300 letras na busca e Tab");
            await busca.FillAsync(new string('x', 300));
            await busca.PressAsync("Tab");
            await s.EsperarAsync();
            var problemas = await s.Vigia.ConferirAsync(s.Pagina);
            if (problemas.Count > 0)
            {
                falhas.Add($"{tela}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync("Roteiro · busca longa", s, 1024, problemas);
            }
        }

        Assert.True(falhas.Count == 0, string.Join("\n", falhas));
    }, largura: 1024);

    [FatoDoRoteiro]
    public Task Recepcao_nao_ve_dinheiro_fora_da_cobranca_dela() => RodarAsync("Roteiro · recepção sem dinheiro", async s =>
    {
        var p = s.Pagina;
        s.Passo("ver como Recepção");
        await p.GotoAsync("/previa/ver-como?perfil=recepcao");
        try
        {
            // O Caixa do balcão é a exceção da decisão do dono: ali ela vê os recebimentos DELA de hoje. O Orçamento do particular
            // (recepção v8 A, pedido do dono em 16/11) é a outra: o preço da tabela é o que a recepção informa ao paciente.
            // Dono, 20/11/2026: a Recepção do dia e a Agenda mostram o selo do particular ("Pago · PIX" ou "A receber R$ X") e o
            // "A receber R$ X" (em atenção) de quem chegou sem pagar: a responsabilidade de cobrar é da recepção. As outras telas seguem sem dinheiro.
            foreach (var tela in Telas.DaRecepcao.Where(t => t is not "/recepcao/caixa" and not "/recepcao/orcamentos" and not "/recepcao" and not "/recepcao/agenda"))
            {
                await s.IrParaAsync(tela);
                var texto = await p.Locator("main").InnerTextAsync();
                texto.Should().NotContain("R$", $"a recepção não vê dinheiro em {tela} (docs/modulos/recepcao.md)");
            }

            foreach (var tela in TelasDoDinheiro.Where(t => t is not "/caixa"))
            {
                await s.IrParaAsync(tela);
                (await p.Locator("main").InnerTextAsync()).Should().NotContain("R$", $"a recepção não abre {tela}");
            }

            // O favorito antigo /caixa (navegação por setor, 25/11): a barreira leva a recepção ao caixa DELA (o do balcão), nunca ao
            // caixa do dia do financeiro.
            s.Passo("/caixa leva a recepção ao caixa do balcão");
            await p.GotoAsync("/caixa");
            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/recepcao/caixa"));
        }
        finally
        {
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }
    });
}
