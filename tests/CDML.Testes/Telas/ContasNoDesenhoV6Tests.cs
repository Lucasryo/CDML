using Bunit;
using Bunit.TestDoubles;
using CDML.Aplicacao.Portas;
using CDML.Web;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas;

/// <summary>
/// Contas a receber e Contas a pagar no esqueleto da v6 (prévia, hoje 12/11/2026): título com o "?", faixa de
/// indicadores, filtros com contagem, lista em tabela, a lista na largura toda, o detalhe da linha no pop-out
/// grande (DetalheGrande) e UMA ação principal, no rodapé dele. E os três estados, com caras diferentes.
/// </summary>
public class ContasNoDesenhoV6Tests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private static void Pronta(IRenderedFragment t) => Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll(".vazio, .falha").Count > 0));
    /// <summary>As linhas da lista do filtro (todas as páginas: o "de N" do pé).</summary>
    private static int Linhas(IRenderedFragment t) => TotalDaLista(t);
    private static AngleSharp.Dom.IElement Linha(IRenderedFragment t, string texto) => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(texto, StringComparison.Ordinal));
    private static void ClicarNaLinha(IRenderedFragment t, string texto) => NaFila(t, () => Linha(t, texto).Click());

    private IRenderedComponent<ContasAReceber> Receber(string consulta = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"receber{consulta}");
        var t = RenderComponent<ContasAReceber>();
        Pronta(t);
        return t;
    }

    private IRenderedComponent<ContasAPagar> Pagar(string consulta = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pagar{consulta}");
        var t = RenderComponent<ContasAPagar>();
        Pronta(t);
        return t;
    }

    // ───────────────────────────── Contas a receber ─────────────────────────────

    [Fact]
    public void Receber_tem_o_esqueleto_da_v6_e_nenhum_cartao_por_linha()
    {
        var t = Receber();
        Esperar(t, () => t.Find("[data-chip=hoje]").TextContent.EndsWith('2'));

        t.Find("header h1").TextContent.Should().Be("Contas a receber");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll(".indicador").Should().HaveCount(4);
        t.FindAll(".indicador__rotulo").Select(r => r.TextContent).Should().Equal("Em aberto", "Vencido", "Vence hoje", "Recebido");
        t.FindAll(".indicador .icone").Should().OnlyContain(i => i.ParentElement!.ClassList.Contains("indicador__rotulo"), "indicador não leva pastilha de ícone: só a seta de quem abre detalhe");
        t.FindAll("[data-chip]").Select(c => c.TextContent).Should().Equal("Em aberto10", "Vencidos2", "Vence hoje2", "Recebidos em parte1", "Recebidos1", "Todos11");
        t.FindAll("table.tabela thead th").Select(h => h.TextContent).Should().Equal("Devedor", "Valor", "Vencimento", "Ação");
        t.Find("tfoot tr").Children.Sum(c => int.Parse(c.GetAttribute("colspan") ?? "1", System.Globalization.CultureInfo.InvariantCulture)).Should().Be(4, "o rodapé fecha com as quatro colunas");
        t.FindAll("aside.detalhe").Should().BeEmpty("a lista ocupa a largura toda: o detalhe abre no pop-out grande");
        t.FindAll("[data-detalhe-grande]").Should().BeEmpty("sem linha escolhida não há pop-out");
        t.FindAll("tr.tabela__detalhe").Should().BeEmpty("o detalhe não abre mais abaixo da linha");
        t.FindAll(".linha-v5, .chip-resumo, .receber-v5__lista").Should().BeEmpty("a lista é tabela com fio, não cartão por linha");
        t.FindAll(".botao--principal").Should().BeEmpty("a ação principal mora no pé do detalhe; na linha, Receber é botão de texto");
        t.FindAll("[data-acao=receber]").Should().HaveCount(10).And.OnlyContain(b => b.ClassList.Contains("botao--texto"));
    }

    [Fact]
    public void Os_numeros_do_topo_vem_do_servico_e_o_recebido_em_parte_continua_a_vista()
    {
        var t = Receber();
        Esperar(t, () => t.Find("[data-chip=hoje]").TextContent.EndsWith('2'));
        string Numero(string qual) => t.Find($"[data-indicador={qual}]").TextContent.Replace(" ", string.Empty, StringComparison.Ordinal);

        Numero("aberto").Should().Be("R$29.416,48");
        Numero("vencido").Should().Be("R$6.066,44");
        Numero("hoje").Should().Be("R$3.355,05");
        Numero("recebido").Should().Be("R$380,00");
        t.Find("[data-indicador=vencido]").ClassList.Should().Contain("indicador--vencido");
        t.FindAll(".indicador__apoio").Select(a => a.TextContent.Replace(" ", " ", StringComparison.Ordinal)).Should().Equal(
            "10 títulos · 1 recebido em parte (R$ 800,00)", "2 títulos", "2 títulos", "1 título quitado");

        var ana = Linha(t, "Ana Paula Ferreira");
        ana.QuerySelector("[data-ja-recebido]")!.TextContent.Replace(" ", " ", StringComparison.Ordinal).Should().Be("já recebido R$ 487,50");
        ana.QuerySelector("[data-prazo-do-titulo]")!.TextContent.Should().Be("hoje");
        ana.QuerySelector("[data-prazo-do-titulo]")!.Closest(".celula")!.QuerySelector(".celula__sub")!.TextContent.Should().Be("12/11/2026", "a data inteira fica sob o prazo");
        t.Find("tfoot").TextContent.Should().Contain("Saldo desta lista (10 títulos)");
        t.Find("[data-saldo-da-lista]").TextContent.Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be("R$29.416,48");
    }

    [Fact]
    public void Sem_os_totais_do_servico_o_indicador_mostra_a_contagem_e_nunca_um_palpite()
    {
        Services.AddScoped<IContasAReceber>(sp =>
        {
            var real = ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAReceberDaPrevia>(sp);
            return Espia.De<IContasAReceber>(real, nameof(IContasAReceber.ListarAsync), _ => { }, a => SemTotaisAsync(real, (FiltroDeTitulos)a[0]!));
        });
        var t = Receber("?situacao=vencido");
        Esperar(t, () => t.Find("[data-chip=hoje]").TextContent.EndsWith('2'));

        t.Find("[data-indicador=aberto]").TextContent.Should().Be("10 títulos", "sem total do serviço e sem a lista em aberto em mãos, só a contagem");
        t.Find("[data-indicador=vencido]").TextContent.Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be("R$6.066,44", "a lista é a dos vencidos: o saldo dela é o total");
        t.Find("[data-indicador=recebido]").TextContent.Should().Be("1 título");
    }

    private static async Task<ListaDeTitulos> SemTotaisAsync(CDML.Web.Previa.ContasAReceberDaPrevia real, FiltroDeTitulos f) => await real.ListarAsync(f) with { Totais = null };

    [Fact]
    public void A_linha_escolhida_abre_o_detalhe_no_popout_grande_com_a_unica_acao_principal_no_rodape()
    {
        var t = Receber();
        ClicarNaLinha(t, "Ana Paula Ferreira");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] .historico li").Count > 0);

        var linha = Linha(t, "Ana Paula Ferreira");
        linha.GetAttribute("aria-selected").Should().Be("true");
        var detalhe = t.Find("[data-detalhe-grande]");
        detalhe.GetAttribute("aria-label").Should().Be("Detalhe do título");
                detalhe.QuerySelector("[data-detalhe]")!.GetAttribute("data-detalhe").Should().Be(linha.GetAttribute("data-linha"), "o pop-out grande mostra a linha clicada");
        t.FindAll("tr.tabela__detalhe").Should().BeEmpty("o detalhe fica no pop-out grande, não abaixo da linha");
        detalhe.QuerySelector("h2")!.TextContent.Should().Be("Ana Paula Ferreira");
        detalhe.QuerySelector(".flutua__apoio [data-prazo-do-titulo]")!.TextContent.Should().Be("hoje");
        detalhe.QuerySelector(".flutua__apoio")!.TextContent.Should().Contain("Particular");
        detalhe.QuerySelectorAll("[data-dados-do-titulo] dt").Select(d => d.TextContent).Should().Equal("Descrição", "Vencimento", "Valor");
        detalhe.QuerySelectorAll("[data-dados-do-titulo] dd").Select(d => d.TextContent.Replace("\u00a0", " ", StringComparison.Ordinal)).Should().Equal("Particular · recibo 1204", "12/11/2026", "R$ 1.287,50");
        detalhe.TextContent.Replace(" ", " ", StringComparison.Ordinal).Should().Contain("R$ 487,50 recebidos · resta R$ 800,00 · vence 12/11/2026").And.Contain("Lançado · Particular · recibo 1204");
        detalhe.QuerySelector(".barra-titulo")!.GetAttribute("aria-label")!.Replace(" ", " ", StringComparison.Ordinal).Should().Be("R$ 487,50 recebidos de R$ 1.287,50");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("registrar");
        detalhe.QuerySelector(".flutua__pe [data-acao=registrar]").Should().NotBeNull("a ação principal fica no rodapé do pop-out");
        detalhe.QuerySelector("[data-acao=recibo]")!.TextContent.Should().Be("Recibo");

        // Um detalhe por vez; clicar de novo na linha escolhida NÃO fecha: fechar é no × (ou no Esc).
        ClicarNaLinha(t, "Operadora Exemplo");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1 && Linha(t, "Operadora Exemplo").GetAttribute("aria-selected") == "true");
        t.Find("[data-detalhe-grande] h2").TextContent.Should().Be("Operadora Exemplo");
        t.Find("[data-detalhe-grande] [data-acao=recibo]").TextContent.Should().Be("Recibo com PIX para cobrar");
        ClicarNaLinha(t, "Operadora Exemplo");
        Linha(t, "Operadora Exemplo").GetAttribute("aria-selected").Should().Be("true");
        t.FindAll("[data-detalhe-grande] [data-detalhe]").Should().ContainSingle();
        NaFila(t, () => t.Find("[data-detalhe-grande] .flutua__fechar button").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 0);
        t.FindAll("tr[aria-selected=true]").Should().BeEmpty();
        t.FindAll("[data-detalhe-grande]").Should().BeEmpty("sem linha escolhida o pop-out fecha");
    }

    [Fact]
    public void Recibo_do_particular_sai_formal_com_numero_no_ano_cpf_extenso_e_codigo_de_conferencia()
    {
        var t = Receber();
        ClicarNaLinha(t, "Ana Paula Ferreira");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=recibo]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe-grande] [data-acao=recibo]").Click());
        Esperar(t, () => t.FindAll("[data-recibo-formal]").Count == 1);
        t.FindAll(".sobreposto h2")[^1].TextContent.Should().MatchRegex(@"Recibo nº \d{4}/2026");
        t.Find("[data-recibo-pagador]").TextContent.Should().Contain("CPF 123.456.789-09", "CPF completo de quem pagou");
        t.Find("[data-recibo-extenso]").TextContent.Should().Contain("reais");
        t.Find("[data-recibo-codigo]").TextContent.Should().MatchRegex(@"[A-Z0-9]{4}-[A-Z0-9]{6}");
        t.FindAll("[data-recibo-cancelado]").Should().BeEmpty();
    }

    [Fact]
    public void Registrar_recebimento_no_pe_do_detalhe_abre_a_frase_e_o_recebimento_muda_a_linha()
    {
        var t = Receber();
        ClicarNaLinha(t, "José Roberto Alves");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=registrar]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe-grande] [data-acao=registrar]").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] .flutua__pe [data-popout-recebimento] #r-valor").Count == 1 && t.FindAll("[data-ultima-vez]").Count == 1);
        t.Find("#r-valor").GetAttribute("value").Should().Be("418,90");
        t.FindAll("[data-popout-recebimento]").Should().ContainSingle("um recebimento por vez, nascido do botão clicado");

        // O botão da linha leva o recebimento para a linha (continua um só).
        NaFila(t, () => Linha(t, "José Roberto Alves").QuerySelector("[data-acao=receber]")!.Click());
        Esperar(t, () => t.FindAll("tr[data-linha] [data-popout-recebimento] #r-valor").Count == 1 && t.FindAll("[data-ultima-vez]").Count == 1);
        t.FindAll("[data-popout-recebimento]").Should().ContainSingle();

        EscolherNoChip(t, "r-forma", "Pix");
        NaFila(t, () => t.Find("#r-conta").Click());
        Esperar(t, () => t.FindAll("[id^=r-conta-op-]").Count > 0);
        NaFila(t, () => t.FindAll("[id^=r-conta-op-]")[0].Click());
        Esperar(t, () => !t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled"));
        NaFila(t, () => t.Find("[data-acao=confirmar-baixa]").Click());
        Esperar(t, () => t.FindAll("[data-popout-recebimento]").Count == 0 && Linhas(t) == 9);
        t.FindAll("tr[data-linha]").Should().NotContain(l => l.TextContent.Contains("José Roberto Alves", StringComparison.Ordinal), "recebido inteiro, o título sai da lista em aberto");
        Esperar(t, () => t.Find("[data-chip=recebido]").TextContent.EndsWith('2'));
        t.FindAll("[data-detalhe-grande] [data-detalhe]").Should().BeEmpty("a linha saiu da lista: o detalhe dela fecha");
    }

    [Fact]
    public void Teclas_da_lista_R_abre_o_recebimento_da_linha_escolhida_e_Esc_fecha()
    {
        var t = Receber();
        ClicarNaLinha(t, "Convênio Fictício B");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);

        NaFila(t, () => Linha(t, "Convênio Fictício B").KeyDown(new KeyboardEventArgs { Key = "r" }));
        Esperar(t, () => t.FindAll("[data-popout-recebimento] #r-valor").Count == 1 && t.FindAll("[data-ultima-vez]").Count == 1);
        t.Find("#r-valor").GetAttribute("value").Should().Be("8.615,50");

        // Esc dentro do recebimento fecha só o recebimento; o detalhe fica.
        NaFila(t, () => t.Find("[data-popout-recebimento]").KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-popout-recebimento]").Count == 0);
        t.FindAll("[data-detalhe-grande] [data-detalhe]").Should().ContainSingle();

        // Esc com o foco na linha fecha o detalhe.
        NaFila(t, () => Linha(t, "Convênio Fictício B").KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 0);

        // Esc com o foco dentro do pop-out também fecha.
        ClicarNaLinha(t, "Convênio Fictício B");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe-grande] [data-acao=recibo]").KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 0 && t.FindAll("tr[aria-selected=true]").Count == 0);
    }

    [Fact]
    public async Task Enter_na_linha_e_j_k_da_tabela_escolhem_a_linha_e_abrem_o_recebimento()
    {
        var t = Receber();
        var tabela = t.FindComponent<TabelaExtrato<TituloAReceber>>();

        await tabela.InvokeAsync(() => tabela.Instance.Mover(1));
        await tabela.InvokeAsync(() => tabela.Instance.Mover(1));
        Esperar(t, () => t.FindAll("tr[aria-selected=true] [data-devedor]").Select(d => d.TextContent).SequenceEqual(["Carlos Eduardo Silva"]) && t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);
        await tabela.InvokeAsync(() => tabela.Instance.Mover(-1));
        Esperar(t, () => t.Find("tr[aria-selected=true] [data-devedor]").TextContent == "Operadora Exemplo");

        // Enter com o foco numa linha: a ação é a DAQUELA linha, que passa a ser a escolhida.
        var convenioB = Linha(t, "Convênio Fictício B").GetAttribute("data-linha")!;
        await tabela.InvokeAsync(() => tabela.Instance.AbrirLinha(convenioB));
        Esperar(t, () => t.FindAll("[data-popout-recebimento] #r-valor").Count == 1 && t.FindAll("[data-ultima-vez]").Count == 1);
        t.Find("tr[aria-selected=true] [data-devedor]").TextContent.Should().Be("Convênio Fictício B");
        t.Find("#r-valor").GetAttribute("value").Should().Be("8.615,50");
    }

    [Fact]
    public void O_indicador_Vencido_abre_o_detalhe_no_lugar_e_a_porta_dele_filtra_a_lista()
    {
        var t = Receber();
        Esperar(t, () => t.Find("[data-chip=hoje]").TextContent.EndsWith('2'));
        NaFila(t, () => t.Find("[data-indicador-abre=vencido]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=vencido] .lista-curta__linha").Count == 2);

        var pop = t.Find("[data-popout-detalhe=vencido]");
        pop.GetAttribute("role").Should().Be("dialog");
        pop.GetAttribute("aria-label").Should().Be("Títulos vencidos");
        pop.QuerySelector(".popout__total")!.TextContent.Replace(" ", " ", StringComparison.Ordinal).Should().Be("R$ 6.066,44", "o total do pop-out é o do indicador");
        pop.QuerySelector("[data-popout-filtrar]")!.TextContent.Should().Be("Mostrar na lista os 2 títulos vencidos");

        // Um pop-out por vez: o "?" fecha o do indicador, e o outro indicador fecha o "?".
        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        Esperar(t, () => t.FindAll("[data-popout-ajuda]").Count == 1 && t.FindAll("[data-popout-detalhe]").Count == 0);
        t.Find("[data-popout-ajuda]").TextContent.Should().Contain("Mostra o que a clínica tem a receber").And.Contain("Recebido em parte");
        NaFila(t, () => t.Find("[data-indicador-abre=hoje]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=hoje] .lista-curta__linha").Count == 2 && t.FindAll("[data-popout-ajuda]").Count == 0);
        t.Find("[data-popout-detalhe=hoje] [data-popout-filtrar]").TextContent.Should().Be("Mostrar na lista os 2 títulos que vencem hoje");

        NaFila(t, () => t.Find("[data-indicador-abre=vencido]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=vencido] [data-popout-filtrar]").Count == 1 && t.FindAll("[data-popout-detalhe]").Count == 1);
        NaFila(t, () => t.Find("[data-popout-filtrar]").Click());
        Esperar(t, () => Linhas(t) == 2 && t.FindAll("[data-popout-detalhe]").Count == 0);
        t.Find("[data-chip=vencido]").GetAttribute("aria-pressed").Should().Be("true");
        Nav.Uri.Should().EndWith("/receber?situacao=vencido");

        // Com a lista já filtrada, o pop-out não oferece o mesmo filtro de novo.
        NaFila(t, () => t.Find("[data-indicador-abre=vencido]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=vencido] [data-popout-ja]").Count == 1);
        t.FindAll("[data-popout-filtrar]").Should().BeEmpty();
    }

    [Fact]
    public void O_pop_out_do_indicador_que_nao_consegue_ler_diz_que_falhou()
    {
        var falhar = false;
        Services.AddScoped<IContasAReceber>(sp => Espia.De<IContasAReceber>(ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAReceberDaPrevia>(sp), nameof(IContasAReceber.ListarAsync), _ => { },
            a => falhar && ((FiltroDeTitulos)a[0]!).Situacao == SituacaoDoTitulo.Vencido ? Task.FromException<ListaDeTitulos>(new TimeoutException("sem resposta")) : null));
        var t = Receber();
        Esperar(t, () => t.Find("[data-chip=hoje]").TextContent.EndsWith('2'));
        falhar = true;
        NaFila(t, () => t.Find("[data-indicador-abre=vencido]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=vencido] [data-popout-falha]").Count == 1);
        t.Find("[data-popout-falha]").TextContent.Should().Contain("Não consegui ler os títulos");
        Linhas(t).Should().Be(10, "a falha fica dentro do pop-out; a lista continua");
    }

    [Fact]
    public void Recibo_sai_do_detalhe_e_Nova_conta_continua_no_topo_como_acao_secundaria()
    {
        var t = Receber();
        ClicarNaLinha(t, "Ana Paula Ferreira");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=recibo]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe-grande] [data-acao=recibo]").Click());
        Esperar(t, () => t.FindAll(".sobreposto").Count == 2 && t.FindAll(".sobreposto")[^1].TextContent.Contains("Pagador", StringComparison.Ordinal));
        t.FindAll(".sobreposto")[^1].TextContent.Should().Contain("Ana Paula Ferreira", "o recibo abre sobre o detalhe grande");

        var nova = t.Find("[data-acao=nova]");
        nova.TextContent.Should().Be("Nova conta");
        nova.ClassList.Should().Contain("botao--secundario");
    }

    [Fact]
    public void Nova_conta_recusada_mostra_o_erro_junto_do_campo_e_nada_e_lancado()
    {
        var t = Receber();
        NaFila(t, () => t.Find("[data-acao=nova]").Click());
        Esperar(t, () => t.FindAll("#n-quem option").Count > 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-nova]").Click());
        Esperar(t, () => t.FindAll(".sobreposto .campo--erro .erro-msg").Count > 0);
        t.FindAll(".sobreposto .campo--erro .erro-msg").Should().OnlyContain(e => e.TextContent.Length > 10, "o erro é uma frase junto do campo");
        Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Titulos.Should().HaveCount(11);
    }

    [Fact]
    public void Quem_so_ve_nao_tem_Receber_na_linha_nem_no_detalhe_nem_Nova_conta()
    {
        Services.AddScoped<IUsuarioAtual, SoVer>();
        var t = Receber();
        ClicarNaLinha(t, "Operadora Exemplo");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);
        t.FindAll("[data-acao=receber], [data-acao=registrar], [data-acao=nova], .botao--principal").Should().BeEmpty();
        t.FindAll("[data-detalhe-grande] [data-acao=recibo]").Should().ContainSingle("o recibo é leitura");
    }

    [Fact]
    public void Receber_carregando_vazio_do_filtro_e_falha_tem_caras_diferentes()
    {
        var falhar = false;
        var segurar = new TaskCompletionSource();
        Services.AddScoped<IContasAReceber>(sp =>
        {
            var real = ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAReceberDaPrevia>(sp);
            return Espia.De<IContasAReceber>(real, nameof(IContasAReceber.ListarAsync), _ => { },
                a => falhar ? Task.FromException<ListaDeTitulos>(new TimeoutException("sem resposta")) : DepoisAsync(segurar.Task, real, (FiltroDeTitulos)a[0]!));
        });
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber?busca=ninguem-com-este-nome");
        var t = RenderComponent<ContasAReceber>();

        // Carregando: esqueleto, sem lista, sem vazio, sem falha.
        t.FindAll("[data-estado=carregando]").Should().ContainSingle();
        t.Markup.Should().Contain("Carregando as contas a receber");
        t.FindAll(".vazio, .falha, tr[data-linha]").Should().BeEmpty();

        // Vazio do filtro: borda tracejada, a saída "Limpar", e os filtros continuam.
        segurar.SetResult();
        Esperar(t, () => t.FindAll(".vazio").Count == 1);
        t.Find(".vazio").TextContent.Should().Contain("Nenhum título encontrado").And.Contain("Limpar busca e filtros");
        t.FindAll(".falha, [data-estado=carregando]").Should().BeEmpty();
        NaFila(t, () => t.Find(".vazio button").Click());
        Esperar(t, () => Linhas(t) == 11);
        Nav.Uri.Should().EndWith("/receber?situacao=todas", "limpar tira a busca e mostra todos");

        // Falha: outra cara, diz que nada foi alterado e dá a saída "Tentar de novo".
        falhar = true;
        NaFila(t, () => t.Find("[data-chip=vencido]").Click());
        Esperar(t, () => t.FindAll(".falha").Count == 1);
        t.Find(".falha").GetAttribute("role").Should().Be("alert");
        t.Find(".falha").TextContent.Should().Contain("Falha ao carregar as contas a receber").And.Contain("Nenhum título foi alterado");
        t.FindAll(".vazio, tr[data-linha]").Should().BeEmpty("não consegui ler nunca se parece com não há nada");
        falhar = false;
        NaFila(t, () => t.Find(".falha button").Click());
        Esperar(t, () => Linhas(t) == 2);
    }

    private static async Task<ListaDeTitulos> DepoisAsync(Task quando, CDML.Web.Previa.ContasAReceberDaPrevia real, FiltroDeTitulos f)
    {
        await quando;
        return await real.ListarAsync(f);
    }

    // ───────────────────────────── Contas a pagar ─────────────────────────────

    [Fact]
    public void Pagar_tem_o_esqueleto_da_v6_e_Lancar_conta_e_secundaria()
    {
        var t = Pagar();
        Esperar(t, () => t.Find("[data-chip=hoje]").TextContent.EndsWith('3'));

        t.Find("header h1").TextContent.Should().Be("Contas a pagar");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll(".indicador__rotulo").Select(r => r.TextContent).Should().Equal("Vence hoje", "Vencido", "A pagar no mês", "Pago no mês");
        t.FindAll("[data-chip]").Select(c => c.TextContent).Should().Equal("Em aberto8", "Vence hoje3", "Vencidas3", "Aguardando aprovação1", "Pagas1", "Todas10");
        t.FindAll("table.tabela thead th").Select(h => h.TextContent).Should().Equal("Credor", "Valor", "Situação e vencimento", "Ação");
        t.FindAll("thead th, tbody tr[data-linha]:first-child td, tfoot td").Should().NotContain(c => c.ClassList.Contains("col-larga") || c.ClassList.Contains("col-media"),
            "nenhuma coluna some por largura");
        t.FindAll("aside.detalhe").Should().BeEmpty("a lista ocupa a largura toda: o detalhe abre no pop-out grande");
        t.FindAll("[data-detalhe-grande]").Should().BeEmpty();
        var medilar = Linha(t, "Distribuidora Medilar");
        medilar.QuerySelector(".selo")!.TextContent.Should().Be("Vence hoje", "a situação continua na linha");
        medilar.QuerySelectorAll(".celula__sub").Select(s => s.TextContent).Should().Contain("12/11/2026", "o vencimento fica sob a situação");
        t.FindAll(".botao--principal").Should().BeEmpty("a ação principal mora no pé do detalhe");
        t.Find("[data-acao=lancar]").ClassList.Should().Contain("botao--secundario");
        Linha(t, "Distribuidora Medilar").QuerySelector("[data-parcela]")!.TextContent.Should().Be("1 de 2", "a parcela fica sob o valor");
        t.Find("tfoot").TextContent.Should().Contain("Total desta lista (8 contas)");
        t.Find("tfoot tr").Children.Sum(c => int.Parse(c.GetAttribute("colspan") ?? "1", System.Globalization.CultureInfo.InvariantCulture)).Should().Be(4, "o rodapé fecha com as quatro colunas");
    }

    [Fact]
    public void A_conta_escolhida_abre_o_detalhe_com_categoria_e_parcela_e_Registrar_pagamento_no_pe()
    {
        var t = Pagar();
        ClicarNaLinha(t, "Distribuidora Medilar");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);

        var detalhe = t.Find("[data-detalhe-grande]");
        detalhe.GetAttribute("aria-label").Should().Be("Detalhe da conta");
        detalhe.QuerySelector("[data-detalhe]")!.GetAttribute("data-detalhe").Should().Be(Linha(t, "Distribuidora Medilar").GetAttribute("data-linha"), "o pop-out grande mostra a linha clicada");
        t.FindAll("tr.tabela__detalhe").Should().BeEmpty("o detalhe fica no pop-out grande, não abaixo da linha");
        detalhe.QuerySelector("h2")!.TextContent.Should().Be("Distribuidora Medilar");
        detalhe.QuerySelector(".flutua__apoio .selo")!.TextContent.Should().Be("Vence hoje");
        detalhe.QuerySelector("[data-vencimento-relativo]")!.TextContent.Should().Be("vencimento: hoje", "a data relativa saiu da linha e está no detalhe");
        var dados = detalhe.QuerySelectorAll("[data-dados-da-conta] dt").Select(d => d.TextContent).Zip(detalhe.QuerySelectorAll("[data-dados-da-conta] dd").Select(d => d.TextContent.Replace(" ", " ", StringComparison.Ordinal)));
        dados.Should().Equal(("Descrição", "Material de consumo · pedido 8841"), ("Categoria", "Materiais"), ("Parcela", "1 de 2"));
        detalhe.QuerySelector("[data-coluna=pagamento]")!.TextContent.Replace("\u00a0", " ", StringComparison.Ordinal).Should().Contain("R$ 315,40").And.Contain("12/11/2026");
        detalhe.QuerySelector("[data-o-que-falta]")!.TextContent.Should().Be("A conta fica em aberto até o pagamento ser registrado.");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("registrar-pagamento");
        detalhe.QuerySelector(".flutua__pe [data-acao=registrar-pagamento]").Should().NotBeNull("a ação principal fica no rodapé do pop-out");

        NaFila(t, () => t.Find("[data-acao=registrar-pagamento]").Click());
        Esperar(t, () => t.FindAll("#p-juros").Count == 1 && t.FindAll("#p-conta option").Count > 1);
        t.Find(".sobreposto").TextContent.Should().Contain("Distribuidora Medilar");

        // Recusado pelo serviço: o erro fica junto do campo e nada é pago.
        NaFila(t, () => t.Find("[data-acao=confirmar-pagar]").Click());
        Esperar(t, () => t.FindAll(".sobreposto .campo--erro .erro-msg").Count >= 2);
        t.FindAll(".sobreposto .campo--erro .erro-msg").Select(e => e.TextContent).Should().Contain(["Escolha a forma do pagamento.", "Escolha de qual conta o dinheiro saiu."]);
        Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Contas.Count(c => c.Situacao == SituacaoDaConta.Paga).Should().Be(1);
    }

    [Fact]
    public void Pagar_pela_linha_registra_e_a_conta_sai_da_lista_em_aberto()
    {
        var t = Pagar();
        NaFila(t, () => Linha(t, "NetFibra Telecom").QuerySelector("[data-acao=pagar]")!.Click());
        Esperar(t, () => t.FindAll("#p-forma").Count == 1 && t.FindAll("#p-conta option").Count > 1);
        t.FindAll("[data-detalhe-grande] [data-detalhe], tr[aria-selected=true]").Should().BeEmpty("o botão da linha não escolhe a linha");
        NaFila(t, () => t.Find("#p-forma").Change(nameof(FormaDePagamento.Pix)));
        NaFila(t, () => t.Find("#p-conta").Change(t.FindAll("#p-conta option").First(o => o.GetAttribute("value")!.Length > 0).GetAttribute("value")));
        NaFila(t, () => t.Find("[data-acao=confirmar-pagar]").Click());
        Esperar(t, () => t.FindAll(".sobreposto").Count == 0 && Linhas(t) == 7);
        t.Find("[data-chip=paga]").TextContent.Should().EndWith("2");
    }

    [Fact]
    public void Na_conta_que_aguarda_aprovacao_a_linha_tem_Aprovar_e_o_detalhe_tem_Aprovar_e_Recusar_com_motivo()
    {
        var t = Pagar("?situacao=aprovacao");
        var linha = Linha(t, "Dra. Patrícia Gomes");
        // a ação da linha continua uma só; as secundárias moram no menu da linha (O6), fechado até ser aberto
        linha.QuerySelectorAll("button[data-acao]").Select(b => b.GetAttribute("data-acao")).Should().Equal("aprovar");
        linha.QuerySelectorAll("[data-menu-da-linha]").Should().ContainSingle().Which.GetAttribute("aria-expanded").Should().Be("false");

        ClicarNaLinha(t, "Dra. Patrícia Gomes");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("aprovar-no-detalhe");
        t.FindAll("[data-acao=registrar-pagamento], [data-acao=pagar]").Should().BeEmpty("conta acima da alçada não se paga antes de aprovada");

        NaFila(t, () => t.Find("[data-detalhe-grande] .flutua__pe [data-acao=recusar]").Click());
        Esperar(t, () => t.FindAll("#rc-motivo").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-recusa]").Click());
        Esperar(t, () => t.FindAll(".sobreposto .campo--erro .erro-msg").Count == 1);
        t.Find(".sobreposto .erro-msg").TextContent.Should().Be("Escreva o motivo da recusa: ele chega a quem lançou.");

        NaFila(t, () => t.Find("#rc-motivo").Input("Valor diferente do combinado"));
        NaFila(t, () => t.Find("[data-acao=confirmar-recusa]").Click());
        Esperar(t, () => t.FindAll(".sobreposto").Count == 0 && t.FindAll(".vazio").Count == 1);
        Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Contas.Should().NotContain(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao);
    }

    [Fact]
    public void Aprovar_no_pe_do_detalhe_pede_confirmacao_e_a_conta_passa_a_poder_ser_paga()
    {
        var t = Pagar("?situacao=todas");
        var camada = RenderComponent<CamadaDeDialogos>();
        ClicarNaLinha(t, "Dra. Patrícia Gomes");
        Esperar(t, () => t.FindAll("[data-acao=aprovar-no-detalhe]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=aprovar-no-detalhe]").Click());
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=registrar-pagamento]").Count == 1);
        Linha(t, "Dra. Patrícia Gomes").GetAttribute("aria-selected").Should().Be("true", "a linha continua escolhida, com a situação nova");
        Linha(t, "Dra. Patrícia Gomes").QuerySelector("[data-acao=pagar]").Should().NotBeNull();
    }

    [Fact]
    public async Task Enter_na_linha_abre_o_pagamento_mas_nao_aprova()
    {
        var t = Pagar("?situacao=todas");
        var tabela = t.FindComponent<TabelaExtrato<ContaAPagar>>();

        await tabela.InvokeAsync(() => tabela.Instance.AbrirLinha(Linha(t, "Dra. Patrícia Gomes").GetAttribute("data-linha")!));
        Esperar(t, () => Linha(t, "Dra. Patrícia Gomes").GetAttribute("aria-selected") == "true");
        t.FindAll("[data-flutuante=pagar], [data-flutuante=recusar]").Should().BeEmpty("aprovação não acontece pelo Enter: só o detalhe abre");
        t.FindAll("[data-detalhe-grande] [data-acao=aprovar-no-detalhe]").Should().ContainSingle();

        await tabela.InvokeAsync(() => tabela.Instance.AbrirLinha(Linha(t, "Receita municipal").GetAttribute("data-linha")!));
        Esperar(t, () => t.FindAll("#p-juros").Count == 1);
        t.Find("[data-flutuante=pagar]").TextContent.Should().Contain("Receita municipal");

        NaFila(t, () => t.FindAll("[data-flutuante=pagar] button").First(b => b.TextContent == "Cancelar").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=pagar]").Count == 0);
        t.FindAll("[data-detalhe-grande] [data-detalhe]").Should().ContainSingle();
        NaFila(t, () => Linha(t, "Receita municipal").KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 0);
    }

    [Fact]
    public void O_indicador_Vence_hoje_abre_as_contas_de_hoje_e_a_porta_dele_filtra_a_lista_sem_a_busca()
    {
        var t = Pagar("?busca=Medilar");
        Esperar(t, () => Linhas(t) == 1 && t.Find("[data-chip=hoje]").TextContent.EndsWith('1'));
        NaFila(t, () => t.Find("[data-indicador-abre=hoje]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=hoje] .lista-curta__linha").Count == 3);

        var pop = t.Find("[data-popout-detalhe=hoje]");
        pop.GetAttribute("aria-label").Should().Be("Contas que vencem hoje");
        pop.QuerySelector(".popout__total")!.TextContent.Replace(" ", " ", StringComparison.Ordinal).Should().Be("R$ 2.317,86", "o total do pop-out é o do indicador, da clínica inteira");
        pop.QuerySelector("[data-popout-filtrar]")!.TextContent.Should().Be("Mostrar na lista as 3 contas que vencem hoje");

        NaFila(t, () => t.Find("[data-popout-filtrar]").Click());
        Esperar(t, () => Linhas(t) == 3 && t.FindAll("[data-popout-detalhe]").Count == 0);
        t.Find("#cp-busca").GetAttribute("value").Should().BeEmpty("a porta mostra as 3 contas que prometeu: a busca sai");
        Nav.Uri.Should().EndWith("/pagar?situacao=hoje");

        NaFila(t, () => t.Find("[data-indicador-abre=vencida]").Click());
        Esperar(t, () => t.FindAll("[data-popout-detalhe=vencida] .lista-curta__linha").Count == 3 && t.FindAll("[data-popout-detalhe]").Count == 1);
        t.Find("[data-popout-detalhe=vencida] [data-popout-filtrar]").TextContent.Should().Be("Mostrar na lista as 3 contas vencidas");
        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        Esperar(t, () => t.FindAll("[data-popout-ajuda]").Count == 1 && t.FindAll("[data-popout-detalhe]").Count == 0);
        t.Find("[data-popout-ajuda]").TextContent.Should().Contain("Mostra o que a clínica tem a pagar").And.Contain("Aguardando aprovação");
    }

    [Fact]
    public void Pagar_carregando_vazio_do_filtro_e_falha_tem_caras_diferentes()
    {
        var falhar = false;
        var segurar = new TaskCompletionSource();
        Services.AddScoped<IContasAPagar>(sp =>
        {
            var real = ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAPagarDaPrevia>(sp);
            return Espia.De<IContasAPagar>(real, nameof(IContasAPagar.ListarAsync), _ => { },
                a => falhar ? Task.FromException<ListaDeContas>(new TimeoutException("sem resposta")) : DepoisAsync(segurar.Task, real, (FiltroDeContas)a[0]!));
        });
        Services.GetRequiredService<NavigationManager>().NavigateTo("pagar?busca=ninguem-com-este-nome");
        var t = RenderComponent<ContasAPagar>();

        t.FindAll("[data-estado=carregando]").Should().ContainSingle();
        t.Markup.Should().Contain("Carregando as contas a pagar");
        t.FindAll(".vazio, .falha, tr[data-linha]").Should().BeEmpty();

        segurar.SetResult();
        Esperar(t, () => t.FindAll(".vazio").Count == 1);
        t.Find(".vazio").TextContent.Should().Contain("Nenhuma conta encontrada").And.Contain("Limpar busca e filtros");
        t.FindAll("[data-chip]").Should().HaveCount(6, "os filtros continuam na tela para a pessoa sair do vazio");
        NaFila(t, () => t.Find(".vazio button").Click());
        Esperar(t, () => Linhas(t) == 10);
        Nav.Uri.Should().EndWith("/pagar?situacao=todas");

        falhar = true;
        NaFila(t, () => t.Find("[data-chip=vencida]").Click());
        Esperar(t, () => t.FindAll(".falha").Count == 1);
        t.Find(".falha").TextContent.Should().Contain("Falha ao carregar as contas a pagar").And.Contain("Nenhuma conta foi alterada");
        t.FindAll(".vazio, tr[data-linha]").Should().BeEmpty("não consegui ler nunca se parece com não há nada");
        falhar = false;
        NaFila(t, () => t.Find(".falha button").Click());
        Esperar(t, () => Linhas(t) == 3);
    }

    private static async Task<ListaDeContas> DepoisAsync(Task quando, CDML.Web.Previa.ContasAPagarDaPrevia real, FiltroDeContas f)
    {
        await quando;
        return await real.ListarAsync(f);
    }

    private sealed class SoVer : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa Fictícia Só Leitura";
        public bool Pode(string permissao) => permissao == P.Ver;
    }

    // Formulário com mais de 2 campos vai no pop-out grande (telas-grandes.md); painel estreito ao lado não se usa mais.
    private static void NoPopoutGrande(AngleSharp.Dom.IElement janela)
    {
        janela.ClassList.Should().Contain("modal--detalhe").And.Contain("modal--acao").And.NotContain("lateral");
        janela.QuerySelector(".flutua__miniatura").Should().NotBeNull("a miniatura diz o tipo do lançamento");
    }

    [Fact]
    public void Lancar_e_Registrar_pagamento_abrem_no_popout_grande_e_nunca_no_painel_lateral()
    {
        var t = Pagar();
        NaFila(t, () => t.Find("[data-acao=lancar]").Click());
        Esperar(t, () => t.FindAll("#l-credor option").Count > 1);
        NoPopoutGrande(t.Find("[data-flutuante=lancar]"));

        t = Pagar();
        ClicarNaLinha(t, "Distribuidora Medilar");
        Esperar(t, () => t.FindAll("[data-acao=registrar-pagamento]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=registrar-pagamento]").Click());
        Esperar(t, () => t.FindAll("#p-juros").Count == 1);
        NoPopoutGrande(t.Find("[data-flutuante=pagar]"));
    }

    [Fact]
    public void Nova_conta_a_receber_abre_no_popout_grande()
    {
        var t = Receber();
        NaFila(t, () => t.Find("[data-acao=nova]").Click());
        Esperar(t, () => t.FindAll("#n-quem option").Count > 1);
        NoPopoutGrande(t.Find("[data-flutuante=nova]"));
    }
}

