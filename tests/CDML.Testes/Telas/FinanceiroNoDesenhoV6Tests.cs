using Bunit;
using Bunit.TestDoubles;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using CDML.Web.Telas;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// As demais telas do financeiro no esqueleto da v6 (prévia, hoje 12/11/2026): Conciliação, Caixa, Fechamento, Régua de
/// cobrança, Recorrentes, Previsão e Fluxo. Cada uma tem o "?" ao lado do título (sem parágrafo explicativo), a faixa de
/// indicadores com fio, no máximo UMA ação principal por vista e a lista com fio, sem cartão por linha.
/// </summary>
public class FinanceiroNoDesenhoV6Tests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private static void Pronta(IRenderedFragment t) => Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("p.so-leitor[role=status]").Count == 0);

    private IRenderedComponent<T> Abrir<T>(string endereco) where T : IComponent
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(endereco);
        var t = RenderComponent<T>();
        Pronta(t);
        return t;
    }

    /// <summary>O "?" da tela: um só, ao lado do título; aberto, diz para que serve e explica os termos. Sem parágrafo sob o título.</summary>
    private static void TemAAjuda(IRenderedFragment t, string titulo, string serve, params string[] termos)
    {
        t.Find("header.painel-cab h1").TextContent.Should().Be(titulo);
        t.FindAll("header.painel-cab p").Should().BeEmpty("a tela se explica pelos rótulos e pelo \"?\", não por parágrafo sob o título");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-popout-ajuda]").Should().BeEmpty("a ajuda nasce fechada");
        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        var ajuda = t.Find("[data-popout-ajuda]");
        ajuda.QuerySelector(".ajuda-tela__serve")!.TextContent.Should().Contain(serve);
        ajuda.QuerySelectorAll("dt").Select(d => d.TextContent).Should().Equal(termos);
        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        t.FindAll("[data-popout-ajuda]").Should().BeEmpty();
    }

    private static string SemEspaco(string texto) => new(texto.Where(c => !char.IsWhiteSpace(c)).ToArray());

    private static void FaixaComFio(IRenderedFragment t, params string[] rotulos)
    {
        t.FindAll(".indicador__rotulo").Select(r => r.TextContent).Should().Equal(rotulos);
        t.FindAll(".indicador .icone").Where(i => !i.ParentElement!.ClassList.Contains("indicador__rotulo")).Should().BeEmpty("indicador não leva pastilha de ícone: só a seta de quem abre detalhe");
    }

    // ───────────────────────────── Conciliação ─────────────────────────────

    [Fact]
    public void Conciliacao_tem_o_esqueleto_da_v6_e_os_pares_numa_caixa_so()
    {
        var t = Abrir<Conciliacao>("conciliacao");

        TemAAjuda(t, "Conciliação bancária", "Compara o extrato do banco com os lançamentos do sistema", "Conciliar", "Sugerida", "Sem par", "Diferença a explicar");
        FaixaComFio(t, "Linhas do extrato", "Saldo no extrato em 11 nov", "Saldo pelo sistema", "Diferença a explicar");
        t.FindAll("[data-chip]").Select(c => c.TextContent).Should().Equal("A resolver6", "Sugeridas3", "Sem par3", "Conciliadas3");
        t.FindAll(".pares-caixa").Should().ContainSingle("os pares ficam numa caixa só, com fio entre as linhas");
        t.FindAll(".pares-caixa li.par").Should().HaveCount(6);
        t.FindAll("[data-trilha-conciliacao] .trilha__contador").Should().ContainSingle("o processo continua na Trilha viva");
        t.FindAll(".botao--principal").Should().ContainSingle("com sugestões a conferir, a única ação principal é a da etapa da trilha")
            .Which.GetAttribute("data-acao-trilha").Should().Be("confirmar-sugeridas");
        t.Find("[data-acao=importar]").ClassList.Should().Contain("botao--secundario");
        t.FindAll("[data-acao=confirmar], [data-acao=confirmar-aprender], [data-acao=lancar-linha]").Should().HaveCount(8).And.OnlyContain(b => b.ClassList.Contains("botao--texto"), "na linha, a ação rápida é botão de texto");
    }

    [Fact]
    public void Conciliacao_le_o_filtro_do_endereco_e_o_devolve_quando_troca()
    {
        var t = Abrir<Conciliacao>("conciliacao?situacao=sem");
        t.Find("[data-chip=sem]").GetAttribute("aria-pressed").Should().Be("true");
        t.FindAll("li.par").Should().HaveCount(3).And.OnlyContain(l => l.ClassList.Contains("par--sem"));

        NaFila(t, () => t.Find("[data-chip=conciliadas]").Click());
        Esperar(t, () => t.Find("[data-chip=conciliadas]").GetAttribute("aria-pressed") == "true");
        Nav.Uri.Should().EndWith("conciliacao?situacao=conciliadas");
        t.FindAll("li.par").Should().OnlyContain(l => l.ClassList.Contains("par--conciliado"));

        NaFila(t, () => t.Find("[data-chip=resolver]").Click());
        Esperar(t, () => t.Find("[data-chip=resolver]").GetAttribute("aria-pressed") == "true");
        Nav.Uri.Should().EndWith("conciliacao", "a lista de partida não entra no endereço");

        Enderecos.FiltroDaConciliacaoEm("xyz").Should().Be(Enderecos.AResolver, "valor desconhecido abre na lista de partida");
        Enderecos.Conciliacao(Enderecos.SemPar).Should().Be("conciliacao?situacao=sem");
        Enderecos.Conciliacao().Should().Be("conciliacao");
    }

    [Fact]
    public void Na_conciliacao_a_diferenca_abre_o_detalhe_no_lugar_um_por_vez_com_a_porta_para_as_sem_par()
    {
        var t = Abrir<Conciliacao>("conciliacao");

        NaFila(t, () => t.Find("[data-indicador-abre=linhas]").Click());
        t.Find("[data-popout-detalhe=linhas]").TextContent.Should().Contain("Conciliadas").And.Contain("Sem par");
        t.Find("[data-popout-detalhe=linhas] [data-popout-ja]").TextContent.Should().Contain("já mostra");

        NaFila(t, () => t.Find("[data-indicador-abre=diferenca]").Click());
        t.FindAll("[data-popout-detalhe=linhas]").Should().BeEmpty("um pop-out por vez");
        var pop = t.Find("[data-popout-detalhe=diferenca]");
        pop.TextContent.Should().Contain("Saldo no extrato").And.Contain("Saldo pelo sistema");
        pop.QuerySelectorAll("[data-popout-sem-par] li").Should().HaveCount(3);
        pop.QuerySelector("[data-popout-filtrar]")!.TextContent.Should().Be("Mostrar na lista as 3 sem par", "a porta só promete o número que a lista vai mostrar");

        NaFila(t, () => t.Find("[data-popout-filtrar]").Click());
        Esperar(t, () => t.Find("[data-chip=sem]").GetAttribute("aria-pressed") == "true");
        t.FindAll("[data-popout-detalhe=diferenca]").Should().BeEmpty("a porta fecha o pop-out");
        t.FindAll("li.par").Should().HaveCount(3);
        Nav.Uri.Should().EndWith("conciliacao?situacao=sem");

        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        NaFila(t, () => t.Find("[data-indicador-abre=linhas]").Click());
        t.FindAll("[data-popout-ajuda]").Should().BeEmpty("abrir um número fecha a ajuda");
    }

    // ───────────────────────────── Caixa ─────────────────────────────

    private IRenderedComponent<TelaDoCaixa> CaixaAberto()
    {
        var t = Abrir<TelaDoCaixa>("caixa");
        NaFila(t, () => t.Find("[data-acao=abrir]").Click());
        Esperar(t, () => t.FindAll("#a-saldo").Count == 1);
        NaFila(t, () => t.Find("#a-saldo").Change("200,00"));
        NaFila(t, () => t.Find("[data-acao=confirmar-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-acao=fechar]").Count == 1 && t.FindAll(".sobreposto").Count == 0);
        return t;
    }

    [Fact]
    public void Caixa_tem_o_esqueleto_da_v6_e_uma_acao_principal_fechado_ou_aberto()
    {
        var t = Abrir<TelaDoCaixa>("caixa");

        TemAAjuda(t, "Caixa do dia", "Acompanha o dinheiro, o Pix e o cartão recebidos na recepção no dia", "Suprimento", "Sangria", "Esperado na gaveta");
        t.Find("[data-dia-do-caixa]").TextContent.Should().Be("12/11/2026");
        t.FindAll("[data-estado=vazio]").Should().ContainSingle("caixa não aberto tem cara de vazio, com a saída");
        t.FindAll(".botao--principal").Should().ContainSingle("a ação principal é a do estado vazio").Which.TextContent.Should().Contain("Abrir o caixa");
        t.Find("[data-acao=abrir]").ClassList.Should().Contain("botao--secundario", "o atalho do título é contorno");

        t = CaixaAberto();
        t.FindAll(".indicador").Should().HaveCount(4);
        t.FindAll(".indicador__rotulo")[0].TextContent.Should().Be("Esperado na gaveta");
        t.FindAll(".indicador .icone").Where(i => !i.ParentElement!.ClassList.Contains("indicador__rotulo")).Should().BeEmpty();
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("fechar");
        t.FindAll("[data-acao=suprimento], [data-acao=sangria]").Should().HaveCount(2).And.OnlyContain(b => b.ClassList.Contains("botao--secundario"));
        (t.FindAll("table.tabela").Count(x => x.Closest("[data-balcao-conferencia]") is null) + t.FindAll("[data-estado=vazio]").Count)
            .Should().Be(1, "os movimentos em tabela com fio; sem movimento, o estado vazio (o balcão da recepção para conferir vem à parte)");
    }

    [Fact]
    public void No_caixa_o_dinheiro_esperado_abre_os_movimentos_em_dinheiro_um_pop_out_por_vez()
    {
        var t = CaixaAberto();

        NaFila(t, () => t.Find("[data-indicador-abre=gaveta]").Click());
        var pop = t.Find("[data-popout-detalhe=gaveta]");
        pop.TextContent.Should().Contain("Esperado na gaveta").And.Contain("Troco na abertura");
        SemEspaco(pop.QuerySelector(".popout__total")!.TextContent).Should().Be(SemEspaco(t.Find("[data-indicador=gaveta]").TextContent), "o pop-out mostra o mesmo número do indicador");
        pop.QuerySelectorAll("button[data-acao], .botao").Should().BeEmpty("pop-out de número é só leitura");

        if (t.FindAll("[data-indicador-abre=pix]").Count == 1)
        {
            NaFila(t, () => t.Find("[data-indicador-abre=pix]").Click());
            t.FindAll("[data-popout-detalhe=gaveta]").Should().BeEmpty("um pop-out por vez");
            t.Find("[data-popout-detalhe=pix]").TextContent.Should().Contain("Pix");
        }

        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        t.FindAll("[data-popout-detalhe]").Should().BeEmpty("a ajuda fecha o pop-out do número");
    }

    // ───────────────────────────── Fechamento ─────────────────────────────

    [Fact]
    public void Fechamento_tem_o_esqueleto_da_v6_com_a_trilha_do_processo_e_listas_com_fio()
    {
        var t = Abrir<TelaDoFechamento>("fechamento");

        TemAAjuda(t, "Fechamento do mês", "Confere o que falta, trava o mês e libera o pacote do contador.", "Fechar o mês", "Reabrir", "Pacote do contador");
        t.Find("header.painel-cab #fechamento-mes").TextContent.Should().Contain("em aberto", "o mês escolhido fica no título, ao lado das ações");
        t.FindAll("[data-trilha-fechamento] li.etapa").Select(e => e.GetAttribute("data-id")).Should().Equal("conferir", "fechar", "pacote");
        t.Find("[data-trilha-fechamento] li[data-id=conferir]").ClassList.Should().Contain("etapa--espera");
        t.FindAll("[data-trilha-fechamento] [data-acao-trilha]").Should().BeEmpty("fechar continua no botão da tela, com a permissão dele");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("fechar-mes");
        t.FindAll("[data-conferencia] .cartao, [data-meses-fechados] .cartao").Should().BeEmpty("lista com fio, sem cartão em volta");
        t.FindAll("[data-conferencia] li[data-item=pendente]").Should().NotBeEmpty();
        t.FindAll("[data-conferencia] li[data-item=pendente] a").Should().OnlyContain(a => a.TextContent == "Resolver" && a.ClassList.Contains("botao--texto"));
        // Teste do gestor (24/11): o aviso não leva o selo "Pronto" nem conta como item conferido.
        t.FindAll("[data-conferencia] li[data-item=aviso] [data-selo]").Should().OnlyContain(s => s.TextContent == "Aviso");
        var conferiveis = t.FindAll("[data-conferencia] li[data-item=pronto], [data-conferencia] li[data-item=pendente]").Count;
        t.Find("[data-conferencia] .secao__cab .num").TextContent.Should().EndWith($"de {conferiveis} " + (conferiveis == 1 ? "item conferido" : "itens conferidos"));
        t.FindAll("[data-meses-fechados] table.tabela thead th").Select(h => h.TextContent).Should().Equal("Mês", "Situação", "Por", "Quando", "Pacote");
    }

    [Fact]
    public void A_trilha_do_fechamento_so_traduz_o_que_o_servico_devolveu()
    {
        static FechamentoDoMes Mes(EstadoDoMes estado, params bool[] prontos) => new(2026, 10, estado,
            prontos.Select((p, i) => new ItemDoFechamento($"Item {i + 1}", p, p ? null : "falta conferir", null)).ToList(),
            estado == EstadoDoMes.Fechado ? "Camila Rodrigues" : null, estado == EstadoDoMes.Fechado ? new DateTimeOffset(2026, 11, 3, 9, 30, 0, TimeSpan.FromHours(-3)) : null, []);
        static EstadoDaEtapa[] Estados(EstadoTrilha e) => e.Etapas.Select(x => x.Estado).ToArray();

        var pendente = TrilhaDoFechamento.Montar(Mes(EstadoDoMes.Aberto, true, false, false));
        Estados(pendente).Should().Equal(EstadoDaEtapa.Espera, EstadoDaEtapa.Pendente, EstadoDaEtapa.Pendente);
        pendente.Etapas[0].Detalhe.Should().Be("2 itens pendentes");
        pendente.Etapas[0].Selo.Should().Be("Precisa de você");
        pendente.Etapas[0].Subs!.Select(s => s.Detalhe).Should().Equal("pronto", "pendente", "pendente");
        pendente.Etapas.Should().OnlyContain(e => e.Acao == null, "a trilha do fechamento não leva ação");
        pendente.Link.Should().BeNull("o pacote só existe para mês fechado");
        pendente.Contexto.Should().Be("Outubro de 2026");

        var pronto = TrilhaDoFechamento.Montar(Mes(EstadoDoMes.Aberto, true, true));
        Estados(pronto).Should().Equal(EstadoDaEtapa.Feita, EstadoDaEtapa.Espera, EstadoDaEtapa.Pendente);
        pronto.Etapas[0].Detalhe.Should().Be("2 itens conferidos");

        var fechado = TrilhaDoFechamento.Montar(Mes(EstadoDoMes.Fechado, true, true), "conferir");
        Estados(fechado).Should().Equal(EstadoDaEtapa.Feita, EstadoDaEtapa.Feita, EstadoDaEtapa.Feita);
        fechado.Etapas[1].Detalhe.Should().StartWith("por Camila Rodrigues em 03/11/2026");
        fechado.Link!.Href.Should().Be("fechamento/pacote?mes=2026-10");
        fechado.Aberta.Should().Be("conferir");
    }

    // ───────────────────────────── Régua de cobrança ─────────────────────────────

    [Fact]
    public void Cobranca_tem_o_esqueleto_da_v6_e_o_devedor_abre_logo_abaixo_da_linha()
    {
        var t = Abrir<TelaDaRegua>("cobranca");

        TemAAjuda(t, "Régua de cobrança", "Mostra quem está em atraso, o que a régua vai enviar e o que a equipe precisa fazer hoje", "Régua", "Etapa", "Faixa de atraso", "Pausa");
        FaixaComFio(t, "Total vencido", "1 a 5 dias", "6 a 15 dias", "16 a 30 dias");
        t.Find("[data-indicador=total]").ClassList.Should().Contain("indicador--vencido");
        t.FindAll(".botao--principal").Should().BeEmpty("a inadimplência é leitura: as ações ficam no detalhe do devedor");
        t.FindAll(".grade--lado, aside.detalhe").Should().BeEmpty("o detalhe abre no lugar, não num painel ao lado");

        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Carlos Eduardo Silva", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("tr.tabela__detalhe [data-historico]").Count == 1 && t.Find("[data-historico]").TextContent.Contains("O que já foi feito", StringComparison.Ordinal));
        t.Find("tr.tabela__detalhe").PreviousElementSibling!.TextContent.Should().Contain("Carlos Eduardo Silva", "o detalhe nasce logo abaixo da linha escolhida");
        t.FindAll("[data-historico] [data-acao=promessa], [data-historico] [data-acao=pausa-pedido], [data-historico] [data-acao=contestacao], [data-historico] [data-acao=nao-quer-receber], [data-historico] [data-acao=enviar-agora]")
            .Should().HaveCount(5, "nenhuma ação do devedor saiu");
    }

    [Fact]
    public void Na_cobranca_o_total_vencido_abre_os_devedores_no_lugar_um_pop_out_por_vez()
    {
        var t = Abrir<TelaDaRegua>("cobranca");

        NaFila(t, () => t.Find("[data-indicador-abre=total]").Click());
        var pop = t.Find("[data-popout-detalhe=total]");
        pop.QuerySelectorAll(".lista-curta__linha").Should().HaveCount(4, "os quatro devedores que o total soma");
        SemEspaco(pop.QuerySelector(".popout__total")!.TextContent).Should().Be(SemEspaco(t.Find("[data-indicador=total]").TextContent));
        pop.QuerySelectorAll("button[data-acao]").Should().BeEmpty("pop-out de número é só leitura");

        NaFila(t, () => t.Find("[data-indicador-abre=faixa-2]").Click());
        t.FindAll("[data-popout-detalhe=total]").Should().BeEmpty("um pop-out por vez");
        t.FindAll("[data-popout-detalhe=faixa-2] .lista-curta__linha").Should().ContainSingle("só quem está na faixa").Which.TextContent.Should().Contain("Carlos Eduardo Silva");
    }

    [Fact]
    public void Cobranca_devolve_a_aba_ao_endereco_e_as_tarefas_ficam_numa_lista_com_fio()
    {
        var t = Abrir<TelaDaRegua>("cobranca");

        NaFila(t, () => t.Find("#aba-tarefas").Click());
        Esperar(t, () => t.FindAll("[data-tarefa]").Count == 2);
        Nav.Uri.Should().EndWith("cobranca?aba=tarefas");
        t.FindAll("ul.lista-fio > li[data-tarefa]").Should().HaveCount(2);
        t.FindAll("[data-tarefa].cartao, [data-tarefa] .cartao").Should().BeEmpty("nada de cartão por tarefa");
        t.FindAll(".botao--principal").Should().BeEmpty();

        NaFila(t, () => t.Find("#aba-etapas").Click());
        Esperar(t, () => t.FindAll("[data-acao=editar-etapa]").Count == 6);
        Nav.Uri.Should().EndWith("cobranca?aba=etapas");
        t.FindAll(".botao--principal").Should().ContainSingle("uma ação principal por vista: ligar a régua OU nova etapa");

        NaFila(t, () => t.Find("#aba-inadimplencia").Click());
        Esperar(t, () => t.FindAll(".indicador").Count == 4);
        Nav.Uri.Should().EndWith("cobranca", "a aba de partida não entra no endereço");
        Enderecos.AbaDaCobrancaEm("modelos").Should().Be("etapas");
        Enderecos.AbaDaCobrancaEm("xyz").Should().Be("inadimplencia");
    }

    // ───────────────────────────── Recorrentes ─────────────────────────────

    [Fact]
    public void Recorrentes_tem_o_esqueleto_da_v6_com_filtros_de_situacao_que_contam()
    {
        var t = Abrir<Recorrentes>("recorrentes");

        TemAAjuda(t, "Contas recorrentes", "Guarda as despesas que se repetem", "Recorrente", "Próximo lançamento", "Pausada");
        FaixaComFio(t, "Por mês, das ativas", "Ativas", "Próximo lançamento");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("nova-recorrente");
        t.FindAll("[data-acao=pausar]").Should().NotBeEmpty().And.OnlyContain(b => b.ClassList.Contains("botao--texto"));

        var linhas = t.FindAll("tr[data-linha]").Count;
        var ativas = t.FindAll("tr[data-linha]").Count(l => l.TextContent.Contains("Ativa", StringComparison.Ordinal));
        t.FindAll("[data-chip]").Select(c => c.TextContent).Should().Equal($"Todas{linhas}", $"Ativas{ativas}", $"Pausadas{linhas - ativas}");
        t.Find("[data-indicador=ativas]").TextContent.Should().Be(ativas.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SemEspaco(t.Find("tfoot").TextContent).Should().EndWith(SemEspaco(t.Find("[data-indicador=por-mes]").TextContent).Replace("R$", string.Empty, StringComparison.Ordinal), "o total da lista e o número de topo são a mesma soma");

        NaFila(t, () => t.Find("[data-chip=ativas]").Click());
        t.Find("[data-chip=ativas]").GetAttribute("aria-pressed").Should().Be("true");
        t.FindAll("tr[data-linha]").Should().HaveCount(ativas).And.OnlyContain(l => l.TextContent.Contains("Ativa", StringComparison.Ordinal));
    }

    // ───────────────────────────── Previsão ─────────────────────────────

    [Fact]
    public void Previsao_tem_o_esqueleto_da_v6_e_cada_horizonte_abre_o_detalhe_no_lugar()
    {
        var t = Abrir<Previsao>("previsao");

        TemAAjuda(t, "Previsão de caixa", "Mostra para onde o saldo vai nos próximos 30, 60 e 90 dias", "Saldo previsto", "Menor saldo", "Recebimento atrasado");
        FaixaComFio(t, "Saldo hoje", "Em 30 dias", "Em 60 dias", "Em 90 dias");
        t.FindAll(".botao--principal").Should().BeEmpty("tela de leitura: as portas são secundárias");
        t.FindAll("header.painel-cab a.botao").Select(a => a.GetAttribute("href")).Should().Equal("pagar", "fluxo");
        t.FindAll("p.dica").Should().BeEmpty("a explicação foi para o \"?\"");

        NaFila(t, () => t.Find("[data-indicador-abre=h30]").Click());
        var pop = t.Find("[data-popout-detalhe=h30]");
        pop.QuerySelectorAll("dt").Select(d => d.TextContent).Take(3).Should().Equal("Saldo hoje", "Entradas previstas", "Saídas previstas");
        SemEspaco(pop.QuerySelector(".popout__total")!.TextContent).Should().Be(SemEspaco(t.Find("[data-indicador=h30]").TextContent));
        pop.QuerySelector("[data-porta]")!.GetAttribute("href").Should().Be("pagar");

        NaFila(t, () => t.Find("[data-indicador-abre=h90]").Click());
        t.FindAll("[data-popout-detalhe]").Should().ContainSingle("um pop-out por vez").Which.GetAttribute("data-popout-detalhe").Should().Be("h90");
    }

    // ───────────────────────────── Fluxo e resultado ─────────────────────────────

    [Fact]
    public void Fluxo_tem_o_esqueleto_da_v6_e_a_visao_vai_e_volta_pelo_endereco()
    {
        var t = Abrir<FluxoEResultado>("fluxo");

        TemAAjuda(t, "Fluxo de caixa e resultado", "Mostra quanto entrou e saiu no mês, contra o previsto, e quanto a clínica ganhou no mês.", "Caixa", "Competência", "Previsto e realizado");
        t.FindAll(".indicador").Should().HaveCount(4);
        t.FindAll(".indicador .icone").Should().BeEmpty();
        t.FindAll(".botao--principal").Should().BeEmpty("tela de leitura");
        t.FindAll("header.painel-cab #fluxo-periodo, header.painel-cab [id^=fluxo-periodo]").Should().NotBeEmpty("o período fica no título");

        NaFila(t, () => t.Find("#aba-resultado").Click());
        Esperar(t, () => t.FindAll(".indicador__rotulo").Any(r => r.TextContent == "Resultado do mês"));
        Nav.Uri.Should().EndWith("fluxo?aba=resultado");
        t.FindAll(".indicador").Should().HaveCount(3);

        NaFila(t, () => t.Find("#aba-fluxo").Click());
        Esperar(t, () => t.FindAll(".indicador__rotulo").Any(r => r.TextContent == "Entrou"));
        Nav.Uri.Should().EndWith("fluxo", "a visão de partida não entra no endereço");

        var direto = Abrir<FluxoEResultado>("fluxo?aba=resultado");
        direto.Find("#aba-resultado").GetAttribute("aria-selected").Should().Be("true");
    }

    [Fact]
    public void Nova_recorrente_e_etapa_da_regua_abrem_no_popout_grande_com_a_previa_ao_lado()
    {
        var r = Abrir<Recorrentes>("recorrentes");
        NaFila(r, () => r.Find("[data-acao=nova-recorrente]").Click());
        Esperar(r, () => r.FindAll("#r-credor").Count == 1);
        var rec = r.Find("[data-flutuante=recorrente]");
        rec.ClassList.Should().Contain("modal--detalhe").And.Contain("modal--acao").And.NotContain("lateral");
        rec.QuerySelector(".flutua__miniatura").Should().NotBeNull();

        var c = Abrir<TelaDaRegua>("cobranca?aba=etapas");
        Esperar(c, () => c.FindAll("[data-acao=editar-etapa]").Count == 6);
        NaFila(c, () => c.FindAll("[data-acao=editar-etapa]")[0].Click());
        Esperar(c, () => c.FindAll("#e-texto").Count == 1);
        var etapa = c.Find("[data-flutuante=etapa]");
        etapa.ClassList.Should().Contain("modal--detalhe").And.NotContain("lateral");
        etapa.QuerySelector(".flutua__miniatura").Should().NotBeNull();
        etapa.QuerySelector(".detalhe-grande__colunas [data-previa-etapa]").Should().NotBeNull("a prévia fica ao lado do texto, não embaixo");
    }
}
