using Bunit;
using CDML.Aplicacao.Analise.Radar;
using CDML.Web.Moldura;
using CDML.Web.Telas.Financeiro;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, Radar do dia na tela (bUnit): o resumo em frases, cada linha com o "por que apareceu" e o caminho para acertar, a prova
/// das três contas, e "Está tudo batendo" só quando nada pede atenção e as contas fecham. A visão mora na porta de Entradas e
/// saídas, e some dela com o recurso desligado. Dados fictícios.
/// </summary>
public class RadarDoDiaTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Dia = new(2026, 11, 12);

    private sealed class RadarFixo(RadarDoDia radar) : IRadarDoDia
    {
        public Task<RadarDoDia> DoDiaAsync(DateOnly dia, CancellationToken ct = default) => Task.FromResult(radar);
    }

    private static RadarDoDia Radar(IReadOnlyList<AchadoDoRadar> achados, ProvaDoRadar prova)
    {
        var numeros = new NumerosDoRadar(26, 5200m, 4810.5m);
        return new RadarDoDia(Dia, true, numeros, numeros, new MediaDoRadar(4, 20m, 5000m, 8m),
            ResumoDoRadar.Frases(Dia, true, numeros, numeros, new MediaDoRadar(4, 20m, 5000m, 8m), achados.Count), achados, prova);
    }

    private IRenderedComponent<Radar> Abrir(RadarDoDia? radar = null)
    {
        if (radar is not null) Services.AddScoped<IRadarDoDia>(_ => new RadarFixo(radar));
        var t = RenderComponent<Radar>();
        Esperar(t, () => t.FindAll("[data-prova]").Count == 1);
        return t;
    }

    [Fact]
    public void Com_pendencia_cada_linha_diz_por_que_apareceu_e_leva_a_tela_onde_se_acerta()
    {
        var t = Abrir(Radar(
        [
            new(RegraDoRadar.RecebidoSemAtendimento, "Caio Faltou Exemplo", "Faltou e ficou com R$ 350,00 recebido. Devolva, ou remarque usando o que já foi pago.", 350m,
                "Ver em Entradas e saídas", "recepcao/caixa?dia=2026-11-12"),
            new(RegraDoRadar.SaiuSemPagar, "Bia Deve Exemplo", "Foi atendido e a conta tem R$ 350,00 a receber.", 350m, "Receber na Recepção do dia", "recepcao?dia=2026-11-12"),
        ], new ProvaDoRadar(26, 26, 5000m, 189.5m, 4810.5m, 4810.5m)));

        t.FindAll("[data-resumo-do-radar] p").Select(p => p.TextContent).Should().HaveCount(4).And.Contain("2 coisas pedem atenção.");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Atendidos", "Faturado", "Recebido");
        var linhas = t.FindAll("[data-achado]");
        linhas.Select(l => l.GetAttribute("data-achado")).Should().Equal("RecebidoSemAtendimento", "SaiuSemPagar");
        linhas[0].TextContent.Should().Contain("Recebido de quem não foi atendido").And.Contain("Caio Faltou Exemplo").And.Contain("Faltou e ficou com R$ 350,00 recebido.");
        linhas[0].QuerySelector("[data-acao=acertar]")!.GetAttribute("href").Should().Be("recepcao/caixa?dia=2026-11-12");
        t.FindAll("[data-tudo-batendo], [data-conta-nao-fecha]").Should().BeEmpty("com pendência, a tela não diz que está tudo batendo; as contas fecham");
        t.FindAll("[data-conta]").Select(c => c.GetAttribute("data-bate")).Should().Equal("sim", "sim", "sim");
        t.Markup.Should().NotContain("RecebidoSemAtendimento</").And.NotContain("radar-do-dia</", "nenhuma chave técnica como texto");
    }

    [Fact]
    public void Sem_pendencia_e_com_as_contas_fechadas_diz_que_esta_tudo_batendo_com_os_tres_numeros()
    {
        var t = Abrir(Radar([], new ProvaDoRadar(26, 26, 5000m, 189.5m, 4810.5m, 4810.5m)));
        t.Find("[data-tudo-batendo]").TextContent.Should().Contain("Está tudo batendo");
        t.FindAll("[data-achados]").Should().BeEmpty();
        t.Find("[data-conta=atendidos]").TextContent.Should().Contain("Atendidos que pagam na clínica: 26. Com conta ou recebimento: 26.");
        t.Find("[data-conta=recebido]").TextContent.Replace('\u00a0', ' ').Should().Contain("Recebido R$ 4.810,50 = entradas R$ 5.000,00 − devoluções R$ 189,50.");
        t.Find("[data-conta=formas]").TextContent.Replace('\u00a0', ' ').Should().Contain("R$ 4.810,50");
    }

    [Fact]
    public void Sem_pendencia_mas_com_uma_conta_que_nao_fecha_nao_diz_que_esta_tudo_batendo()
    {
        var t = Abrir(Radar([], new ProvaDoRadar(26, 25, 5000m, 189.5m, 4810.5m, 4810.5m)));
        t.FindAll("[data-tudo-batendo]").Should().BeEmpty();
        t.Find("[data-conta-nao-fecha]").TextContent.Should().Contain("Uma conta do dia não fecha. Veja qual abaixo.");
        t.Find("[data-conta=atendidos]").GetAttribute("data-bate").Should().Be("nao");
        t.Find("[data-conta=atendidos]").TextContent.Should().Contain("Não bate");
    }

    [Fact]
    public void Na_previa_o_Radar_abre_com_o_resumo_e_a_porta_de_Entradas_e_saidas_tem_a_visao()
    {
        var t = Abrir();
        t.FindAll("[data-resumo-do-radar] p").Should().HaveCount(4);
        t.Find("[data-porta=entradas-e-saidas]").TextContent.Should().Contain("Radar do dia").And.Contain("Entradas e saídas");

        var es = RenderComponent<EntradasESaidas>();
        Esperar(es, () => es.FindAll("[data-numero]").Count == 3);
        es.Find("[data-porta=entradas-e-saidas]").TextContent.Should().Contain("Radar do dia");
    }

    [Fact]
    public void A_porta_sem_o_Radar_fica_com_uma_visao_so_e_o_menu_acende_nas_duas()
    {
        PortasDoFinanceiro.EntradasESaidasCom(radarLigado: false).Visoes.Select(v => v.Endereco).Should().Equal("recepcao/caixa");
        PortasDoFinanceiro.EntradasESaidasCom(radarLigado: true).Visoes.Select(v => v.Endereco).Should().Equal("recepcao/caixa", "radar-do-dia");
        var item = MenuDoSistema.Todos.Single(i => i.Href == "recepcao/caixa");
        item.Rotulo.Should().Be("Entradas e saídas");
        item.Enderecos.Should().Contain("radar-do-dia");
        RotasDosRecursos.ChaveDa("radar-do-dia").Should().Be(CDML.Dominio.Recursos.RecursosDoFinanceiro.RadarDoDia);
        var desligado = new HashSet<string>(StringComparer.Ordinal) { CDML.Dominio.Recursos.RecursosDoFinanceiro.RadarDoDia };
        RotasDosRecursos.SemDesligados(MenuDoSistema.Grupos, desligado).SelectMany(g => g.Itens).Single(i => i.Rotulo == "Entradas e saídas").Href.Should().Be("recepcao/caixa");
        RotasDosRecursos.Abre("radar-do-dia", desligado).Should().BeFalse("a rota direta mostra \"Recurso desligado\"");
    }
}
