using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// As telas da recepção sobre a prévia (o motor de verdade sobre dados fictícios em memória; hoje é quinta, 12/11/2026, 10h).
/// A regra é do motor (RecepcaoNoBancoTests); aqui, o que a tela promete: o esqueleto da v6, nenhum valor em dinheiro, e o
/// caminho da chegada ao atendido com a guia enviada ao faturamento.
/// </summary>
public class RecepcaoTelaTests : ContextoDasTelas
{
    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto)
        where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    /// <summary>
    /// v96 (dono, 30/11/2026: "coloca um calendário"): o dia do topo é um botão que abre o calendário; os dias em que a clínica não
    /// abre (domingo, na prévia) e os feriados ficam riscados; escolhido o dia, a lista vai para ele e o endereço guarda ?dia=;
    /// Esc fecha e devolve o foco ao botão. Prova negativa: sem o botão (a main 467b0aa0 tinha só o h2), o teste cai no 1º Find.
    /// </summary>
    [Fact]
    public void Dia_do_topo_abre_o_calendario_risca_o_fechado_e_o_escolhido_vai_para_o_endereco()
    {
        Services.AddScoped<ICalendarioDeDiasUteis>(_ => new SoOFeriado(new DateOnly(2026, 11, 20)));
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        var botao = t.Find("[data-calendario-do-dia] [data-acao=escolher-dia]");
        botao.GetAttribute("aria-expanded").Should().Be("false");
        botao.TextContent.Should().Contain("12/11");

        NaFila(t, () => botao.Click());
        Esperar(t, () => t.FindAll("#rd-dia-calendario [data-dia]").Count == 30);
        t.Find("[data-acao=escolher-dia]").GetAttribute("aria-expanded").Should().Be("true");
        t.Find("#rd-dia-calendario [data-dia='2026-11-12']").GetAttribute("aria-pressed").Should().Be("true", "o dia da tela vem marcado");
        Esperar(t, () => t.Find("#rd-dia-calendario [data-dia='2026-11-22']").GetAttribute("data-situacao") == "sem-atendimento");
        t.Find("#rd-dia-calendario [data-dia='2026-11-22']").Travado().Should().BeTrue("domingo a clínica da prévia não abre");
        t.Find("#rd-dia-calendario [data-dia='2026-11-20']").GetAttribute("data-situacao").Should().Be("feriado");
        t.Find("#rd-dia-calendario [data-dia='2026-11-13']").Travado().Should().BeFalse();

        // Esc fecha (lição 38: o foco volta ao botão, que o JS do navegador confere; aqui, o calendário some).
        NaFila(t, () => t.Find("[data-calendario-do-dia] [role=dialog]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("#rd-dia-calendario").Count == 0);
        t.Find("[data-acao=escolher-dia]").GetAttribute("aria-expanded").Should().Be("false");

        NaFila(t, () => t.Find("[data-acao=escolher-dia]").Click());
        Esperar(t, () => t.FindAll("#rd-dia-calendario [data-dia='2026-11-13']").Count == 1);
        NaFila(t, () => t.Find("#rd-dia-calendario [data-dia='2026-11-13']").Click());
        Esperar(t, () => t.Find("[data-dia]").GetAttribute("data-dia") == "2026-11-13");
        t.FindAll("#rd-dia-calendario").Should().BeEmpty("escolhido o dia, o calendário fecha");
        Services.GetRequiredService<NavigationManager>().Uri.Should().Contain("dia=2026-11-13", "o endereço guarda o dia, para recarregar nele");
    }

    [Fact]
    public void Dia_do_endereco_abre_a_recepcao_naquele_dia()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao?dia=2026-11-13");
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("[data-fila-lida]").Count == 1);
        t.Find("h2[data-dia]").GetAttribute("data-dia").Should().Be("2026-11-13");
        t.Find("[data-fila-lida]").GetAttribute("data-fila-lida").Should().Be("2026-11-13");
        RecepcaoDoDia.LerDia("13/11/2026").Should().BeNull("só aaaa-mm-dd; o resto abre hoje");
    }

    private sealed class SoOFeriado(DateOnly feriado) : ICalendarioDeDiasUteis
    {
        public bool EhDiaUtil(DateOnly data) => data != feriado;
        public DateOnly ProximoDiaUtil(DateOnly data) => data;
        public DateOnly SomarDiasUteis(DateOnly data, int dias) => data.AddDays(dias);
        public IReadOnlyList<Feriado> FeriadosDoAno(int ano) => ano == feriado.Year ? [new Feriado(feriado, "Feriado fictício", true)] : [];
    }

    /// <summary>
    /// v96 (robô das mudanças, PR #297): a frase do pacote passava por cima do profissional (o selo, em 768) e do "Chegou" (o lugar
    /// do Pagamento, em 390 e 1366). Agora o lugar diz "Pacote" com a sessão embaixo, e o selo repetido ao lado do nome sai.
    /// </summary>
    [Theory]
    [InlineData("Pacote Fisioterapia · 10 sessões · sessão 9 de 10 · resta 1", "Pacote", "sessão 9 de 10 · resta 1")]
    [InlineData("Pacote Fisioterapia · sessão 3 de 10", "Pacote", "sessão 3 de 10")]
    [InlineData("Pacote Fisioterapia · sessão 3 de 10 · vence em 30/11", "Pacote", "sessão 3 de 10 · vence em 30/11")]
    [InlineData("Coberto por pacote", "Coberto por pacote", null)]
    public void Pacote_no_lugar_do_pagamento_e_curto_com_a_sessao_embaixo(string frase, string curto, string? sessao) =>
        RecepcaoDoDia.PacoteNoLugar(frase).Should().Be((curto, sessao));

    /// <summary>Q12 (Qualidade, v116, 390): o pago em três formas cobria o nome; no lugar do Pagamento fica "Pago · 3 formas".</summary>
    [Theory]
    [InlineData("Pago · PIX + cartão de crédito + dinheiro", "Pago · 3 formas")]
    [InlineData("Pago · PIX + dinheiro", "Pago · 2 formas")]
    [InlineData("Pago · PIX", null)]
    [InlineData("Pago", null)]
    public void Pago_em_varias_formas_fica_curto_no_lugar_do_pagamento(string frase, string? curto) =>
        RecepcaoDoDia.PagoNoLugar(frase).Should().Be(curto);

    [Fact]
    public void Linha_com_pacote_nao_repete_o_pacote_em_selo_ao_lado_do_nome()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        var comPacote = t.FindAll("tr[data-linha]").Where(l => l.QuerySelector("[data-pacote-sessao]") is not null).ToList();
        comPacote.Should().NotBeEmpty("a prévia tem paciente com pacote");
        comPacote.Should().OnlyContain(l => l.QuerySelector(".col-folga [data-pagamento]") == null, "o pacote fica só no lugar do Pagamento");
        comPacote.Should().OnlyContain(l => l.QuerySelector("[data-slot=pagamento] [data-feito]")!.TextContent.Trim() == "Pacote");
    }

    [Fact]
    public void Recepcao_do_dia_e_uma_lista_so_com_receber_chegou_e_faltou_e_nenhum_valor_de_convenio()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.Find("h1").TextContent.Should().Be("Recepção");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("toda tela tem o ? que diz para que ela serve");
        // Dono, 26/11/2026: "SOMENTE dos botões Receber, Chegou e Faltou e tudo num único lugar".
        t.FindAll("[data-numeros-da-recepcao] [data-numero]").Select(n => n.GetAttribute("data-numero")).Should().Equal("agendados", "chegaram", "faltas", "a-receber");
        t.FindAll(".segmentado--abas, [role=tablist]").Where(e => e.Closest("[data-porta]") is null).Should().BeEmpty("uma lista só, sem abas (a barra da porta Recepção do dia leva às outras telas, v88)");
        t.FindAll("[data-faixa-profissional], [data-cobrar-no-dia], [data-alertas-da-mesa]").Should().BeEmpty("sem faixas antes da lista: a mesa mora na Mesa do dia, e o sino avisa");
        t.FindAll(".pagina__cab [data-dia]").Should().ContainSingle("o dia fica ao lado do título");
        t.FindAll(".lista--fixa").Should().ContainSingle("a lista rola por dentro: os números e a busca ficam à vista");
        t.FindAll("[data-paginacao] button, .paginacao button").Should().BeEmpty("o dia inteiro numa página só");
        var linhas = t.FindAll("tr[data-linha]");
        // v100 (CI da v99, 768): o WhatsApp do balcão é um ícone ao lado do nome, não um quarto lugar (a coluna espremia o paciente).
        linhas.Should().OnlyContain(l => l.QuerySelectorAll("[data-slot]").Length == 3, "em cada linha os três lugares: Pagamento, Chegada, Falta");
        t.FindAll("tr[data-linha] [data-acao-rapida]").Select(b => b.GetAttribute("data-acao-rapida")).Distinct()
            .Should().BeSubsetOf(["receber", "receber-extra", "chegada", "falta", "desfazer-falta"], "só Receber, Chegou e Faltou (e o Desfazer da falta de hoje, v110) na linha");
        // v89 (dono, 28/11/2026): "Agendar" é a ação principal do cabeçalho; nas linhas, o destaque é o próximo passo de cada paciente.
        t.FindAll(".pagina__cab .botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("agendar");
        t.FindAll(".botao--principal").Where(b => b.Closest(".pagina__cab") is null).Should().OnlyContain(b => b.Closest("[data-slot]") != null, "o destaque é o próximo passo de cada paciente, na linha");
        t.FindAll("tr[data-agora]").Count.Should().BeLessThanOrEqualTo(1, "a marca Próximo (antes Agora) é uma só");
        t.FindAll("tr[data-concluida]").Should().OnlyContain(l => l.QuerySelector("[data-acao-rapida=chegada]") == null, "quem já terminou não tem o que fazer na linha");
        SoParticularMostraValor(t);
    }

    [Fact]
    public void Particular_mostra_se_pagou_tem_a_aba_a_receber_e_o_vai_por_fica_sempre_aberto()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        Esperar(t, () => t.FindAll("tr[data-linha] [data-pagamento]").Count > 0);
        var selos = t.FindAll("tr[data-linha] [data-pagamento]").Select(c => c.GetAttribute("data-pagamento")).ToList();
        selos.Should().Contain(x => x.StartsWith("A receber", StringComparison.Ordinal), "particular sem recebimento no balcão");
        SoParticularMostraValor(t);

        // Um particular marcado: a chegada mostra o "Vai por" aberto, em Particular (v114; antes ficava atrás de "É por convênio?").
        var particular = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Particular", StringComparison.Ordinal) && l.QuerySelector("[data-pagamento]")?.GetAttribute("data-pagamento")?.StartsWith("A receber", StringComparison.Ordinal) == true
            && l.QuerySelector("[data-acao-rapida=chegada]") is not null);
        NaFila(t, () => particular.Click());
        Esperar(t, () => t.FindAll("[data-chegada]").Count == 1);
        t.FindAll("#ch-convenio").Should().ContainSingle("v114: o \"Vai por\" fica sempre aberto, nunca atrás de um link");
        t.Find("#ch-convenio").GetAttribute("data-valor").Should().Be("particular", "o horário foi marcado como particular");
        t.FindAll("[data-acao=por-convenio]").Should().BeEmpty("o link \"É por convênio?\" saiu");
        // Rodada v13 (dono): o particular paga na chegada. A conferência em cima, o recebimento embutido embaixo, no mesmo pop-out;
        // o pé dele faz os dois atos, e o "Registrar chegada" sozinho sai do rodapé (uma ação principal).
        particular.QuerySelector("[data-acao-rapida]")!.GetAttribute("data-acao-rapida").Should().Be("receber", "a linha a receber tem uma ação só");
        Esperar(t, () => t.FindAll("[data-receber-na-chegada] [data-pe-do-receber]").Count == 1);
        t.Find("[data-receber-na-chegada] [data-pe-do-receber]").TextContent.Should().Contain("e registrar chegada").And.Contain("Só registrar a chegada");
        t.FindAll("[data-acao=chegada]").Should().BeEmpty();
        t.FindAll("[data-acao=receber]").Where(b => b.Closest("[data-receber-na-chegada]") is null).Should().BeEmpty("o recebimento já está no pop-out");

        // Pacotes (dono, 25/11/2026): quem chega sem pacote pode comprar ali mesmo, quando algum pacote do catálogo cobre o
        // atendimento (consulta, na prévia; o exame não tem pacote e não mostra o botão). A venda abre NO LUGAR do check-in
        // (um pop-out por vez) e, ao cancelar, o check-in volta.
        var consulta = t.FindAll("tr[data-linha]").FirstOrDefault(l => l.TextContent.Contains("Particular", StringComparison.Ordinal) && l.TextContent.Contains("Consulta", StringComparison.Ordinal)
            && l.QuerySelector("[data-acao-rapida=receber]") is not null && l.QuerySelector("[data-acao-rapida=chegada]") is not null);   // ainda a chegar
        consulta.Should().NotBeNull("a prévia tem consulta particular a chegar e a receber");
        NaFila(t, () => consulta!.Click());
        Esperar(t, () => t.FindAll("[data-acao=vender-pacote-na-chegada]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=vender-pacote-na-chegada]").Click());
        Esperar(t, () => t.FindAll("[data-acao=confirmar-venda]").Count == 1);
        t.FindAll("[data-chegada]").Should().BeEmpty("um pop-out por vez: a venda abre no lugar do check-in");
        t.Find("[data-acao=confirmar-venda]").TextContent.Should().NotBeNullOrWhiteSpace("o botão diz o que falta ou o que vai acontecer");
        NaFila(t, () => t.FindAll("[data-flutuante] button").First(b => b.TextContent.Trim() == "Cancelar").Click());
        Esperar(t, () => t.FindAll("[data-chegada]").Count == 1);
    }

    [Fact]
    public void Chegada_confere_o_que_o_sistema_sabe_e_o_atendido_de_convenio_manda_a_guia_sem_mostrar_valor()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Lucas Henrique Barros", StringComparison.Ordinal)).Click());
        // v109: o horário por convênio pergunta como vai pagar hoje; a carteirinha aparece ao escolher o convênio.
        Esperar(t, () => t.FindAll("#ch-pagamento-convenio").Count == 1);
        NaFila(t, () => t.Find("#ch-pagamento-convenio").Click());
        Esperar(t, () => t.FindAll("#ch-carteirinha").Count == 1);
        t.Find("#ch-telefone").GetAttribute("value").Should().Be("(00) 90009-1009", "o telefone vem do cadastro");
        t.Find("#ch-carteirinha").GetAttribute("value").Should().Be("AUR-0042-5523", "a carteirinha do convênio no dia vem do cadastro");
        t.FindAll("[data-detalhe-grande] .flutua__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar chegada");

        NaFila(t, () => t.Find("[data-acao=chegada]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.StartsWith("Chegada registrada", StringComparison.Ordinal)));

        Esperar(t, () => t.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains("José Roberto Alves", StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("José Roberto Alves", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-acao=atendido]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=atendido]").Click());
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Guia enviada ao faturamento", StringComparison.Ordinal)));
        notificacoes.Itens.Should().NotContain(n => n.Texto.Contains("R$", StringComparison.Ordinal));
        SoParticularMostraValor(t);
    }

    [Fact]
    public void Agenda_mostra_o_dia_em_grade_com_o_livre_que_agenda_e_a_linha_do_agora()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__col").Count > 0);
        t.FindAll(".grade-agenda__cab .grade-agenda__nome").Select(c => c.TextContent).Should().Contain(["Dra. Lívia Moraes", "Psic. Rafael Queiroz", "Fga. Marina Albuquerque Sampaio"]);
        // v91: a grade saiu; todo profissional segue o horário da clínica, com livres normais (não encaixe) e sem "Defina a grade".
        t.FindAll("[data-sem-grade], [data-acao=definir-grade], [data-livre-sem-grade]").Should().BeEmpty();
        var colunaDoPsicologo = t.FindAll(".grade-agenda__col").Single(c => c.GetAttribute("aria-label") == "Agenda de Psic. Rafael Queiroz");
        colunaDoPsicologo.QuerySelectorAll("button.livre[data-livre]").Should().NotBeEmpty("o horário da clínica vale também para quem nunca teve grade");
        t.FindAll(".grade-agenda__cab[data-fechada]").Select(c => c.TextContent).Should().NotContain(c => c.Contains("Psic. Rafael Queiroz", StringComparison.Ordinal));
        t.FindAll("[data-agora]").Should().NotBeEmpty("hoje, a linha do agora corta a grade");
        t.FindAll(".grade-agenda__bloco").Should().NotBeEmpty();
        t.FindAll(".grade-agenda__bloco [data-agendamento]").Should().OnlyContain(b => !string.IsNullOrEmpty(b.GetAttribute("aria-label")), "o nome inteiro fica acessível");
        t.FindAll("button.livre:not(.livre--espera)").Should().NotBeEmpty("um clique no horário livre agenda");
        t.FindAll(".livre--espera[data-espera]").Should().NotBeEmpty("a vaga que combina com a lista de espera aparece marcada");
        t.FindAll(".pagina__cab .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Agendar");
        SoParticularMostraValor(t);

        // Layout fixo: o dia ao lado do título, os números numa linha só, a legenda e os cancelados em pop-out (fora da altura da grade).
        t.FindAll(".pagina__cab [data-dia]").Should().ContainSingle("o dia fica ao lado do título");
        t.FindAll("[data-numeros-da-agenda] [data-numero]").Should().BeEmpty("a agenda simples não repete os números do dia (dono, 26/11/2026)");
        t.FindAll(".barra-filtros button").Select(b => b.TextContent.Trim()).Should().NotContain(x => x.StartsWith("Tipo de atendimento", StringComparison.Ordinal) || x.StartsWith("Situação", StringComparison.Ordinal) || x.StartsWith("Mais filtros", StringComparison.Ordinal),
            "na agenda ficam a busca por paciente e o profissional");
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent).Should().NotContain(x => x.StartsWith("Pedem ação", StringComparison.Ordinal), "o que pede ação abre pelo \"Pede ação\" da Recepção do dia");
        t.FindAll(".legenda-da-agenda, [data-cancelados]").Should().BeEmpty("a legenda e os cancelados não ocupam a altura da grade");
        NaFila(t, () => t.Find("[data-acao=legenda]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=legenda] .legenda-da-agenda").Count == 1);
        t.Find("[data-popout-detalhe=legenda]").TextContent.Should().Contain("Encaixe").And.Contain("O paciente pediu para remarcar ou cancelar");
        if (t.FindAll("[data-acao=cancelados]").Count == 1)
        {
            var quantos = t.Find("[data-acao=cancelados]").TextContent.Split(' ')[^1];
            NaFila(t, () => t.Find("[data-acao=cancelados]").Click());
            Esperar(t, () => t.FindAll("[data-popout-detalhe=cancelados] [data-cancelado]").Count > 0);
            t.FindAll("[data-cancelados] [data-cancelado]").Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Should().Be(quantos, "o botão diz quantos foram cancelados");
            t.FindAll("[data-popout-detalhe=legenda]").Should().BeEmpty("um pop-out por vez");
        }

        // v89: o livre clicado abre o guia "Paciente novo + agendar" com o profissional, o dia, a hora e o tipo já escolhidos.
        var livre = t.FindAll("button.livre:not(.livre--espera)")[0];
        var quem = livre.GetAttribute("aria-label")!.Split(" em ")[0].Replace("Agendar com ", string.Empty, StringComparison.Ordinal);
        NaFila(t, () => livre.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] #ep-busca").Count == 1);
        var resumo = t.Find("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").TextContent;
        resumo.Should().MatchRegex("às [0-9]{2}:[0-9]{2}", "o horário clicado já vem escolhido").And.Contain(quem, "e o profissional");
        resumo.Should().Contain(" · ", "o tipo que o sistema sabe já vem escolhido");
    }

    [Fact]
    public async Task D072_o_horario_livre_de_cada_profissional_ja_vem_com_o_tipo_de_atendimento()
    {
        // Dossiê D072 (20/11): com vários tipos, vem o que ele mais usa. v95 (dono, adendo 3: "Retirar todo vínculo de especialidade"): sem
        // histórico, nada de palpite pela especialidade; a recepção escolhe o tipo (o guia diz "Escolha o tipo de atendimento.").
        var comHistorico = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Where(p => p.TipoMaisUsado is not null).Select(p => p.Nome).ToHashSet();
        var t = Abrir<Agenda>(x => x.FindAll("button.livre:not(.livre--espera)").Count > 0);
        var porProfissional = t.FindAll("button.livre:not(.livre--espera)")
            .GroupBy(b => b.GetAttribute("aria-label")!.Split(" em ")[0]).Select(g => g.Key).Take(4).ToList();
        porProfissional.Should().NotBeEmpty();
        foreach (var quem in porProfissional)
        {
            NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)").First(b => b.GetAttribute("aria-label")!.StartsWith(quem + " em ", StringComparison.Ordinal)).Click());
            // v89: o livre abre o guia; o "Com" do resumo traz o profissional e o tipo escolhido ("Nome · Tipo").
            Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").Count == 1);
            var nome = quem.Replace("Agendar com ", string.Empty, StringComparison.Ordinal);
            if (comHistorico.Contains(nome)) t.Find("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").TextContent.Should().Contain($"{nome} · ", $"{nome}: o tipo vem escolhido");
            else t.Find("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").TextContent.Should().NotContain($"{nome} · ", $"{nome}: sem histórico, nenhum palpite");
            NaFila(t, () => t.Find("[data-flutuante=paciente-agendar] .flutua__fechar button").Click());
            Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar]").Count == 0);
        }
    }

    [Fact]
    public async Task Agendar_pelo_botao_abre_o_guia_pede_o_paciente_e_depois_o_profissional_com_o_proximo_livre()
    {
        // v89 (dono, 28/11/2026): o Agendar abre o guia "Paciente novo + agendar"; cada passo diz o que falta.
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = Abrir<Agenda>(x => x.FindAll(".pagina__cab .botao--principal").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab .botao--principal").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='1'] #ep-busca").Count == 1);
        t.Find("[data-fluxo=paciente-agendar] [data-motivo-do-botao]").TextContent.Should().Be("Escolha o paciente ou cadastre.");
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        NaFila(t, () => t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='2'] #fa-com").Count == 1);
        t.Find("[data-fluxo=paciente-agendar] [data-motivo-do-botao]").TextContent.Should().Be("Escolha o horário.", "sem horário não se segue");
        EscolherNoChip(t, "fa-com", "Dra. Lívia Moraes");
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] [data-proximo-livre]").Count == 1);
        t.Find("[data-proximo-livre]").TextContent.Should().MatchRegex("às [0-9]{2}:[0-9]{2}", "o próximo horário livre vem sugerido");
    }

    [Fact]
    public void Paciente_sem_cadastro_se_pre_cadastra_dentro_do_Agendar_e_segue_escolhido()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".pagina__cab .botao--principal").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab .botao--principal").Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada Nova"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        t.FindAll("[data-fluxo=paciente-agendar] [data-pre-cadastro]").Should().ContainSingle("o pré-cadastro acontece dentro do guia do Agendar, sem sair para Pacientes");
        t.Find("#pr-nome").GetAttribute("value").Should().Be("Paciente Inventada Nova", "o que foi digitado na busca vira o nome");

        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro] [data-erro-campo]").Count > 0);

        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-1234"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        // v89: cadastrado, o guia segue para o passo 2 com o paciente escolhido (o resumo diz "cadastro novo").
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='2']").Count == 1);
        t.Find("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").TextContent.Should().Contain("Paciente Inventada Nova").And.Contain("cadastro novo");
        t.FindAll("[data-pre-cadastro]").Should().BeEmpty();
    }

    [Fact]
    public void Agendar_particular_confirma_com_o_valor_e_recebe_agora_no_mesmo_pop_out()
    {
        // B6 / rodada v13: o particular paga ao marcar ou na chegada. Marcado, o pop-out não fecha: mostra o valor e "Receber agora".
        var t = Abrir<Agenda>(x => x.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada Agendada"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4321"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        // v89: o livre abre o guia com o horário; cadastrado, o paciente leva ao passo 2.
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='2'] #fa-convenio").Count == 1);
        t.Find("#fa-convenio").GetAttribute("data-valor").Should().Be("particular");
        Esperar(t, () => !t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").Travado());
        NaFila(t, () => t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='3'] [data-confirmacao]").Count == 1);
        t.Find("#fa-pagamento [data-valor=pago]").GetAttribute("aria-checked").Should().Be("true", "o particular paga ao marcar: Pago agora já vem escolhido");
        t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").TextContent.Should().Contain("Agendar e receber R$");

        NaFila(t, () => t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] [data-receber-embutido]").Count == 1);
        t.FindAll("[data-flutuante]").Where(f => f.GetAttribute("data-flutuante") != "paciente-agendar").Should().BeEmpty("um pop-out por vez: o recebimento vem embutido no guia");
    }

    [Fact]
    public void Agendar_nasce_particular_e_o_convenio_e_a_excecao()
    {
        // v89: no guia, o convênio aparece no passo 2 (com o profissional) e nasce particular.
        var t = Abrir<Agenda>(x => x.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] #ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada Convenio"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4323"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("#fa-convenio").Count == 1);
        t.Find("#fa-convenio").GetAttribute("data-valor").Should().Be("particular", "clínica popular: o particular é o caminho principal, sem clique a mais");
    }

    [Fact]
    public void Agenda_abre_o_pop_out_do_paciente_com_contato_e_a_vaga_com_quem_espera()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__bloco").Count > 0);
        NaFila(t, () => t.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]")[0].Click());
        Esperar(t, () => t.FindAll("[data-popout-agendamento]").Count == 1);
        var popout = t.Find("[data-popout-agendamento]");
        popout.QuerySelectorAll("[data-acao]").Select(b => b.GetAttribute("data-acao")).Should().Contain(["confirmar", "contato", "remarcar", "cancelar"]);
        popout.QuerySelector("[data-faltas-do-paciente]").Should().NotBeNull("as faltas do paciente, só o número");

        NaFila(t, () => t.Find("[data-popout-agendamento] [data-acao=contato]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=contato]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-contato]").Click());
        Esperar(t, () => t.Markup.Contains("Escolha no que deu o contato.", StringComparison.Ordinal));

        var vaga = t.FindAll("button.livre--espera")[0];
        NaFila(t, () => vaga.Click());
        Esperar(t, () => t.FindAll("[data-quem-combina] [data-espera-id]").Count > 0);
        t.Find("[data-quem-combina]").QuerySelectorAll("[data-acao]").Select(b => b.GetAttribute("data-acao")).Should().Contain(["aceitou", "recusou"])
            .And.NotContain("avisar", "o aviso por mensagem nasce desligado: o botão nem aparece");
    }

    [Fact]
    public void Lista_de_espera_tem_a_ordem_de_oferecer_e_a_procura_traz_cinco_opcoes()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__col").Count > 0);
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.Contains("Lista de espera", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("tr[data-linha]").Should().HaveCount(6);
        t.FindAll("tr[data-linha]")[0].TextContent.Should().Contain("Urgente", "a prioridade maior vem primeiro");

        NaFila(t, () => t.Find(".pagina__cab [data-acao=achar-horario]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=achar-horario]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=procurar]").Click());
        Esperar(t, () => t.FindAll("[data-opcao]").Count > 0);
        t.FindAll("[data-opcao]").Should().HaveCount(5);
        t.Markup.Should().NotContain("R$");
    }

    [Fact]
    public void Pacientes_busca_e_mostra_a_ficha_com_as_carteirinhas_sem_dado_de_dinheiro()
    {
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("tr[data-linha]").Should().HaveCount(10, "10 por página, lidos do banco");
        TotalDaLista(t).Should().BeGreaterThan(10);
        NaFila(t, () => NaLista(t, "tr[data-linha]", l => l.TextContent.Contains("Rui Valadares Neto", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-carteirinha]").Count == 1);
        t.Find("[data-carteirinha]").TextContent.Should().Contain("Convênio Fictício F").And.Contain("Vencida");
        t.Markup.Should().NotContain("R$");
    }

    [Fact]
    public void Minha_agenda_mostra_os_pacientes_do_profissional_ligado_e_so_leitura()
    {
        var t = Abrir<MinhaAgenda>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.Find(".recepcao-data").TextContent.Should().StartWith("Dra. Lívia Moraes");
        t.FindAll("tr[data-situacao=chegou]").Should().NotBeEmpty("ela vê quem já chegou");
        // Dono, 26/11/2026: a agenda do médico tem só Chamar próximo (a ação principal) e o Atender da linha; chamar fora da vez fica no "Mais".
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("chamar-proximo");
        t.FindAll("tbody [data-acao=chamar], tbody [data-acao=evolucoes-do-paciente]").Should().BeEmpty();
        t.FindAll("tr[data-situacao=chegou] [data-acao=atender]").Should().NotBeEmpty("quem chegou se atende direto da agenda (pedido do dono, 17/11/2026)");
        t.FindAll("tr[data-situacao=agendado] [data-acao=atender]").Should().BeEmpty("quem não chegou ainda não se atende");
    }

    [Fact]
    public async Task O_sino_traz_o_que_pede_acao_da_recepcao_e_do_faturamento()
    {
        Services.GetRequiredService<IRelogio>();
        var central = Services.GetRequiredService<IAvisosDaCentral>();
        var avisos = await central.LerAsync();
        avisos.Itens.Should().Contain(a => a.Chave == "recepcao:confirmar:2026-11-13" && a.Href == "recepcao/agenda", "o selo do WhatsApp na agenda mostra quem não confirmou");
        avisos.Itens.Should().NotContain(a => a.Href.StartsWith("recepcao/pre-atendimento", StringComparison.Ordinal), "o pré-atendimento saiu (pedido do dono, 16/11/2026)");
        avisos.Itens.Should().Contain(a => a.Chave == "recepcao:carteirinhas");
        avisos.Itens.Should().Contain(a => a.Chave == "faturamento:sem-guia" && a.Href == "faturamento/atendimentos-sem-guia");
        avisos.Itens.Should().Contain(a => a.Chave.StartsWith("recepcao:espera:", StringComparison.Ordinal) && a.Href == "recepcao/agenda?visao=espera", "vaga que combina com a lista de espera");
        avisos.Itens.Where(a => a.Chave.StartsWith("recepcao:", StringComparison.Ordinal)).Should().OnlyContain(a => !(a.Apoio ?? string.Empty).Contains("R$", StringComparison.Ordinal));
    }

    /// <summary>
    /// Dono, 20/11/2026: o particular mostra "Pago · forma" ou "A receber R$ X" à vista; o convênio nunca mostra valor (vai para o
    /// faturamento). Antes a recepção não via valor nenhum; a regra nova vale só para o selo e o cobrar do particular.
    /// </summary>
    private static void SoParticularMostraValor(Bunit.IRenderedFragment t) =>
        t.FindAll("tr[data-linha]").Where(l => !l.TextContent.Contains("Particular", StringComparison.Ordinal))
            .All(l => !l.TextContent.Contains("R$", StringComparison.Ordinal)).Should().BeTrue("convênio nunca mostra valor na fila");
}
