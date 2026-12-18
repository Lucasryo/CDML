using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Financeiro.Repasses;

namespace CDML.Testes.Telas;

/// <summary>
/// v121 (dono, 17/12/2026): "Imprimir demonstrativo" do dia e do mês, na MESMA folha A4 (DemonstrativoDoRepasse). O dia aberto diz
/// "Prévia" e leva a correção com o motivo; o dia fechado diz quem fechou e quando; o mês tem o botão na linha do profissional e
/// soma o fechado por dia uma vez só. Sobre o IRepassesDoDia falso e a prévia (hoje é 12/11/2026), dados inventados.
/// </summary>
public class DemonstrativoDoDiaTelaTests : ContextoDasTelas
{
    private readonly RepassesDoDiaFalso _dia = new(new RelogioParado());

    private IRenderedComponent<Tela> AbrirNoDia(string nome)
    {
        Services.AddSingleton<IRepassesDoDia>(_dia);
        Services.AddSingleton<IRepasses>(sp => _dia.Sobre(ActivatorUtilities.CreateInstance<RepassesDaPrevia>(sp)));
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-visao-dia='2026-11-12']").Count == 1 && t.FindAll("[data-profissionais-do-dia]").Count > 0);
        NaFila(t, () => t.Find($"[data-profissional-do-dia='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-do-dia] [data-regra]").Count == 1);
        return t;
    }

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent.Replace(' ', ' '), @"\s+", " ").Trim();

    private static AngleSharp.Dom.IElement ImprimirODia(IRenderedComponent<Tela> t)
    {
        t.Find("[data-acao=abrir-demonstrativo-do-dia]").ClassList.Should().NotContain("botao--principal", "imprimir é ação secundária");
        NaFila(t, () => t.Find("[data-acao=abrir-demonstrativo-do-dia]").Click());
        Esperar(t, () => t.FindAll("[data-demonstrativo]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle("a folha abre no lugar do repasse do dia, nunca pop-out sobre pop-out");
        t.FindAll("[data-flutuante=repasse-do-dia] [data-acao=abrir-demonstrativo-do-dia]").Should().BeEmpty("com a folha aberta, o rodapé do dia some");
        return t.Find("[data-demonstrativo]");
    }

    [Fact]
    public void Dia_aberto_imprime_a_previa_com_a_correcao_e_o_motivo()
    {
        var t = AbrirNoDia("Dra. Ana Lima");
        NaFila(t, () => t.FindAll("[data-acao=corrigir-valor]")[0].Click());
        Esperar(t, () => t.FindAll("#rd-certo").Count == 1);
        t.Find("#rd-certo").Change("60,00");
        t.Find("#rd-motivo-correcao").Input("Valor combinado com a médica");
        t.Find("[data-acao=confirmar-corrigir-valor]").Click();
        Esperar(t, () => t.FindAll("[data-correcao]").Count == 1);

        var folha = ImprimirODia(t);

        folha.GetAttribute("data-dem-de").Should().Be("dia");
        folha.ClassList.Should().Contain("declaracao", "a folha A4 padrão: sem cabeçalho do navegador, timbre no alto e página X de Y");
        folha.QuerySelector("[data-timbre]").Should().NotBeNull("o timbre da clínica vai no alto");
        Texto(folha).Should().Contain("Dia 12/11/2026");
        Texto(folha.QuerySelector("[data-dem-situacao]")!).Should().StartWith("Prévia:").And.Contain("fechamento do dia");
        var ajuste = folha.QuerySelectorAll("[data-dem-linha=Ajuste]").Should().ContainSingle().Subject;
        Texto(ajuste).Should().Contain("Correção do valor").And.Contain("Valor combinado com a médica").And.Contain("−R$ 30,00");
        folha.QuerySelectorAll("[data-dem-linha=Particular]").Should().HaveCount(2);
        Texto(folha.QuerySelector("[data-dem-ajustes]")!).Should().Be("−R$ 30,00");
        Texto(folha.QuerySelector("[data-dem-total]")!).Should().Be("R$ 150,00", "R$ 90,00 + R$ 90,00 − R$ 30,00");
        folha.QuerySelector("[data-dem-convenio]").Should().BeNull("o dia não tem convênio");
        folha.QuerySelector("[data-dem-fechados]").Should().BeNull("nada fechado neste dia ainda");
        folha.TextContent.Should().NotContain("Emitido em", "a folha não leva rodapé de dados");

        NaFila(t, () => t.Find("[data-no-lugar=demonstrativo] [data-acao=voltar-no-lugar]").Click());
        Esperar(t, () => t.FindAll("[data-demonstrativo]").Count == 0 && t.FindAll("[data-acao=abrir-demonstrativo-do-dia]").Count == 1);
    }

    [Fact]
    public void Dia_fechado_imprime_quem_fechou_e_quando()
    {
        var t = AbrirNoDia("Dr. Caio Reis");

        var folha = ImprimirODia(t);

        Texto(folha.QuerySelector("[data-dem-situacao]")!).Should().StartWith("Fechado em 12/11/2026").And.Contain("Gestora de teste");
        var fechados = folha.QuerySelector("[data-dem-fechados]")!;
        Texto(fechados).Should().Contain("Fechamento do dia").And.Contain("Gestora de teste").And.Contain("R$ 45,00");
        folha.QuerySelectorAll("[data-dem-linha=Particular]").Should().ContainSingle("a linha gravada no fechamento");
        Texto(folha.QuerySelector("[data-dem-total]")!).Should().Be("R$ 45,00");
    }

    [Fact]
    public async Task Mes_tem_o_botao_na_linha_e_a_folha_soma_o_fechado_por_dia_uma_vez()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        t.Find("#repasses-mes").Change("2026-11");
        Esperar(t, () => t.FindAll("[data-fechado-por-dia-no-mes]").Count == 1);
        var botao = t.Find("[data-linha-profissional='Dr. Rafael Moura'] [data-acao=demonstrativo-na-linha]");
        botao.GetAttribute("aria-label").Should().Be("Imprimir o demonstrativo de Dr. Rafael Moura");

        NaFila(t, () => t.Find("[data-linha-profissional='Dr. Rafael Moura'] [data-acao=demonstrativo-na-linha]").Click());
        Esperar(t, () => t.FindAll("[data-demonstrativo]").Count == 1);

        t.FindAll("[data-flutuante=repasse-do-profissional]").Should().BeEmpty("a linha abre a folha sem passar pelo detalhe");
        var folha = t.Find("[data-demonstrativo]");
        folha.GetAttribute("data-dem-de").Should().Be("mes");
        Texto(folha.QuerySelector("[data-dem-situacao]")!).Should().StartWith("Prévia:").And.Contain("R$ 360,00 já fechado por dia");
        var fechados = folha.QuerySelector("[data-dem-fechados]")!;
        Texto(fechados).Should().Contain("Fechado por dia").And.Contain("11/11/2026");
        var repasses = Services.GetRequiredService<IRepasses>();
        var rafael = (await repasses.ResumirAsync(2026, 11)).Profissionais.Single(p => p.Nome == "Dr. Rafael Moura").ProfissionalId;
        var lido = (await repasses.DetalharAsync(rafael, 2026, 11))!;
        lido.Producao.Concat(lido.FechadosNoDia.SelectMany(f => f.Producao)).Select(l => l.ChaveDeOrigem).Should().OnlyHaveUniqueItems();
        folha.QuerySelectorAll("[data-dem-particular] tbody tr").Should().HaveCount(lido.Producao.Count
            + lido.FechadosNoDia.Sum(f => f.Producao.Count), "o aberto e o fechado por dia, cada linha uma vez");
        Texto(folha.QuerySelector("[data-dem-total]")!).Should().Be(Formato.Dinheiro(lido.Total + lido.TotalFechadoNoDia).Replace('\u00a0', ' '));
    }

    [Fact]
    public async Task Mes_soma_o_fechado_por_dia_no_repasse_total_da_linha_e_do_pe()
    {
        // v122 (A25): "Repasse total" R$ 0,00 ao lado de "Fechado por dia" R$ 348,00 parecia que o mês não pagava nada.
        Services.GetRequiredService<NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        t.Find("#repasses-mes").Change("2026-11");
        Esperar(t, () => t.FindAll("[data-fechado-por-dia-no-mes]").Count == 1);

        var resumo = await Services.GetRequiredService<IRepasses>().ResumirAsync(2026, 11);
        var rafael = resumo.Profissionais.Single(p => p.Nome == "Dr. Rafael Moura");
        rafael.FechadoNoDia.Should().BePositive();
        static string SemEspaco(string x) => string.Concat(x.Where(c => !char.IsWhiteSpace(c)));
        SemEspaco(t.Find("[data-linha-profissional='Dr. Rafael Moura'] [data-repasse-total]").TextContent).Should()
            .Be(SemEspaco(Formato.Dinheiro(rafael.Valor + rafael.FechadoNoDia)), "o que falta mais o que já foi fechado por dia")
            .And.NotBe(SemEspaco(Formato.Dinheiro(rafael.Valor)));
        Texto(t.Find("[data-total-do-mes]")).Should().Be(Formato.Dinheiro(resumo.Total).Replace('\u00a0', ' '), "o pé bate com o número \"Repasse de\" do topo");
    }
}