/// <summary>A tabela no padrão extrato (v6): o detalhe no lugar (a linha do detalhe, o clique que fecha, o Enter na linha) e o painel ao lado.</summary>
public class TabelaComDetalheNaLinhaTests : ContextoDasTelas
{
    private sealed record Item(int Id, string Nome);
    private static readonly IReadOnlyList<Item> Itens = [new(1, "Primeiro"), new(2, "Segundo"), new(3, "Terceiro")];

    private IRenderedComponent<TabelaExtrato<Item>> Tabela(List<string> abertos, bool flutua = false) => RenderComponent<TabelaExtrato<Item>>(p => p
        .Add(x => x.Itens, Itens).Add(x => x.Chave, i => i.Id).Add(x => x.Legenda, "Itens de teste")
        .Add(x => x.Cabecalho, "<th>Nome</th><th>Ação</th>")
        .Add(x => x.Linha, i => $"<td>{i.Nome}</td><td></td>")
        .Add(x => x.Detalhe, i => $"<p data-miolo>Detalhe de {i.Nome}</p>")
        .Add(x => x.DetalheNaLinha, true).Add(x => x.Colunas, 2).Add(x => x.Flutua, flutua).Add(x => x.RotuloDoDetalhe, "Detalhe do item")
        .Add(x => x.OnAbrir, i => abertos.Add(i.Nome)));

