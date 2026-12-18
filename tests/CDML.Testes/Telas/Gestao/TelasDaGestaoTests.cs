using System.Reflection;
using Bunit;
using CDML.Aplicacao.Analise.Gestao;
using CDML.Dominio.Recursos;
using CDML.Web.Design;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Moldura;
using CDML.Web.Telas.Analise.Gestao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using G = CDML.Aplicacao.Gestao.PermissoesDaGestao;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas.Gestao;

/// <summary>
/// As cinco telas das portas novas da gestão (v122) sobre leituras fictícias: os números de topo, a lista, o pop-out grande,
/// a folha A4, os três estados, a permissão de cada uma e as abas que somem com o recurso desligado.
/// </summary>
public class TelasDaGestaoTests : ContextoDasTelas
{
    private GestaoFalsa Com(GestaoFalsa.Modo modo = GestaoFalsa.Modo.Cheio)
    {
        var falsa = new GestaoFalsa(modo);
        Services.AddScoped<IResultadoEProjecao>(_ => falsa);
        Services.AddScoped<IProducaoEAgenda>(_ => falsa);
        return falsa;
    }

    private static IRenderedComponent<T> Pronta<T>(IRenderedComponent<T> t) where T : IComponent
    {
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0);
        t.Markup.Should().NotContain("@if").And.NotContain("@foreach").And.NotContain("{{");
        return t;
    }

    private static IReadOnlyList<string> Numeros(IRenderedFragment t) => t.FindAll("[data-numero]").Select(n => n.GetAttribute("data-numero")!).ToList();

    [Fact]
    public void Resultado_mostra_a_sobra_contra_o_mes_anterior_e_abre_a_conta_em_pop_out()
    {
        Com();
        var t = Pronta(RenderComponent<ResultadoDoMes>());
        t.Find("h1").TextContent.Should().Be("Resultado do mês");
        t.FindAll("[data-porta] a").Select(a => a.GetAttribute("href")).Should().Contain(RecursosDaGestaoV122.RotaDaProjecao);
        t.Find("[data-numero=sobra]").TextContent.Should().Contain("4.000,00").And.Contain("+33,3%");
        t.FindAll("tr[data-linha]").Should().HaveCount(4);
        NaFila(t, () => t.FindAll("tr[data-linha]")[0].Click());
        t.Find("[data-detalhe-grande]").TextContent.Should().Contain("Particular").And.Contain("Convênio");
    }

    [Fact]
    public void Projecao_vai_dia_a_dia_e_avisa_quando_o_saldo_fica_negativo()
    {
        Com();
        var t = Pronta(RenderComponent<ProjecaoDeCaixaDaGestao>());
        t.Find("h1").TextContent.Should().Be("Projeção de caixa");
        Numeros(t).Should().HaveCount(4);
        TotalDaLista(t).Should().Be(31, "hoje mais 30 dias, um por linha");
        t.FindAll(".aviso").Should().NotBeEmpty("o saldo fictício fica negativo no dia 15/11");
    }

    [Fact]
    public void Producao_mostra_quem_fica_sem_regra_de_repasse_e_o_que_fica_na_clinica()
    {
        Com();
        var t = Pronta(RenderComponent<ProducaoPorProfissional>());
        t.Find("h1").TextContent.Should().Be("Produção por profissional");
        t.FindAll("tr[data-linha]").Should().HaveCount(2);
        t.Markup.Should().Contain("Dr. Bruno Exemplo");
        t.Find("[data-numero=fica]").TextContent.Should().Contain("–", "com um profissional sem regra o total do repasse não fecha");
        t.FindAll("[data-porta] a").Select(a => a.GetAttribute("href")).Should().Contain(RecursosDaGestaoV122.RotaDaAgenda).And.Contain(RecursosDaGestaoV122.RotaDoRanking);
    }

    [Fact]
    public void Ocupacao_troca_de_profissional_para_dia_da_semana()
    {
        Com();
        var t = Pronta(RenderComponent<OcupacaoDaAgendaNaGestao>());
        t.Find("[data-numero=ocupacao]").TextContent.Should().Contain("66,7%").And.Contain("40 de 60 horários");
        t.Find("[data-numero=faltas]").TextContent.Should().Contain("7,5%");
        t.FindAll("tr[data-linha]").Select(l => l.GetAttribute("data-recorte")).Should().Equal("Dra. Ana Fictícia", "Dr. Bruno Exemplo");
        NaFila(t, () => t.Find("#agenda-recorte-pilulas-semana").Click());
        Esperar(t, () => t.FindAll("tr[data-recorte=Segunda]").Count == 1);
        t.FindAll("tr[data-linha]").Should().HaveCount(2);
    }

    [Fact]
    public void Ranking_poe_o_mais_feito_primeiro_com_o_ticket_e_a_sessao_sem_ticket()
    {
        Com();
        var t = Pronta(RenderComponent<RankingDosAtendimentos>());
        t.Find("[data-numero=realizados]").TextContent.Should().Contain("19");
        var linhas = t.FindAll("tr[data-linha]");
        linhas.Select(l => l.GetAttribute("data-atendimento")).Should().Equal("Consulta clínica", "Ultrassom fictício", "Sessão do pacote");
        linhas[0].TextContent.Should().Contain("1º").And.Contain("150,00");
        linhas[2].TextContent.Should().Contain("–", "sessão de pacote fica fora do ticket");
    }

    [Fact]
    public void Sem_dado_cada_tela_mostra_o_vazio_e_com_falha_a_frase_de_falha()
    {
        Com(GestaoFalsa.Modo.Vazio);
        foreach (var t in Todas()) Pronta(t).FindAll("[data-gestao-vazio]").Should().ContainSingle(t.Instance.GetType().Name);
    }

    [Fact]
    public void Com_falha_cada_tela_mostra_a_falha_e_nao_o_vazio()
    {
        Com(GestaoFalsa.Modo.Falha);
        foreach (var t in Todas())
        {
            Pronta(t).FindAll("[data-estado=falha]").Should().ContainSingle(t.Instance.GetType().Name);
            t.FindAll("[data-estado=vazio]").Should().BeEmpty("não conseguir ler não se parece com não haver nada");
        }
    }

    private IEnumerable<IRenderedComponent<IComponent>> Todas()
    {
        yield return Como(RenderComponent<ResultadoDoMes>());
        yield return Como(RenderComponent<ProjecaoDeCaixaDaGestao>());
        yield return Como(RenderComponent<ProducaoPorProfissional>());
        yield return Como(RenderComponent<OcupacaoDaAgendaNaGestao>());
        yield return Como(RenderComponent<RankingDosAtendimentos>());
    }

    private static IRenderedComponent<IComponent> Como<T>(IRenderedComponent<T> t) where T : IComponent => (IRenderedComponent<IComponent>)(object)t;

    [Theory]
    [InlineData(typeof(ResultadoDoMes), G.VerResultado)]
    [InlineData(typeof(ProjecaoDeCaixaDaGestao), G.VerResultado)]
    [InlineData(typeof(ProducaoPorProfissional), G.VerProducao)]
    [InlineData(typeof(OcupacaoDaAgendaNaGestao), G.VerProducao)]
    [InlineData(typeof(RankingDosAtendimentos), G.VerProducao)]
    public void Cada_tela_pede_a_permissao_da_gestao_e_a_do_financeiro(Type tela, string permissao) =>
        tela.GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao.Should().Be(permissao + "&" + Fin.Ver);

    [Fact]
    public void O_periodo_e_uma_escolha_que_vira_lista_no_celular()
    {
        Com();
        var t = Pronta(RenderComponent<ProducaoPorProfissional>());
        t.FindAll(".gestao-escolha__pilulas").Should().ContainSingle("na mesa, pílulas");
        t.FindAll(".gestao-escolha__selecao").Should().ContainSingle("no celular, a mesma escolha numa lista (o CSS mostra uma por largura)");
        t.FindAll(".gestao-filtro__profissional").Should().ContainSingle();
    }

    [Fact]
    public void Recurso_desligado_tira_a_aba_da_porta()
    {
        var porta = RenderComponent<PortaComVisoes>(x => x.Add(c => c.Grupo, PortasDaAnaliseEGestao.ProducaoEAgenda).Add(c => c.Ativa, "producao")
            .AddCascadingValue("RecursosDesligados", (IReadOnlySet<string>)new HashSet<string> { RecursosDaGestaoV122.ProducaoEAgenda }));
        porta.FindAll("[data-porta] a").Should().BeEmpty("a porta inteira é de um recurso só");
    }
}
