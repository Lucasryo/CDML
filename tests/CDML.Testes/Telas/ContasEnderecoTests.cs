using Bunit;
using Bunit.TestDoubles;
using CDML.Web.Contratos;
using CDML.Web.Telas;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>O vocabulário do endereço de Contas a receber e a pagar: o que se escreve é o que se lê, e o que não se reconhece vira a lista de partida.</summary>
public class EnderecosTests
{
    [Theory]
    [InlineData(null, SituacaoDoTitulo.EmAberto)]
    [InlineData("", SituacaoDoTitulo.EmAberto)]
    [InlineData("aberto", SituacaoDoTitulo.EmAberto)]
    [InlineData("em-aberto", SituacaoDoTitulo.EmAberto)]
    [InlineData("VENCIDO", SituacaoDoTitulo.Vencido)]
    [InlineData(" hoje ", SituacaoDoTitulo.VenceHoje)]
    [InlineData("parcial", SituacaoDoTitulo.RecebidoEmParte)]
    [InlineData("recebido", SituacaoDoTitulo.Recebido)]
    [InlineData("qualquer-coisa", SituacaoDoTitulo.EmAberto)]
    [InlineData("2", SituacaoDoTitulo.EmAberto)]
    public void Situacao_do_titulo_no_endereco(string? valor, SituacaoDoTitulo esperada) => Enderecos.SituacaoDoTituloEm(valor).Should().Be(esperada);

    [Theory]
    [InlineData(null, SituacaoDaConta.EmAberto)]
    [InlineData("aberto", SituacaoDaConta.EmAberto)]
    [InlineData("hoje", SituacaoDaConta.VenceHoje)]
    [InlineData("vencida", SituacaoDaConta.Vencida)]
    [InlineData("vencido", SituacaoDaConta.Vencida)]
    [InlineData("aprovacao", SituacaoDaConta.AguardandoAprovacao)]
    [InlineData("paga", SituacaoDaConta.Paga)]
    [InlineData("estornada", SituacaoDaConta.EmAberto)]
    public void Situacao_da_conta_no_endereco(string? valor, SituacaoDaConta esperada) => Enderecos.SituacaoDaContaEm(valor).Should().Be(esperada);

    [Fact]
    public void Todas_e_a_lista_sem_filtro_de_situacao()
    {
        Enderecos.SituacaoDoTituloEm("todas").Should().BeNull();
        Enderecos.SituacaoDaContaEm("Todas").Should().BeNull();
    }

    [Theory]
    [InlineData("Convenio", OrigemDoTitulo.Convenio)]
    [InlineData("convenio", OrigemDoTitulo.Convenio)]
    [InlineData("Particular", OrigemDoTitulo.Particular)]
    [InlineData("OutrasReceitas", OrigemDoTitulo.OutrasReceitas)]
    public void Origem_no_endereco(string valor, OrigemDoTitulo esperada) => Enderecos.OrigemEm(valor).Should().Be(esperada);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nada")]
    [InlineData("1")]
    public void Origem_desconhecida_e_nenhuma(string? valor) => Enderecos.OrigemEm(valor).Should().BeNull();

    [Fact]
    public void A_porta_so_leva_ao_endereco_o_que_foge_da_lista_de_partida_e_o_que_escreve_ela_le()
    {
        Enderecos.Receber().Should().Be("receber");
        Enderecos.Receber(SituacaoDoTitulo.Vencido).Should().Be("receber?situacao=vencido");
        Enderecos.Receber(SituacaoDoTitulo.VenceHoje).Should().Be("receber?situacao=hoje");
        Enderecos.Receber(null).Should().Be("receber?situacao=todas");
        Enderecos.Receber(SituacaoDoTitulo.EmAberto, OrigemDoTitulo.Convenio, "Convênio Fictício A").Should().Be("receber?origem=Convenio&busca=Conv%C3%AAnio%20Fict%C3%ADcio%20A");
        Enderecos.Pagar().Should().Be("pagar");
        Enderecos.Pagar(SituacaoDaConta.VenceHoje).Should().Be("pagar?situacao=hoje");
        Enderecos.Pagar(SituacaoDaConta.Vencida).Should().Be("pagar?situacao=vencida");
        Enderecos.Pagar(SituacaoDaConta.AguardandoAprovacao).Should().Be("pagar?situacao=aprovacao");

        foreach (var s in new SituacaoDoTitulo?[] { SituacaoDoTitulo.EmAberto, SituacaoDoTitulo.Vencido, SituacaoDoTitulo.VenceHoje, SituacaoDoTitulo.RecebidoEmParte, SituacaoDoTitulo.Recebido, null })
            Enderecos.SituacaoDoTituloEm(Enderecos.Palavra(s)).Should().Be(s);
        foreach (var s in new SituacaoDaConta?[] { SituacaoDaConta.EmAberto, SituacaoDaConta.VenceHoje, SituacaoDaConta.Vencida, SituacaoDaConta.AguardandoAprovacao, SituacaoDaConta.Paga, null })
            Enderecos.SituacaoDaContaEm(Enderecos.Palavra(s)).Should().Be(s);
    }
}

