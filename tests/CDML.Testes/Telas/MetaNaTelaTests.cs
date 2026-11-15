using Bunit;
using CDML.Aplicacao.Analise;
using CDML.Dominio.Analise;
using CDML.Web.Previa;
using CDML.Web.Telas.Analise;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A meta de receita nas telas, sobre a prévia (hoje: 12/11/2026, quinta). Com meta: cartão, pop-out, aba e o formulário
/// com o erro junto do campo. Sem meta: "Sem meta", nenhum percentual, e o aviso na fila do Início.
/// </summary>
public class MetaNaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Indicadores> Abrir()
    {
        var t = RenderComponent<Indicadores>();
        Esperar(t, () => t.FindAll(".indicador__rotulo").Count > 0 && t.FindAll("[data-estado=carregando]").Count == 0);
        return t;
    }

    private void SemMeta() =>
        Services.AddSingleton(new MetasDaPrevia(new RelogioParado(), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [MetasDaPrevia.ChaveSemMeta] = "true" }).Build()));

    [Fact]
    public void Com_meta_o_cartao_mostra_o_percentual_e_o_pop_out_o_que_falta_e_o_ritmo()
    {
        var t = Abrir();
        var percentual = int.Parse(t.Find("[data-meta-percentual] [data-conta]").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        t.Find("button[data-indicador-abre=meta]").TextContent.Should().Contain("de R$").And.Contain("10.500,00").And.MatchRegex("faltam \\d+ dias úteis");
        t.FindAll("[data-sem-meta]").Should().BeEmpty();

        NaFila(t, () => t.Find("button[data-indicador-abre=meta]").Click());
        t.Find("[data-meta-dados]").TextContent.Should().Contain("Meta do mês").And.Contain("Falta").And.Contain("Dias úteis que faltam").And.Contain("Ritmo por dia útil");
        t.Find("[data-meta-quem]").TextContent.Should().StartWith("Informada por Renata Gerente");
        t.Find("[data-acao=definir-meta]").TextContent.Should().Be("Alterar meta");
        percentual.Should().BeInRange(0, 1000);
    }

    [Fact]
    public void A_aba_receita_e_meta_traz_as_semanas_inteiras_do_mes_com_a_corrente_marcada()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#aba-meta").Click());
        var linhas = t.FindAll("[data-fatia-da-meta]");
        linhas.Select(l => l.QuerySelector("td")!.TextContent[..13]).Should().Equal("26/10 a 01/11", "02/11 a 08/11", "09/11 a 15/11", "16/11 a 22/11", "23/11 a 29/11", "30/11 a 06/12");
        linhas[2].GetAttribute("data-corrente").Should().Be("sim");
        linhas[3].QuerySelector("[data-fatia-percentual]")!.TextContent.Should().Be("–", "semana que não começou não tem resultado");
        t.Find("[data-receita-e-meta] svg").GetAttribute("aria-label").Should().Contain("tabela abaixo");
        t.Find("[data-acao=definir-meta-aba]").TextContent.Should().Be("Meta desta semana", "a aba do mês é por semana: a porta dela é a meta semanal");
    }

    [Fact]
    public void Alterar_sem_motivo_mostra_o_erro_junto_do_campo_e_com_motivo_salva()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("button[data-indicador-abre=meta]").Click());
        NaFila(t, () => t.Find("[data-acao=definir-meta]").Click());
        Esperar(t, () => t.FindAll("#meta-valor").Count == 1);
        t.Find("#meta-valor").GetAttribute("value").Should().Be("10.500,00", "o sistema preenche o que sabe: a meta atual");
        t.FindAll("#meta-motivo").Should().ContainSingle("alteração pede o motivo");
        t.FindAll(".botao--principal").Select(b => b.TextContent.Trim()).Should().Equal("Salvar meta");

        NaFila(t, () => t.Find("#meta-valor").Change("12.000,00"));
        NaFila(t, () => t.Find("[data-acao=salvar-meta]").Click());
        Esperar(t, () => t.Markup.Contains("Diga por que a meta mudou", StringComparison.Ordinal));
        t.Find("#meta-motivo").GetAttribute("aria-invalid").Should().Be("true");

        NaFila(t, () => t.Find("#meta-motivo").Input("Agenda maior depois do feriado"));
        NaFila(t, () => t.Find("[data-acao=salvar-meta]").Click());
        Esperar(t, () => t.FindAll("#meta-valor").Count == 0);
        Esperar(t, () => t.Find("button[data-indicador-abre=meta]").TextContent.Contains("12.000,00", StringComparison.Ordinal));
        var meta = Services.GetRequiredService<MetasDaPrevia>().DoPeriodo(TipoDeMeta.Mensal, new DateOnly(2026, 11, 12));
        meta.Historico.Select(h => (h.De, h.Para, h.Motivo)).Should().Equal(((decimal?)10500m, 12000m, "Agenda maior depois do feriado"), ((decimal?)null, 10500m, (string?)null));
    }

    [Fact]
    public void Na_semana_o_cartao_segue_o_seletor_e_mostra_a_meta_semanal()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#aba-Semana").Click());
        Esperar(t, () => t.Find("[data-periodo]").TextContent.StartsWith("De 09/11/2026", StringComparison.Ordinal));
        t.Find("button[data-indicador-abre=meta]").TextContent.Should().Contain("4.800,00");
        NaFila(t, () => t.Find("#aba-Ano").Click());
        Esperar(t, () => t.Find("[data-periodo]").TextContent.StartsWith("De 01/01/2026", StringComparison.Ordinal));
        t.FindAll("button[data-indicador-abre=meta]").Should().BeEmpty("no ano não há meta de um período só: o cartão volta a ser Entrou");
        t.FindAll(".indicador__rotulo")[0].TextContent.Should().Be("Entrou em 2026");
    }

    [Fact]
    public void Sem_meta_nada_de_percentual_e_o_formulario_traz_a_meta_anterior_como_sugestao()
    {
        SemMeta();
        var t = Abrir();
        t.Find("[data-sem-meta]").TextContent.Should().Be("Sem meta");
        t.FindAll("[data-meta-percentual]").Should().BeEmpty();
        t.Find("button[data-indicador-abre=meta]").TextContent.Should().Contain("para este mês · entrou");

        NaFila(t, () => t.Find("button[data-indicador-abre=meta]").Click());
        t.Find("[data-acao=definir-meta]").TextContent.Should().Be("Definir meta");
        NaFila(t, () => t.Find("[data-acao=definir-meta]").Click());
        Esperar(t, () => t.FindAll("#meta-valor").Count == 1);
        t.Find("#meta-valor").GetAttribute("value").Should().Be("10.200,00");
        t.Markup.Should().Contain("Sugestão: a meta de outubro");
        t.FindAll("#meta-motivo").Should().BeEmpty("a primeira definição não pede motivo");

        NaFila(t, () => t.Find("#meta-valor").Change("0"));
        NaFila(t, () => t.Find("[data-acao=salvar-meta]").Click());
        Esperar(t, () => t.Markup.Contains("Informe a meta em reais, maior que zero.", StringComparison.Ordinal));
        t.Find("#meta-valor").GetAttribute("aria-invalid").Should().Be("true");
    }

    [Fact]
    public void Sem_meta_a_fila_do_Inicio_avisa_e_leva_ao_formulario()
    {
        SemMeta();
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-fila-linha]").Count > 0);
        var avisos = tela.FindAll("[data-fila-linha]").Where(l => l.TextContent.Contains("sem meta de receita", StringComparison.Ordinal)).ToList();
        avisos.Select(l => l.QuerySelector(".forte")!.TextContent).Should().Equal("Novembro sem meta de receita", "Semana sem meta de receita");
        avisos.Select(l => l.QuerySelector("a")!.GetAttribute("href")).Should().Equal("indicadores?definir=mensal", "indicadores?definir=semanal");
        RegraDoAvisoDeMeta.Apoio(new MetaQueFalta(TipoDeMeta.Semanal, new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 15))).Should().Be("Meta semanal, de 09/11 a 15/11");
    }
}
