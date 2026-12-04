using Bunit;
using CDML.Aplicacao.Analise.Radar;
using CDML.Web.Moldura;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, "O mês que vem aí" na tela (bUnit): os três números com a faixa, as frases, a conta aberta linha a linha e o aviso de
/// caixa negativo só quando a faixa chega abaixo de zero. A visão mora na porta Fluxo de caixa e some dela com o recurso
/// desligado. Dados fictícios.
/// </summary>
public class MesQueVemAiTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed class Fixo(MesQueVemAi m) : IMesQueVemAi
    {
        public Task<MesQueVemAi> DosProximosDiasAsync(CancellationToken ct = default) => Task.FromResult(m);
    }

    private static MesQueVemAi Previsao(decimal aPagar, IReadOnlyList<SemanaDeComparecimento>? semanas = null) =>
        RegrasDoMesQueVem.Montar(new FatosDoMesQueVem(Hoje, 40, 0, 10000m, 6000m, 0m, semanas ?? [new(18, 2), new(16, 4)], 1000m, aPagar, 0m, 500m));

    private IRenderedComponent<MesQueVem> Abrir(MesQueVemAi m)
    {
        Services.AddScoped<IMesQueVemAi>(_ => new Fixo(m));
        var t = RenderComponent<MesQueVem>();
        Esperar(t, () => t.FindAll("[data-conta-do-mes]").Count == 1);
        return t;
    }

    private static string Texto(AngleSharp.Dom.IElement e) => e.TextContent.Replace(' ', ' ').Trim();

    [Fact]
    public void Mostra_a_faixa_as_frases_e_a_conta_e_avisa_quando_o_caixa_pode_ficar_negativo()
    {
        var t = Abrir(Previsao(aPagar: 7000m));

        Texto(t.Find("[data-numero=receita]")).Should().Contain("8.500,00").And.Contain("entre R$ 8.000,00 e R$ 9.000,00");
        Texto(t.Find("[data-numero=entradas]")).Should().Contain("6.100,00").And.Contain("entre R$ 5.800,00 e R$ 6.400,00");
        Texto(t.Find("[data-numero=saidas]")).Should().Contain("7.000,00");
        t.FindAll("[data-frases-do-mes] p").Select(p => p.TextContent).Select(p => p.Replace('\u00a0', ' ')).Should().Contain("Com o saldo de hoje, R$ 500,00, o caixa deve chegar a 12/12 com -R$ 400,00 (entre -R$ 700,00 e -R$ 100,00).");
        t.FindAll("[data-acao=ver-saldo-dia-a-dia], [data-acao=ver-contas-a-pagar]").Should().HaveCount(2);
        Texto(t.Find("[data-linha=comparecimento]")).Should().Be("85 (entre 80 e 90)");
        Texto(t.Find("[data-linha=horarios]")).Should().Be("40");
        t.FindAll("[data-caixa-negativo]").Should().HaveCount(1);
    }

    [Fact]
    public void Com_caixa_folgado_nao_avisa_e_sem_historico_diz_que_falta_historico()
    {
        var t = Abrir(Previsao(aPagar: 1000m, semanas: []));

        t.FindAll("[data-caixa-negativo]").Should().BeEmpty();
        Texto(t.Find("[data-linha=comparecimento]")).Should().Be("sem histórico ainda");
        Texto(t.Find("[data-numero=receita]")).Should().Contain("10.000,00").And.Contain("sem faixa: falta histórico");
    }

    [Fact]
    public void A_porta_sem_o_recurso_perde_a_visao_e_a_rota_direta_fecha()
    {
        PortasDoFinanceiro.FluxoDeCaixaCom(mesQueVemLigado: false).Visoes.Select(v => v.Endereco).Should().Equal("fluxo", "previsao");
        PortasDoFinanceiro.FluxoDeCaixaCom(mesQueVemLigado: true).Visoes.Select(v => v.Endereco).Should().Equal("fluxo", "previsao", "o-mes-que-vem");
        MenuDoSistema.Todos.Single(i => i.Href == "fluxo").Enderecos.Should().Contain("o-mes-que-vem");
        RotasDosRecursos.ChaveDa("o-mes-que-vem").Should().Be(CDML.Dominio.Recursos.RecursosDoFinanceiro.OMesQueVem);
        var desligado = new HashSet<string>(StringComparer.Ordinal) { CDML.Dominio.Recursos.RecursosDoFinanceiro.OMesQueVem };
        RotasDosRecursos.Abre("o-mes-que-vem", desligado).Should().BeFalse("a rota direta mostra \"Recurso desligado\"");
        RotasDosRecursos.Abre("previsao", desligado).Should().BeTrue("as outras visões da porta continuam abrindo");
    }
}