/// <summary>
/// As portas do Painel chegam a Contas a receber (prévia, hoje 12/11/2026): cada parâmetro do endereço vira filtro, o
/// filtro trocado na tela volta ao endereço com replace, e o que não se reconhece é ignorado.
/// </summary>
public class ContasAReceberEnderecoTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private IRenderedComponent<ContasAReceber> Abrir(string consulta)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"receber{consulta}");
        var t = RenderComponent<ContasAReceber>();
        Pronta(t);
        return t;
    }

    private static void Pronta(IRenderedFragment t) => Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll(".vazio").Count > 0));
    /// <summary>As linhas da lista do filtro (todas as páginas: o "de N" do pé).</summary>
    private static int Linhas(IRenderedFragment t) => TotalDaLista(t);
    private static string? ChipAtivo(IRenderedFragment t) => t.FindAll("[data-chip][aria-pressed=true]").Select(c => c.GetAttribute("data-chip")).SingleOrDefault();

    [Theory]
    [InlineData("", "aberto", 10)]
    [InlineData("?situacao=aberto", "aberto", 10)]
    [InlineData("?situacao=em-aberto", "aberto", 10)]
    [InlineData("?situacao=vencido", "vencido", 2)]
    [InlineData("?situacao=hoje", "hoje", 2)]
    [InlineData("?situacao=parcial", "parcial", 1)]
    [InlineData("?situacao=recebido", "recebido", 1)]
    [InlineData("?situacao=todas", "todas", 11)]
    public void Situacao_no_endereco_filtra_a_lista_e_marca_o_filtro(string consulta, string chip, int linhas)
    {
        var t = Abrir(consulta);
        Esperar(t, () => Linhas(t) == linhas);
        ChipAtivo(t).Should().Be(chip);
    }

    [Fact]
    public void Vence_hoje_pede_a_situacao_com_a_data_de_hoje_e_as_contagens_continuam_as_da_clinica()
    {
        var pedidos = new List<FiltroDeTitulos>();
        Services.AddScoped<IContasAReceber>(sp => Espia.De<IContasAReceber>(ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAReceberDaPrevia>(sp),
            nameof(IContasAReceber.ListarAsync), a => pedidos.Add((FiltroDeTitulos)a[0]!)));
        var t = Abrir("?situacao=hoje");
        Esperar(t, () => t.Find("[data-chip=aberto]").TextContent.EndsWith("10", StringComparison.Ordinal));

        var hoje = new DateOnly(2026, 11, 12);
        pedidos.Should().Contain(new FiltroDeTitulos(string.Empty, SituacaoDoTitulo.VenceHoje, null, hoje, hoje), "sobre o motor, a situação sozinha traria tudo o que está em aberto");
        t.Find("[data-chip=hoje]").TextContent.Should().EndWith("2");
        t.Find("[data-chip=vencido]").TextContent.Should().EndWith("2", "as contagens vêm da leitura sem data");
        t.Find("[data-chip=todas]").TextContent.Should().EndWith("11");
    }

    [Theory]
    [InlineData("?origem=Convenio", "Convênio", 5)]
    [InlineData("?origem=convenio", "Convênio", 5)]
    [InlineData("?origem=Particular", "Particular", 4)]
    [InlineData("?origem=OutrasReceitas", "Outras receitas", 1)]
    public void Origem_no_endereco_filtra_pela_origem_e_aparece_no_filtro(string consulta, string rotulo, int linhas)
    {
        var t = Abrir(consulta);
        Esperar(t, () => Linhas(t) == linhas);
        t.Find("#filtro-cr-origem").TextContent.Should().Be(rotulo);
        t.FindAll("tr[data-linha] .celula__sub").Where(s => s.TextContent.Contains(" · ", StringComparison.Ordinal)).Should().OnlyContain(s => s.TextContent.StartsWith(rotulo, StringComparison.Ordinal));
    }

    [Fact]
    public void Busca_no_endereco_filtra_e_aparece_no_campo()
    {
        var t = Abrir("?busca=Fict%C3%ADcio%20A");
        Esperar(t, () => Linhas(t) == 2);
        t.Find("#cr-busca").GetAttribute("value").Should().Be("Fictício A");
        t.FindAll("tr[data-linha] [data-devedor]").Should().OnlyContain(d => d.TextContent == "Convênio Fictício A");
    }

    [Fact]
    public void Situacao_origem_e_busca_combinam()
    {
        var t = Abrir("?situacao=vencido&origem=Particular&busca=Carlos");
        Esperar(t, () => Linhas(t) == 1);
        t.Find("tr[data-linha] [data-devedor]").TextContent.Should().Be("Carlos Eduardo Silva");
        ChipAtivo(t).Should().Be("vencido");
        t.Find("#filtro-cr-origem").TextContent.Should().Be("Particular");

        var nenhum = Abrir("?situacao=vencido&origem=OutrasReceitas");
        Esperar(nenhum, () => nenhum.FindAll(".vazio").Count == 1);
        nenhum.Find(".vazio").TextContent.Should().Contain("Nenhum título encontrado", "filtro sem resultado não é clínica sem título");
        nenhum.FindAll("[data-chip]").Should().HaveCount(6, "os filtros continuam na tela para a pessoa sair do vazio");
    }

    [Theory]
    [InlineData("?situacao=xyz")]
    [InlineData("?origem=nada")]
    [InlineData("?situacao=%3Cscript%3E&origem=7&visao=outra&acao=qualquer")]
    public void Valor_invalido_no_endereco_e_ignorado_e_a_tela_abre_na_lista_de_partida(string consulta)
    {
        var t = Abrir(consulta);
        Esperar(t, () => Linhas(t) == 10);
        ChipAtivo(t).Should().Be("aberto");
        t.Find("#filtro-cr-origem").TextContent.Should().Be("Origem", "sem origem escolhida, a pílula mostra só o rótulo");
        t.FindAll("[data-estado=falha]").Should().BeEmpty();
    }

    [Fact]
    public void Filtro_trocado_na_tela_volta_ao_endereco_com_replace()
    {
        var t = Abrir("");
        NaFila(t, () => t.Find("[data-chip=vencido]").Click());
        Esperar(t, () => Linhas(t) == 2 && ChipAtivo(t) == "vencido");
        Nav.Uri.Should().EndWith("/receber?situacao=vencido");

        EscolherNoChip(t, "filtro-cr-origem", "Particular");
        Esperar(t, () => Linhas(t) == 1);
        Nav.Uri.Should().Contain("situacao=vencido").And.Contain("origem=Particular");

        NaFila(t, () => t.Find("#cr-busca").Input("Carlos"));
        Esperar(t, () => Nav.Uri.Contains("busca=Carlos", StringComparison.Ordinal) && Linhas(t) == 1);
        Nav.History.Take(3).Should().OnlyContain(h => h.Options.ReplaceHistoryEntry, "a troca de filtro não empilha o histórico: o voltar sai da tela");

        // De volta à lista de partida, o endereço fica limpo: só entra nele o que foge do padrão.
        NaFila(t, () => t.Find("#cr-busca").Input(string.Empty));
        Esperar(t, () => !Nav.Uri.Contains("busca=", StringComparison.Ordinal));
        NaFila(t, () => t.Find("[data-chip-filtro=origem]").Click());
        Esperar(t, () => !Nav.Uri.Contains("origem=", StringComparison.Ordinal));
        NaFila(t, () => t.Find("[data-chip=aberto]").Click());
        Esperar(t, () => Linhas(t) == 10);
        Nav.Uri.Should().EndWith("/receber");

        NaFila(t, () => t.Find("[data-chip=todas]").Click());
        Esperar(t, () => Linhas(t) == 11);
        Nav.Uri.Should().EndWith("/receber?situacao=todas");
    }

    [Fact]
    public void Endereco_que_muda_por_fora_e_reaplicado()
    {
        var t = Abrir("?situacao=vencido");
        Esperar(t, () => Linhas(t) == 2);

        Nav.NavigateTo("receber?origem=Convenio&busca=Operadora");   // o voltar do navegador, ou outra porta do Painel
        Esperar(t, () => Linhas(t) == 1 && ChipAtivo(t) == "aberto");
        t.Find("#cr-busca").GetAttribute("value").Should().Be("Operadora");

        Nav.NavigateTo("receber");   // o item do menu
        Esperar(t, () => Linhas(t) == 10);
        t.Find("#cr-busca").GetAttribute("value").Should().BeEmpty();
    }

    [Fact]
    public void A_visao_por_convenio_vem_do_endereco_e_volta_para_ele_e_Ver_titulos_escreve_o_filtro()
    {
        var t = Abrir("");
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.Contains("Por convênio", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-por-convenio] tbody tr").Count > 0);
        Nav.Uri.Should().EndWith("/receber?visao=convenio");

        var nome = t.Find("[data-por-convenio] tbody tr td").TextContent.Trim();
        NaFila(t, () => t.Find("[data-por-convenio] tbody tr button").Click());
        Esperar(t, () => t.FindAll("[data-por-convenio]").Count == 0 && Linhas(t) > 0 && t.FindAll("tr[data-linha] [data-devedor]").All(d => d.TextContent == nome));
        Nav.Uri.Should().NotContain("visao=").And.Contain("origem=Convenio").And.Contain("busca=" + Uri.EscapeDataString(nome));
        t.FindAll("tr[data-linha] [data-devedor]").Should().OnlyContain(d => d.TextContent == nome);
    }

    [Fact]
    public void Acao_receber_mostra_o_pedido_de_escolha_e_sai_do_endereco_na_primeira_troca_de_filtro()
    {
        var t = Abrir("?acao=receber");
        t.Markup.Should().Contain("Escolha na lista o título que foi pago");
        NaFila(t, () => t.Find("[data-chip=vencido]").Click());
        Esperar(t, () => Linhas(t) == 2);
        Nav.Uri.Should().EndWith("/receber?situacao=vencido", "o pedido de uma vez (acao) sai do endereço");
    }

    /// <summary>A promessa da porta: "Abrir os N títulos…" no Painel abre Contas a receber com exatamente N títulos.</summary>
    [Fact]
    public void Cada_porta_do_Painel_abre_em_Contas_a_receber_exatamente_os_titulos_que_promete()
    {
        var painel = RenderComponent<Painel>();
        Esperar(painel, () => painel.FindAll("[data-indicador-abre]").Count == 4);
        // v7: a tabela por convênio saiu do Início (o convênio é uma linha no pé); as portas são as dos números.
        var gatilhos = new List<string> { "[data-indicador-abre=vencido]", "[data-indicador-abre=entrou]" };   // "A receber hoje" mora no pop-out de "Entrou"

        var portas = new List<(string Href, int Prometidos, string Texto)>();
        foreach (var gatilho in gatilhos)
        {
            NaFila(painel, () => painel.Find(gatilho).Click());
            Esperar(painel, () => painel.FindAll("[data-popout-detalhe] [data-porta]").Count == 1
                                  && System.Text.RegularExpressions.Regex.IsMatch(painel.Find("[data-popout-detalhe] [data-porta]").TextContent, "^Abrir (o título|os \\d+ títulos) "));
            var porta = painel.Find("[data-popout-detalhe] [data-porta]");
            var n = System.Text.RegularExpressions.Regex.Match(porta.TextContent, "os (\\d+) títulos");
            portas.Add((porta.GetAttribute("href")!, n.Success ? int.Parse(n.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1, porta.TextContent));
            NaFila(painel, () => painel.Find(gatilho).Click());   // fecha
            Esperar(painel, () => painel.FindAll("[data-popout-detalhe]").Count == 0);
        }

        portas.Should().HaveCount(2);
        portas[0].Should().Be(("receber?situacao=vencido", 2, "Abrir os 2 títulos vencidos"));
        portas[1].Should().Be(("receber?situacao=hoje", 2, "Abrir os 2 títulos que vencem hoje"));
        foreach (var (href, prometidos, texto) in portas)
        {
            var t = Abrir(href["receber".Length..]);
            Esperar(t, () => Linhas(t) > 0);
            Linhas(t).Should().Be(prometidos, $"a porta \"{texto}\" ({href}) abre o que promete");
        }
    }
}