    [Fact]
    public void O_detalhe_nasce_logo_abaixo_da_linha_escolhida_atravessa_as_colunas_e_fecha_no_segundo_clique()
    {
        var t = Tabela([]);
        t.FindAll("aside, tr.tabela__detalhe").Should().BeEmpty("no lugar não há painel ao lado, e sem linha escolhida não há detalhe");
        t.FindAll(".grade--lado").Should().BeEmpty();

        t.Find("tr[data-linha='2']").Click();
        var detalhe = t.Find("tr.tabela__detalhe");
        t.Find("tr[data-linha='2']").NextElementSibling!.GetAttribute("data-detalhe").Should().Be("2");
        t.Find("tr[data-linha='2']").GetAttribute("aria-selected").Should().Be("true");
        detalhe.QuerySelector("td")!.GetAttribute("colspan").Should().Be("2");
        detalhe.QuerySelector("[role=region]")!.GetAttribute("aria-label").Should().Be("Detalhe do item");
        detalhe.QuerySelector("[data-miolo]")!.TextContent.Should().Be("Detalhe de Segundo");

        t.Find("tr[data-linha='3']").Click();
        t.FindAll("tr.tabela__detalhe").Should().ContainSingle().Which.TextContent.Should().Be("Detalhe de Terceiro");
        t.Find("tr[data-linha='3']").Click();
        t.FindAll("tr.tabela__detalhe, tr[aria-selected=true]").Should().BeEmpty();
    }

