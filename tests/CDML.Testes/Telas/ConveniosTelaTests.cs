using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Web.Design;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Convenios;

namespace CDML.Testes.Telas;

/// <summary>Convênios e preços sobre a prévia (dados fictícios, hoje = 12/11/2026): lista, novo convênio, preço retroativo e encerrar.</summary>
public class ConveniosTelaTests : ContextoDasTelas
{
    private Guid IdDe(string nome) => Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.Single(c => c.Nome == nome).ConvenioId;

    private IRenderedComponent<Tela> Abrir(string endereco = "configuracao/convenios")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(endereco);
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && !t.Markup.Contains("Carregando", StringComparison.Ordinal));
        return t;
    }

    private IRenderedComponent<Tela> AbrirConvenio(string nome) => Abrir($"configuracao/convenios?convenio={IdDe(nome)}");

    [Fact]
    public void Abre_com_os_cartoes_ativo_pausado_e_encerrado_no_fim()
    {
        var t = Abrir();

        var cartoes = t.FindAll("[data-cartao-convenio]");
        cartoes.Should().HaveCount(5);
        cartoes[^1].TextContent.Should().Contain("Convênio Fictício D").And.Contain("Encerrado em 30/06");
        var a = cartoes.Single(c => c.TextContent.Contains("Convênio Fictício A", StringComparison.Ordinal));
        a.GetAttribute("data-convenio").Should().Be("ativo");
        a.TextContent.Should().Contain("ANS 999981").And.Contain("Envio em 60 dias").And.Contain("Pagamento em 30 dias").And.Contain("Autorização: em 2 procedimentos");
        cartoes.Single(c => c.TextContent.Contains("Convênio Fictício C", StringComparison.Ordinal)).QuerySelector(".chip")!.TextContent.Should().Be("Pausado");
        t.FindAll("[data-acao=novo-convenio]").Should().ContainSingle();
    }

    [Fact]
    public void Convenio_aberto_mostra_a_tabela_com_a_vigencia_e_o_historico_na_linha_do_tempo()
    {
        var t = AbrirConvenio("Convênio Fictício A");

        var consulta = t.Find("[data-preco='10101012']");
        consulta.TextContent.Should().Contain("Consulta em consultório").And.Contain(Formato.Dinheiro(120.00m)).And.Contain("01/09/2026");
        t.Find("[data-preco='20104219']").TextContent.Should().Contain("exige autorização");

        consulta.QuerySelector("[data-acao=historico]")!.Click();
        // O histórico carrega depois do clique (leitura assíncrona): espera os itens antes de conferir.
        Esperar(t, () => t.FindAll("[data-popout-historico] .preco-item").Count > 0);
        var itens = t.FindAll("[data-popout-historico] .preco-item");
        itens.Select(i => i.QuerySelector(".preco-item__valor")!.TextContent).Should().Equal(Formato.Dinheiro(120.00m), Formato.Dinheiro(112.75m), Formato.Dinheiro(98.40m));
        itens[0].GetAttribute("data-vigencia").Should().Be("vigente");
        itens[1].QuerySelector(".preco-item__periodo")!.TextContent.Should().Be("01/04/2026 a 31/08/2026");
    }

    [Fact]
    public void Cria_um_convenio_e_ele_aparece_na_lista()
    {
        var t = Abrir();

        t.Find("[data-acao=novo-convenio]").Click();
        Esperar(t, () => t.FindAll("#nc-cadastro").Count == 1);
        var cadastro = t.Find("#nc-cadastro");
        cadastro.Change(cadastro.QuerySelectorAll("option").First(o => o.TextContent.Contains("Plano Saúde Exemplo", StringComparison.Ordinal)).GetAttribute("value"));
        t.Find("#nc-ans").Input("123");
        t.Find("[data-acao=criar-convenio]").Click();
        Esperar(t, () => t.FindAll("#nc-ans-erro").Count == 1);
        t.Find("#nc-ans-erro").TextContent.Should().Contain("6 números");

        t.Find("#nc-ans").Input("999986");
        t.Find("#nc-envio").Input("45");
        t.Find("[data-acao=criar-convenio]").Click();

        Esperar(t, () => t.FindAll("[data-cartao-convenio]").Count == 6);
        t.FindAll("[data-cartao-convenio]").Should().Contain(c => c.TextContent.Contains("Plano Saúde Exemplo", StringComparison.Ordinal) && c.TextContent.Contains("Envio em 45 dias", StringComparison.Ordinal));
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.StartsWith("Convênio configurado", StringComparison.Ordinal));
    }

    [Fact]
    public void Novo_preco_com_data_passada_avisa_que_guias_baixadas_nao_mudam_e_salva()
    {
        var t = AbrirConvenio("Convênio Fictício A");

        t.Find("[data-preco='40101010'] [data-acao=novo-preco]").Click();
        Esperar(t, () => t.FindAll("#np-valor").Count == 1);
        t.Find("#np-desde").GetAttribute("value").Should().Be("01/12/2026", "o início vem com o 1º dia do mês seguinte");
        t.FindAll("[data-aviso-retroativo]").Should().BeEmpty();

        t.Find("#np-desde").Change("01/11/2026");
        var aviso = t.Find("[data-aviso-retroativo]");
        aviso.TextContent.Should().Contain("Vigência retroativa, desde 01/11/2026").And.Contain("Guias já baixadas não mudam de valor");
        t.Find("[data-aviso-anterior]").TextContent.Should().Contain(Formato.Dinheiro(38.90m)).And.Contain("termina em 31/10/2026");

        t.Find("#np-valor").Change("42,50");
        t.Find("[data-acao=salvar-preco]").Click();

        Esperar(t, () => t.Find("[data-preco='40101010']").TextContent.Contains(Formato.Dinheiro(42.50m), StringComparison.Ordinal));
        t.Find("[data-preco='40101010']").TextContent.Should().Contain("01/11/2026");
        t.Find("[data-preco='40101010'] [data-acao=historico]").Click();
        // O histórico carrega depois do clique (leitura assíncrona): espera os itens antes de conferir.
        Esperar(t, () => t.FindAll("[data-popout-historico] .preco-item__periodo").Count == 2);
        t.FindAll("[data-popout-historico] .preco-item__periodo").Select(p => p.TextContent).Should().Equal("desde 01/11/2026 · vigente", "01/01/2026 a 31/10/2026");
    }

    [Fact]
    public void Preco_que_comeca_antes_do_anterior_e_recusado_no_campo_da_data()
    {
        var t = AbrirConvenio("Convênio Fictício A");

        t.Find("[data-preco='10101012'] [data-acao=novo-preco]").Click();
        Esperar(t, () => t.FindAll("#np-valor").Count == 1);
        t.Find("#np-desde").Change("01/08/2026");
        t.Find("#np-valor").Change("125,00");
        t.Find("[data-acao=salvar-preco]").Click();

        Esperar(t, () => t.FindAll("#np-desde-erro").Count == 1);
        t.Find("#np-desde-erro").TextContent.Should().Contain("Já existe preço para este procedimento desde 01/09/2026");
    }

    [Fact]
    public void Encerrar_pede_confirmacao_clara_de_que_e_definitivo_e_so_encerra_ao_confirmar()
    {
        var t = AbrirConvenio("Convênio Fictício B");

        t.Find("[data-acao=encerrar]").Click();
        Esperar(t, () => t.FindAll("[data-aviso-encerrar]").Count == 1);
        t.Markup.Should().Contain("Encerrar é definitivo: convênio encerrado não volta.");
        t.Find("[data-aviso-encerrar]").TextContent.Should().Contain("não pode ser reativado").And.Contain("Pausar");
        t.Find("#enc-data").GetAttribute("value").Should().Be("12/11/2026");
        Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.Single(c => c.Nome == "Convênio Fictício B").Situacao.Should().Be(SituacaoDoConvenio.Ativo, "nada muda antes de confirmar");

        t.Find("[data-acao=confirmar-encerrar]").Click();

        Esperar(t, () => t.Find("[data-situacao-convenio]").TextContent == "Encerrado em 12/11");
        t.FindAll("[data-acao=pausar]").Should().BeEmpty("encerrado não pausa nem reativa");
        t.FindAll("[data-acao=novo-preco]").Should().BeEmpty("encerrado não recebe preço novo");
    }

    [Fact]
    public void Pausar_pergunta_antes_e_o_pausado_ganha_Reativar()
    {
        var t = AbrirConvenio("Operadora Exemplo");
        var camada = RenderComponent<CamadaDeDialogos>();

        t.Find("[data-acao=pausar]").Click();
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-acao=reativar]").Count == 1);
        t.Find("[data-situacao-convenio]").TextContent.Should().Be("Pausado");
    }

    [Fact]
    public void Sem_a_permissao_de_configurar_so_le()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = AbrirConvenio("Convênio Fictício A");

        t.FindAll("[data-acao=novo-preco]").Should().BeEmpty();
        t.FindAll("[data-acao=pausar]").Should().BeEmpty();
        t.FindAll("[data-acao=historico]").Should().NotBeEmpty("o histórico é leitura");
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Ana Faturamento";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver or CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver;
    }
}
