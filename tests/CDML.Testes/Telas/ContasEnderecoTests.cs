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
        Enderecos.Receber(SituacaoDoTitulo.EmAberto, OrigemDoTitulo.Convenio, "Convênio Fictício A").Should().Be("receber?origem=Convenio#busca=Conv%C3%AAnio%20Fict%C3%ADcio%20A");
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
/// As portas chegam a Contas a receber (prévia, hoje 12/11/2026), agora a lista simples (rodada v84): situacao vira a aba, hoje vira o
/// período "Vence hoje" em Mais filtros, busca preenche a busca, origem=Convenio sem busca abre Por convênio (a lista simples não filtra
/// por origem), o filtro trocado na tela volta ao endereço com replace, e o que não se reconhece é ignorado.
/// </summary>
public class ContasAReceberEnderecoTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();
    private DateOnly Hoje => Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;

    private IRenderedComponent<ContasAReceber> Abrir(string consulta)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"receber{consulta}");
        var t = RenderComponent<ContasAReceber>();
        Pronta(t);
        return t;
    }

    internal static void Pronta(IRenderedFragment t) => Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0
        && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll("[data-contas-vazia], [data-por-convenio], .vazio, .falha").Count > 0));

    internal static string? AbaAtiva(IRenderedFragment t, string prefixo = "aba-") =>
        t.FindAll("[role=tab][aria-selected=true]").Select(a => a.Id).FirstOrDefault(id => id is not null && id.StartsWith(prefixo, StringComparison.Ordinal) && id != "aba-titulos");

    /// <summary>O filtro que a lista pediu ao serviço (o último).</summary>
    private List<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas> Espiar()
    {
        var pedidos = new List<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas>();
        Services.AddScoped<IContasSimplesNaTela>(sp => Espia.De<IContasSimplesNaTela>(sp.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().ContasSimples(sp),
            nameof(IContasSimplesNaTela.ListarAsync), a => pedidos.Add((CDML.Aplicacao.Financeiro.Contas.FiltroDasContas)a[0]!)));
        return pedidos;
    }

    [Theory]
    [InlineData("", "aba-AVencer")]
    [InlineData("?situacao=aberto", "aba-AVencer")]
    [InlineData("?situacao=em-aberto", "aba-AVencer")]
    [InlineData("?situacao=parcial", "aba-AVencer")]
    [InlineData("?situacao=todas", "aba-AVencer")]
    [InlineData("?situacao=vencido", "aba-Vencidas")]
    [InlineData("?situacao=VENCIDO", "aba-Vencidas")]
    [InlineData("?situacao=recebido", "aba-Pagas")]
    [InlineData("?aba=Vencidas", "aba-Vencidas")]
    public void Situacao_no_endereco_abre_a_aba_que_responde(string consulta, string aba)
    {
        var pedidos = Espiar();
        var t = Abrir(consulta);
        AbaAtiva(t).Should().Be(aba);
        pedidos[^1].Aba.ToString().Should().Be(aba["aba-".Length..], "a lista pede ao serviço a aba que a tela mostra");
        t.FindAll("[data-chip-filtro=periodo]").Should().BeEmpty("só hoje vira período");
    }

    [Fact]
    public void Vence_hoje_abre_A_vencer_com_o_periodo_de_hoje_em_Mais_filtros()
    {
        var pedidos = Espiar();
        var t = Abrir("?situacao=hoje");
        AbaAtiva(t).Should().Be("aba-AVencer");
        pedidos[^1].Should().Match<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas>(f => f.Aba == CDML.Aplicacao.Financeiro.Contas.AbaDasContas.AVencer && f.De == Hoje && f.Ate == Hoje);
        t.Find("[data-chip-filtro=periodo]").TextContent.Should().Contain("Vence hoje", "o filtro aplicado aparece e sai com um clique");
    }

    [Fact]
    public void Busca_no_endereco_preenche_a_busca_e_filtra()
    {
        var pedidos = Espiar();
        var t = Abrir("#busca=Fict%C3%ADcio%20A");
        t.Find("#cs-busca").GetAttribute("value").Should().Be("Fictício A");
        pedidos[^1].Busca.Should().Be("Fictício A");
    }

    [Fact]
    public void Situacao_e_busca_combinam()
    {
        var pedidos = Espiar();
        var t = Abrir("?situacao=vencido#busca=Carlos");
        AbaAtiva(t).Should().Be("aba-Vencidas");
        t.Find("#cs-busca").GetAttribute("value").Should().Be("Carlos");
        pedidos[^1].Should().Match<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas>(f => f.Aba == CDML.Aplicacao.Financeiro.Contas.AbaDasContas.Vencidas && f.Busca == "Carlos");
    }

    [Theory]
    [InlineData("?origem=Convenio")]
    [InlineData("?origem=convenio")]
    public void Origem_convenio_sem_busca_abre_a_visao_Por_convenio(string consulta)
    {
        var t = Abrir(consulta);
        Esperar(t, () => t.FindAll("[data-por-convenio], .vazio").Count > 0);
        t.Find("#aba-convenio").GetAttribute("aria-selected").Should().Be("true", "o Painel do faturamento promete as contas dos convênios");
    }

    [Fact]
    public void Origem_convenio_com_busca_abre_a_lista_buscando_o_convenio()
    {
        var t = Abrir("?origem=Convenio#busca=Conv%C3%AAnio%20Fict%C3%ADcio%20A");
        t.Find("#aba-titulos").GetAttribute("aria-selected").Should().Be("true");
        t.Find("#cs-busca").GetAttribute("value").Should().Be("Convênio Fictício A");
    }

    [Theory]
    [InlineData("?situacao=xyz")]
    [InlineData("?origem=nada")]
    [InlineData("?origem=Particular")]
    [InlineData("?situacao=%3Cscript%3E&origem=7&visao=outra&acao=qualquer&aba=2&periodo=sempre")]
    public void Valor_invalido_no_endereco_e_ignorado_e_a_tela_abre_na_lista_de_partida(string consulta)
    {
        var t = Abrir(consulta);
        t.Find("#aba-titulos").GetAttribute("aria-selected").Should().Be("true");
        AbaAtiva(t).Should().Be("aba-AVencer");
        t.FindAll("[data-chip-filtro]").Should().BeEmpty("valor desconhecido não vira filtro");
        t.FindAll(".falha, [data-flutuante=nova-conta]").Should().BeEmpty();
    }

    [Fact]
    public void Filtro_trocado_na_tela_volta_ao_endereco_com_replace()
    {
        var t = Abrir("");
        NaFila(t, () => t.Find("#aba-Vencidas").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-Vencidas");
        Nav.Uri.Should().EndWith("/receber?situacao=vencido", "a aba escreve a mesma palavra que a porta do Painel");

        NaFila(t, () => t.Find("#cs-busca").Input("Carlos"));
        Esperar(t, () => t.Find("#cs-busca").GetAttribute("value") == "Carlos");
        Nav.Uri.Should().EndWith("situacao=vencido", "a busca digitada fica na tela, fora do endereço (v114, LGPD: BuscaNoEndereco)");
        Nav.History.Take(2).Should().OnlyContain(h => h.Options.ReplaceHistoryEntry, "a troca de filtro não empilha o histórico: o voltar sai da tela");

        // De volta à lista de partida, o endereço fica limpo: só entra nele o que foge do padrão.
        NaFila(t, () => t.Find("#cs-busca").Input(string.Empty));
        Esperar(t, () => string.IsNullOrEmpty(t.Find("#cs-busca").GetAttribute("value")));
        NaFila(t, () => t.Find("#aba-AVencer").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-AVencer");
        Nav.Uri.Should().EndWith("/receber");

        NaFila(t, () => t.Find("#aba-Pagas").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-Pagas");
        Nav.Uri.Should().EndWith("/receber?situacao=recebido");
    }

    [Fact]
    public void Vence_hoje_que_sai_dos_filtros_sai_do_endereco()
    {
        var t = Abrir("?situacao=hoje");
        NaFila(t, () => t.Find("[data-chip-filtro=periodo]").Click());
        Esperar(t, () => t.FindAll("[data-chip-filtro=periodo]").Count == 0);
        Nav.Uri.Should().EndWith("/receber", "a palavra hoje não volta a ligar o período depois que a pessoa o tirou");
    }

    [Fact]
    public void Endereco_que_muda_por_fora_e_reaplicado()
    {
        var t = Abrir("?situacao=vencido");
        AbaAtiva(t).Should().Be("aba-Vencidas");

        NaFila(t, () => Nav.NavigateTo("receber#busca=Operadora"));   // o voltar do navegador, ou outra porta
        Esperar(t, () => AbaAtiva(t) == "aba-AVencer" && t.Find("#cs-busca").GetAttribute("value") == "Operadora");

        NaFila(t, () => Nav.NavigateTo("receber"));   // o item do menu
        Esperar(t, () => string.IsNullOrEmpty(t.Find("#cs-busca").GetAttribute("value")));
    }

    [Fact]
    public void A_visao_por_convenio_vem_do_endereco_e_volta_para_ele_e_Ver_titulos_busca_o_convenio()
    {
        var t = Abrir("");
        NaFila(t, () => t.Find("#aba-convenio").Click());
        Esperar(t, () => t.FindAll("[data-por-convenio] tbody tr").Count > 0);
        Nav.Uri.Should().EndWith("/receber?visao=convenio");

        var nome = t.Find("[data-por-convenio] tbody tr td").TextContent.Trim();
        NaFila(t, () => t.Find("[data-por-convenio] tbody tr button").Click());
        Esperar(t, () => t.FindAll("[data-por-convenio]").Count == 0 && t.FindAll("#cs-busca").Count == 1 && t.Find("#cs-busca").GetAttribute("value") == nome);
        Nav.Uri.Should().NotContain("visao=").And.Contain("busca=" + Uri.EscapeDataString(nome));
    }

    [Fact]
    public void Acao_receber_mostra_o_pedido_de_escolha_e_sai_do_endereco_na_primeira_troca_de_aba()
    {
        var t = Abrir("?acao=receber");
        t.FindAll("[data-pedido-de-escolha]").Should().ContainSingle().Which.TextContent.Should().Contain("Escolha na lista a conta que foi paga");
        NaFila(t, () => t.Find("#aba-Vencidas").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-Vencidas");
        Nav.Uri.Should().EndWith("/receber?situacao=vencido", "o pedido de uma vez (acao) sai do endereço");
        t.FindAll("[data-pedido-de-escolha]").Should().BeEmpty();
    }

    [Fact]
    public void Acao_nova_abre_a_Nova_conta()
    {
        var t = Abrir("?acao=nova");
        Esperar(t, () => t.FindAll("[data-flutuante=nova-conta] #nc-quem").Count == 1);
    }

    /// <summary>As portas do Painel ("Abrir os N títulos…") abrem Contas a receber na aba e no período que prometem.</summary>
    [Fact]
    public void Cada_porta_do_Painel_abre_em_Contas_a_receber_a_aba_que_promete()
    {
        var painel = RenderComponent<Painel>();
        Esperar(painel, () => painel.FindAll("[data-indicador-abre]").Count == 4);
        var gatilhos = new List<string> { "[data-indicador-abre=vencido]", "[data-indicador-abre=entrou]" };   // "A receber hoje" mora no pop-out de "Entrou"

        var portas = new List<string>();
        foreach (var gatilho in gatilhos)
        {
            NaFila(painel, () => painel.Find(gatilho).Click());
            Esperar(painel, () => painel.FindAll("[data-popout-detalhe] [data-porta]").Count == 1);
            portas.Add(painel.Find("[data-popout-detalhe] [data-porta]").GetAttribute("href")!);
            NaFila(painel, () => painel.Find(gatilho).Click());   // fecha
            Esperar(painel, () => painel.FindAll("[data-popout-detalhe]").Count == 0);
        }

        portas.Should().Equal("receber?situacao=vencido", "receber?situacao=hoje");
        var vencidas = Abrir("?situacao=vencido");
        AbaAtiva(vencidas).Should().Be("aba-Vencidas");
        var hoje = Abrir("?situacao=hoje");
        (AbaAtiva(hoje), hoje.FindAll("[data-chip-filtro=periodo]").Count).Should().Be(("aba-AVencer", 1));
    }
}

/// <summary>O mesmo para Contas a pagar (prévia, hoje 12/11/2026): situação e busca vêm do endereço e voltam para ele; aprovacao abre as aprovações.</summary>
public class ContasAPagarEnderecoTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();
    private DateOnly Hoje => Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;

    private IRenderedComponent<ContasAPagar> Abrir(string consulta)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pagar{consulta}");
        var t = RenderComponent<ContasAPagar>();
        ContasAReceberEnderecoTests.Pronta(t);
        return t;
    }

    private static string? AbaAtiva(IRenderedFragment t) => ContasAReceberEnderecoTests.AbaAtiva(t);

    private List<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas> Espiar()
    {
        var pedidos = new List<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas>();
        Services.AddScoped<IContasSimplesNaTela>(sp => Espia.De<IContasSimplesNaTela>(sp.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().ContasSimples(sp),
            nameof(IContasSimplesNaTela.ListarAsync), a => pedidos.Add((CDML.Aplicacao.Financeiro.Contas.FiltroDasContas)a[0]!)));
        return pedidos;
    }

    [Theory]
    [InlineData("", "aba-AVencer")]
    [InlineData("?situacao=aberto", "aba-AVencer")]
    [InlineData("?situacao=todas", "aba-AVencer")]
    [InlineData("?situacao=vencida", "aba-Vencidas")]
    [InlineData("?situacao=vencido", "aba-Vencidas")]
    [InlineData("?situacao=paga", "aba-Pagas")]
    public void Situacao_no_endereco_abre_a_aba_que_responde(string consulta, string aba)
    {
        var t = Abrir(consulta);
        AbaAtiva(t).Should().Be(aba);
        t.FindAll("[data-flutuante=aprovacoes]").Should().BeEmpty();
    }

    [Fact]
    public void Vence_hoje_abre_A_vencer_com_o_periodo_de_hoje()
    {
        var pedidos = Espiar();
        var t = Abrir("?situacao=hoje");
        AbaAtiva(t).Should().Be("aba-AVencer");
        pedidos[^1].Should().Match<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas>(f => f.De == Hoje && f.Ate == Hoje && f.Natureza == CDML.Dominio.Financeiro.NaturezaDoTitulo.Pagar);
        t.Find("[data-chip-filtro=periodo]").TextContent.Should().Contain("Vence hoje");
    }

    [Fact]
    public void Aprovacao_no_endereco_abre_as_contas_que_aguardam_aprovacao()
    {
        var t = Abrir("?situacao=aprovacao");
        Esperar(t, () => t.FindAll("[data-flutuante=aprovacoes]").Count == 1);
        AbaAtiva(t).Should().Be("aba-AVencer");
        t.FindAll("[data-lista-aprovacoes] [data-aprovacao], [data-flutuante=aprovacoes] .vazio").Should().NotBeEmpty();
    }

    [Fact]
    public void Busca_no_endereco_preenche_o_campo_e_combina_com_a_situacao()
    {
        var pedidos = Espiar();
        var t = Abrir("?situacao=paga#busca=Papelaria");
        AbaAtiva(t).Should().Be("aba-Pagas");
        t.Find("#cs-busca").GetAttribute("value").Should().Be("Papelaria");
        pedidos[^1].Should().Match<CDML.Aplicacao.Financeiro.Contas.FiltroDasContas>(f => f.Aba == CDML.Aplicacao.Financeiro.Contas.AbaDasContas.Pagas && f.Busca == "Papelaria");
    }

    [Theory]
    [InlineData("?situacao=xyz")]
    [InlineData("?situacao=estornada&acao=outra")]
    [InlineData("?aba=7&categoria=nada")]
    public void Valor_invalido_no_endereco_e_ignorado_e_a_tela_abre_na_lista_de_partida(string consulta)
    {
        var t = Abrir(consulta);
        AbaAtiva(t).Should().Be("aba-AVencer");
        t.FindAll(".falha, [data-flutuante=nova-conta], [data-flutuante=aprovacoes], [data-chip-filtro]").Should().BeEmpty();
    }

    [Fact]
    public void Filtro_trocado_na_tela_volta_ao_endereco_com_replace_e_o_endereco_de_fora_e_reaplicado()
    {
        var t = Abrir("");
        NaFila(t, () => t.Find("#aba-Vencidas").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-Vencidas");
        Nav.Uri.Should().EndWith("/pagar?situacao=vencida");

        NaFila(t, () => t.Find("#cs-busca").Input("NetFibra"));
        Esperar(t, () => t.Find("#cs-busca").GetAttribute("value") == "NetFibra");
        Nav.Uri.Should().EndWith("situacao=vencida", "a busca digitada fica na tela, fora do endereço (v114, LGPD: BuscaNoEndereco)");
        Nav.History.Take(2).Should().OnlyContain(h => h.Options.ReplaceHistoryEntry, "a troca de filtro não empilha o histórico: o voltar sai da tela");

        NaFila(t, () => t.Find("#cs-busca").Input(string.Empty));
        NaFila(t, () => t.Find("#aba-AVencer").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-AVencer");
        Nav.Uri.Should().EndWith("/pagar");

        NaFila(t, () => Nav.NavigateTo("pagar?situacao=paga"));   // outra porta, ou o voltar do navegador
        Esperar(t, () => AbaAtiva(t) == "aba-Pagas");
        NaFila(t, () => Nav.NavigateTo("pagar?situacao=aprovacao"));   // a porta "Aprovar" do Painel
        Esperar(t, () => t.FindAll("[data-flutuante=aprovacoes]").Count == 1 && AbaAtiva(t) == "aba-AVencer");
    }

    [Fact]
    public void A_faixa_de_aprovacao_abre_as_contas_que_aguardam()
    {
        var t = Abrir("");
        Esperar(t, () => t.FindAll("[data-aguardando-aprovacao]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=ver-aprovacoes]").Click());
        Esperar(t, () => t.FindAll("[data-lista-aprovacoes] [data-aprovacao]").Count > 0);
    }

    [Fact]
    public void Acao_lancar_abre_o_formulario_e_sai_do_endereco_na_primeira_troca_de_aba()
    {
        var t = Abrir("?acao=lancar&situacao=todas");
        Esperar(t, () => t.FindAll("[data-flutuante=nova-conta] #nc-quem").Count == 1);
        NaFila(t, () => t.Find("#aba-Pagas").Click());
        Esperar(t, () => AbaAtiva(t) == "aba-Pagas");
        Nav.Uri.Should().EndWith("/pagar?situacao=paga", "o pedido de uma vez (acao) sai do endereço: o F5 não reabre o formulário");
        t.FindAll("[data-flutuante=nova-conta]").Should().ContainSingle("continua um formulário só");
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
        Esperar(t, () => t.FindAll("#nc-quem").Count == 1);
        Renderer.UnhandledException.IsCompleted.Should().BeFalse("nenhum erro sem tratamento derruba o circuito");

        // De novo pelo Ctrl K, com o formulário já aberto: continua um formulário só.
        NaFila(t, () => Nav.NavigateTo("pagar?acao=lancar&situacao=vencida"));
        t.SetParametersAndRender();
        Esperar(t, () => t.FindAll("#nc-quem").Count == 1 && AbaAtiva(t) == "aba-Vencidas");
        Renderer.UnhandledException.IsCompleted.Should().BeFalse();
    }

    /// <summary>B58 com o navegador ainda sem o cdml.js (a causa das quedas de 19/11, B52/B57): o pop-out abre e a tela fica.</summary>
    [Fact]
    public void Acao_lancar_pelo_endereco_abre_o_formulario_sem_derrubar_a_tela()
    {
        JSInterop.SetupVoid("cdml.abrirFlutuante", _ => true).SetException(new Microsoft.JSInterop.JSException("Could not find 'cdml.abrirFlutuante' ('cdml' was undefined)."));
        JSInterop.SetupVoid("cdml.devolverFoco", _ => true).SetException(new Microsoft.JSInterop.JSException("Could not find 'cdml.devolverFoco' ('cdml' was undefined)."));
        var t = Abrir("?acao=lancar");
        Esperar(t, () => t.FindAll("#nc-quem").Count == 1);
        Renderer.UnhandledException.IsCompleted.Should().BeFalse("nenhum erro sem tratamento derruba o circuito");
    }

    /// <summary>A promessa da porta: "Abrir as N contas que vencem hoje" no Painel abre Contas a pagar em A vencer, com o período de hoje.</summary>
    [Fact]
    public void A_porta_do_Painel_abre_em_Contas_a_pagar_as_contas_que_vencem_hoje()
    {
        var pedidos = Espiar();
        var painel = RenderComponent<Painel>();
        Esperar(painel, () => painel.FindAll("[data-indicador-abre]").Count == 4);
        NaFila(painel, () => painel.Find("[data-indicador-abre=pagar]").Click());
        Esperar(painel, () => painel.FindAll("[data-popout-detalhe=pagar] .lista-curta__linha").Count > 0);
        painel.Find("[data-popout-detalhe=pagar] [data-porta]").GetAttribute("href").Should().Be("pagar?situacao=hoje");

        var t = Abrir("?situacao=hoje");
        (AbaAtiva(t), pedidos[^1].De, pedidos[^1].Ate).Should().Be(("aba-AVencer", Hoje, Hoje));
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