/// <summary>O mesmo para Contas a pagar (prévia, hoje 12/11/2026): situação e busca vêm do endereço e voltam para ele.</summary>
public class ContasAPagarEnderecoTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private IRenderedComponent<ContasAPagar> Abrir(string consulta)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pagar{consulta}");
        var t = RenderComponent<ContasAPagar>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll(".vazio").Count > 0));
        return t;
    }

    /// <summary>As linhas da lista do filtro (todas as páginas: o "de N" do pé).</summary>
    private static int Linhas(IRenderedFragment t) => TotalDaLista(t);
    private static string? ChipAtivo(IRenderedFragment t) => t.FindAll("[data-chip][aria-pressed=true]").Select(c => c.GetAttribute("data-chip")).SingleOrDefault();

    [Theory]
    [InlineData("", "aberto", 8)]
    [InlineData("?situacao=aberto", "aberto", 8)]
    [InlineData("?situacao=hoje", "hoje", 3)]
    [InlineData("?situacao=vencida", "vencida", 3)]
    [InlineData("?situacao=vencido", "vencida", 3)]
    [InlineData("?situacao=aprovacao", "aprovacao", 1)]
    [InlineData("?situacao=paga", "paga", 1)]
    [InlineData("?situacao=todas", "todas", 10)]
    public void Situacao_no_endereco_filtra_a_lista_e_marca_o_filtro(string consulta, string chip, int linhas)
    {
        var t = Abrir(consulta);
        Esperar(t, () => Linhas(t) == linhas);
        ChipAtivo(t).Should().Be(chip);
    }

    [Fact]
    public void Vence_hoje_pede_a_situacao_com_a_data_de_hoje_e_as_contagens_continuam_as_da_clinica()
    {
        var pedidos = new List<FiltroDeContas>();
        Services.AddScoped<IContasAPagar>(sp => Espia.De<IContasAPagar>(ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAPagarDaPrevia>(sp),
            nameof(IContasAPagar.ListarAsync), a => pedidos.Add((FiltroDeContas)a[0]!)));
        var t = Abrir("?situacao=hoje");
        Esperar(t, () => t.Find("[data-chip=aberto]").TextContent.EndsWith('8'));

        var hoje = new DateOnly(2026, 11, 12);
        pedidos.Should().Contain(new FiltroDeContas(string.Empty, SituacaoDaConta.VenceHoje, hoje, hoje), "sobre o motor, a situação sozinha traria tudo o que está em aberto");
        t.Find("[data-chip=hoje]").TextContent.Should().EndWith("3");
        t.Find("[data-chip=todas]").TextContent.Should().EndWith("10");
        t.FindAll("tr[data-linha] .selo").Should().OnlyContain(s => s.TextContent == "Vence hoje");
    }

    [Fact]
    public void Busca_no_endereco_filtra_aparece_no_campo_e_combina_com_a_situacao()
    {
        var t = Abrir("?busca=Medilar");
        Esperar(t, () => Linhas(t) == 1);
        t.Find("#cp-busca").GetAttribute("value").Should().Be("Medilar");
        t.Find("tr[data-linha] [data-credor]").TextContent.Should().Be("Distribuidora Medilar");

        var paga = Abrir("?situacao=paga&busca=Papelaria");
        Esperar(paga, () => Linhas(paga) == 1);
        paga.Find("tr[data-linha] .selo").TextContent.Should().Be("Paga");

        var nenhuma = Abrir("?situacao=aprovacao&busca=Papelaria");
        Esperar(nenhuma, () => nenhuma.FindAll(".vazio").Count == 1);
        nenhuma.Find(".vazio").TextContent.Should().Contain("Nenhuma conta encontrada");
    }

    [Theory]
    [InlineData("?situacao=xyz")]
    [InlineData("?situacao=estornada&acao=outra")]
    public void Valor_invalido_no_endereco_e_ignorado_e_a_tela_abre_na_lista_de_partida(string consulta)
    {
        var t = Abrir(consulta);
        Esperar(t, () => Linhas(t) == 8);
        ChipAtivo(t).Should().Be("aberto");
        t.FindAll("[data-estado=falha], .sobreposto").Should().BeEmpty();
    }

    [Fact]
    public void Filtro_trocado_na_tela_volta_ao_endereco_com_replace_e_o_endereco_de_fora_e_reaplicado()
    {
        var t = Abrir("");
        NaFila(t, () => t.Find("[data-chip=vencida]").Click());
        Esperar(t, () => Linhas(t) == 3 && ChipAtivo(t) == "vencida");
        Nav.Uri.Should().EndWith("/pagar?situacao=vencida");

        NaFila(t, () => t.Find("#cp-busca").Input("NetFibra"));
        Esperar(t, () => Linhas(t) == 1);
        Nav.Uri.Should().Contain("situacao=vencida").And.Contain("busca=NetFibra");
        Nav.History.Take(2).Should().OnlyContain(h => h.Options.ReplaceHistoryEntry, "a troca de filtro não empilha o histórico: o voltar sai da tela");

        NaFila(t, () => t.Find("#cp-busca").Input(string.Empty));
        Esperar(t, () => Linhas(t) == 3);
        NaFila(t, () => t.Find("[data-chip=aberto]").Click());
        Esperar(t, () => Linhas(t) == 8);
        Nav.Uri.Should().EndWith("/pagar");

        Nav.NavigateTo("pagar?situacao=aprovacao");   // a porta "Aprovar" do Painel
        Esperar(t, () => Linhas(t) == 1 && ChipAtivo(t) == "aprovacao");
    }

    [Fact]
    public void O_aviso_de_aprovacao_filtra_e_escreve_o_endereco()
    {
        var t = Abrir("");
        NaFila(t, () => t.Find(".aviso button").Click());
        Esperar(t, () => Linhas(t) == 1 && ChipAtivo(t) == "aprovacao");
        Nav.Uri.Should().EndWith("/pagar?situacao=aprovacao");
        t.FindAll(".aviso").Should().BeEmpty("com o filtro aplicado, o aviso já foi atendido");
    }

    [Fact]
    public void Acao_lancar_abre_o_formulario_e_sai_do_endereco_na_primeira_troca_de_filtro()
    {
        var t = Abrir("?acao=lancar&situacao=todas");
        Esperar(t, () => t.FindAll("#l-boleto").Count == 1 && Linhas(t) == 10);
        NaFila(t, () => t.Find("[data-chip=paga]").Click());
        Esperar(t, () => Linhas(t) == 1);
        Nav.Uri.Should().EndWith("/pagar?situacao=paga", "o pedido de uma vez (acao) sai do endereço");
    }

    /// <summary>
    /// B58 (produção de teste, 19/11): Ctrl K › "Lançar conta a pagar" com Contas a pagar já aberta. O roteador redesenha a
    /// mesma tela com o endereço novo; o formulário abre e a tela não cai.
    /// </summary>
    [Fact]
    public void Ctrl_K_lancar_com_a_tela_ja_aberta_abre_o_formulario_sem_derrubar_a_tela()
    {
        var t = Abrir(string.Empty);
        NaFila(t, () => Nav.NavigateTo("pagar?acao=lancar"));
        t.SetParametersAndRender();
        Esperar(t, () => t.FindAll("#l-boleto").Count == 1);
        Renderer.UnhandledException.IsCompleted.Should().BeFalse("nenhum erro sem tratamento derruba o circuito");

        // De novo pelo Ctrl K, com o formulário já aberto: continua um formulário só.
        NaFila(t, () => Nav.NavigateTo("pagar?acao=lancar&situacao=todas"));
        t.SetParametersAndRender();
        Esperar(t, () => t.FindAll("#l-boleto").Count == 1 && Linhas(t) == 10);
        Renderer.UnhandledException.IsCompleted.Should().BeFalse();
    }

    /// <summary>B58 com o navegador ainda sem o cdml.js (a causa das quedas de 19/11, B52/B57): o pop-out abre e a tela fica.</summary>
    [Fact]
    public void Acao_lancar_pelo_endereco_abre_o_formulario_sem_derrubar_a_tela()
    {
        JSInterop.SetupVoid("cdml.abrirFlutuante", _ => true).SetException(new Microsoft.JSInterop.JSException("Could not find 'cdml.abrirFlutuante' ('cdml' was undefined)."));
        JSInterop.SetupVoid("cdml.devolverFoco", _ => true).SetException(new Microsoft.JSInterop.JSException("Could not find 'cdml.devolverFoco' ('cdml' was undefined)."));
        var t = Abrir("?acao=lancar");
        Esperar(t, () => t.FindAll("#l-boleto").Count == 1);
        Renderer.UnhandledException.IsCompleted.Should().BeFalse("nenhum erro sem tratamento derruba o circuito");
    }

    /// <summary>A promessa da porta: "Abrir as N contas que vencem hoje" no Painel abre Contas a pagar com exatamente N contas.</summary>
    [Fact]
    public void A_porta_do_Painel_abre_em_Contas_a_pagar_exatamente_as_contas_que_promete()
    {
        var painel = RenderComponent<Painel>();
        Esperar(painel, () => painel.FindAll("[data-indicador-abre]").Count == 4);
        NaFila(painel, () => painel.Find("[data-indicador-abre=pagar]").Click());
        Esperar(painel, () => painel.FindAll("[data-popout-detalhe=pagar] .lista-curta__linha").Count > 0);
        var porta = painel.Find("[data-popout-detalhe=pagar] [data-porta]");
        porta.TextContent.Should().Be("Abrir as 3 contas que vencem hoje");
        porta.GetAttribute("href").Should().Be("pagar?situacao=hoje");

        var t = Abrir("?situacao=hoje");
        Esperar(t, () => Linhas(t) > 0);
        Linhas(t).Should().Be(3);
    }

    [Fact]
    public async Task As_portas_da_fila_do_Painel_levam_ao_filtro_que_a_frase_diz()
    {
        var painel = await Services.GetRequiredService<IPainelFinanceiro>().LerAsync(2026, 11);
        painel.Pendencias.Select(p => p.Href).Should().Contain(["receber?situacao=vencido", "pagar?situacao=vencida", "pagar?situacao=aprovacao"]);
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino("receber-vencidas").Endereco.Should().Be("receber?situacao=vencido");
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino("pagar-vencidas").Endereco.Should().Be("pagar?situacao=vencida");
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino("aprovar").Endereco.Should().Be("pagar?situacao=aprovacao");
    }
}

/// <summary>Um serviço de verdade com um ouvido num método: o teste vê o que a tela pediu, e o serviço responde como sempre.</summary>
public class Espia<T> : System.Reflection.DispatchProxy where T : class
{
    internal T Real { get; set; } = null!;
    internal string Metodo { get; set; } = string.Empty;
    internal Action<object?[]> Ouvir { get; set; } = _ => { };
    /// <summary>Quando devolve algo, é a resposta no lugar da do serviço (para simular falha ou lista trocada).</summary>
    internal Func<object?[], object?>? Trocar { get; set; }

    protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name == Metodo)
        {
            Ouvir(args!);
            if (Trocar?.Invoke(args!) is { } troca) return troca;
        }

        return targetMethod.Invoke(Real, args);
    }
}

public static class Espia
{
    public static T De<T>(T real, string metodo, Action<object?[]> ouvir, Func<object?[], object?>? trocar = null) where T : class
    {
        var p = System.Reflection.DispatchProxy.Create<T, Espia<T>>();
        var e = (Espia<T>)(object)p;
        (e.Real, e.Metodo, e.Ouvir, e.Trocar) = (real, metodo, ouvir, trocar);
        return p;
    }
}