    [Fact]
    public void Sem_DetalheNaLinha_o_detalhe_fica_no_painel_ao_lado_com_cabecalho_e_fecha_no_x_ou_no_Esc()
    {
        var escolhidos = new List<string?>();
        var t = RenderComponent<TabelaExtrato<Item>>(p => p
            .Add(x => x.Itens, Itens).Add(x => x.Chave, i => i.Id).Add(x => x.Legenda, "Itens de teste")
            .Add(x => x.Cabecalho, "<th>Nome</th><th>Ação</th>")
            .Add(x => x.Linha, i => $"<td>{i.Nome}</td><td></td>")
            .Add(x => x.Detalhe, i => $"<p data-miolo>Detalhe de {i.Nome}</p>")
            .Add(x => x.TituloDoDetalhe, i => i.Nome).Add(x => x.ApoioDoDetalhe, i => $"<span data-apoio>apoio de {i.Nome}</span>")
            .Add(x => x.RotuloDoDetalhe, "Detalhe do item").Add(x => x.TituloDoVazio, "Nenhum item escolhido")
            .Add(x => x.SelecionadoChanged, i => escolhidos.Add(i?.Nome)));

        // Sem linha escolhida: o painel existe, ao lado, e diz que está vazio.
        var painel = t.Find(".grade--lado > aside.detalhe");
        painel.GetAttribute("aria-label").Should().Be("Detalhe do item");
        painel.GetAttribute("data-vazio").Should().Be("true");
        painel.QuerySelector(".detalhe__vazio")!.TextContent.Should().Contain("Nenhum item escolhido");
        t.FindAll("[data-detalhe]").Should().BeEmpty();

        t.Find("tr[data-linha='2']").Click();
        t.FindAll("tr.tabela__detalhe").Should().BeEmpty("ao lado, nada abre abaixo da linha");
        painel = t.Find(".grade--lado > aside.detalhe");
        painel.HasAttribute("data-vazio").Should().BeFalse();
        painel.QuerySelector("[data-detalhe]")!.GetAttribute("data-detalhe").Should().Be("2");
        painel.QuerySelector(".detalhe__cab h2")!.TextContent.Should().Be("Segundo");
        painel.QuerySelector(".detalhe__cab .detalhe__sub [data-apoio]")!.TextContent.Should().Be("apoio de Segundo");
        painel.QuerySelector(".detalhe__cab [data-acao=fechar-detalhe]")!.GetAttribute("aria-label").Should().Be("Fechar o detalhe");
        painel.QuerySelector("[data-miolo]")!.TextContent.Should().Be("Detalhe de Segundo");

        // Clicar de novo na linha escolhida não fecha; o × fecha.
        t.Find("tr[data-linha='2']").Click();
        t.Find("tr[data-linha='2']").GetAttribute("aria-selected").Should().Be("true");
        t.Find("[data-acao=fechar-detalhe]").Click();
        t.FindAll("[data-detalhe], tr[aria-selected=true]").Should().BeEmpty();
        t.Find("aside.detalhe").GetAttribute("data-vazio").Should().Be("true");

        // Um por vez; o Esc dentro do painel fecha.
        t.Find("tr[data-linha='1']").Click();
        t.Find("tr[data-linha='3']").Click();
        t.FindAll("[data-detalhe]").Should().ContainSingle().Which.GetAttribute("data-detalhe").Should().Be("3");
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        t.FindAll("[data-detalhe], tr[aria-selected=true]").Should().BeEmpty();
        escolhidos.Should().Equal("Segundo", "Segundo", null, "Primeiro", "Terceiro", null);
    }

    [Fact]
    public void Fechar_o_painel_ao_lado_no_x_ou_no_Esc_devolve_o_foco_a_linha_que_estava_escolhida()
    {
        var t = RenderComponent<TabelaExtrato<Item>>(p => p
            .Add(x => x.Itens, Itens).Add(x => x.Chave, i => i.Id).Add(x => x.Legenda, "Itens de teste")
            .Add(x => x.Cabecalho, "<th>Nome</th><th>Ação</th>")
            .Add(x => x.Linha, i => $"<td>{i.Nome}</td><td></td>")
            .Add(x => x.Detalhe, i => $"<p data-miolo>Detalhe de {i.Nome}</p>"));

        // O bUnit não tem navegador: a prova é a referência que cada pedido de foco leva. A mesma linha leva sempre a
        // mesma referência; linhas diferentes, referências diferentes (no navegador, a prova é o elemento com o foco).
        string Foco(int ordem) => ((ElementReference)JSInterop.VerifyFocusAsyncInvoke(calledTimes: ordem)[ordem - 1].Arguments[0]!).Id;

        t.Find("tr[data-linha='2']").Click();
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "Blazor._internal.domWrapper.focus", "escolher a linha não mexe no foco");
        t.Find("[data-acao=fechar-detalhe]").Click();
        var daLinha2 = Foco(1);

        t.Find("tr[data-linha='3']").Click();
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        var daLinha3 = Foco(2);
        daLinha3.Should().NotBe(daLinha2, "o foco volta para a linha que estava escolhida, não para uma linha fixa");

        t.Find("tr[data-linha='2']").Click();
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Foco(3).Should().Be(daLinha2, "a linha 2 de novo: a mesma referência da primeira vez");

        // Esc com o painel já vazio não puxa o foco de ninguém.
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 3);
    }

    [Fact]
    public async Task Enter_na_linha_escolhe_aquela_linha_e_chama_a_acao_dela_e_as_setas_param_na_ponta()
    {
        var abertos = new List<string>();
        var t = Tabela(abertos);
        await t.InvokeAsync(() => t.Instance.AbrirLinha("3"));
        t.Find("tr[aria-selected=true]").GetAttribute("data-linha").Should().Be("3");
        abertos.Should().Equal("Terceiro");

        await t.InvokeAsync(() => t.Instance.Mover(1));   // já na última: fica, sem fechar o detalhe
        t.FindAll("tr.tabela__detalhe").Should().ContainSingle().Which.TextContent.Should().Be("Detalhe de Terceiro");
        await t.InvokeAsync(() => t.Instance.Abrir());
        abertos.Should().Equal("Terceiro", "Terceiro");
        await t.InvokeAsync(() => t.Instance.AbrirLinha("não existe"));
        abertos.Should().HaveCount(2);
    }

    [Fact]
    public void Com_Flutua_a_caixa_nao_corta_o_que_flutua_e_sem_ele_a_tabela_rola_de_lado()
    {
        Tabela([], flutua: true).Find(".tabela-caixa").ClassList.Should().Contain("tabela-caixa--popout");
        Tabela([], flutua: true).FindAll(".tabela-rolagem").Should().BeEmpty();
        Tabela([]).FindAll(".tabela-caixa--popout").Should().BeEmpty();
        Tabela([]).FindAll(".tabela-rolagem").Should().ContainSingle();
    }
}
