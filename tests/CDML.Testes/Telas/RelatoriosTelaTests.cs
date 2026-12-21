using Bunit;
using CDML.Aplicacao.Analise.Relatorios;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Analise.Relatorios;

namespace CDML.Testes.Telas;

/// <summary>A central de relatórios sobre a prévia (motor de verdade sobre os dados fictícios): cada relatório abre com números ou tabela e as saídas CSV e PDF.</summary>
public class RelatoriosTelaTests : ContextoDasTelas
{
    [Fact]
    public void Cada_relatorio_abre_pelo_seletor_com_numeros_ou_tabela_e_as_saidas_csv_e_pdf()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-relatorio]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        t.Find("h1").TextContent.Should().Be("Relatórios");
        t.FindAll("[data-acao=pdf]").Should().ContainSingle();
        t.FindAll("[data-acao=csv]").Should().ContainSingle();
        t.Find("[data-acao=csv]").TextContent.Should().Contain("Baixar planilha", "o botão diz o que sai");
        t.Find("[data-acao=pdf]").TextContent.Should().Contain("Imprimir em A4");

        foreach (var tipo in Enum.GetValues<TipoDeRelatorio>())
        {
            if (t.FindAll($"#aba-{tipo}").Count == 0) continue;
            NaFila(t, () => t.Find($"#aba-{tipo}").Click());
            Esperar(t, () => t.FindAll($"[data-relatorio={tipo}]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
            (t.FindAll("[data-relatorio-numero]").Count + t.FindAll("[data-relatorio-tabela]").Count).Should().BeGreaterThan(0, $"o relatório {tipo} nunca abre vazio de tudo");
        }
    }

    [Fact]
    public void A_pilula_Relatorios_e_RDO_abre_no_RDO_do_mes()
    {
        // v123 (R3-8): sem tipo no endereço (a pílula da Gestão), abre no RDO e no mês corrente, do dia 1 ao último.
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll($"[data-relatorio={TipoDeRelatorio.Rdo}]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        t.Find($"#aba-{TipoDeRelatorio.Rdo}").GetAttribute("aria-selected").Should().Be("true");
        t.Find("#rel-rdo-periodo-mes").GetAttribute("aria-checked").Should().Be("true", "o RDO aberto pela Gestão começa no mês");
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        t.Find("#rel-rdo-mes option[selected]").GetAttribute("value").Should().Be(hoje.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture));

        // Prova negativa: trocar para o RDO pelo seletor, vindo de outro relatório, continua abrindo no dia de hoje.
        NaFila(t, () => t.Find($"#aba-{TipoDeRelatorio.Atendimentos}").Click());
        Esperar(t, () => t.FindAll($"[data-relatorio={TipoDeRelatorio.Atendimentos}]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        NaFila(t, () => t.Find($"#aba-{TipoDeRelatorio.Rdo}").Click());
        Esperar(t, () => t.FindAll($"[data-relatorio={TipoDeRelatorio.Rdo}]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        t.Find("#rel-rdo-periodo-dia").GetAttribute("aria-checked").Should().Be("true");
    }

    [Fact]
    public void Periodo_invertido_marca_o_campo_e_desabilita_as_saidas()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-relatorio]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        // O RDO do mês não tem De e Até: o período invertido se prova num relatório de intervalo.
        NaFila(t, () => t.Find($"#aba-{TipoDeRelatorio.Atendimentos}").Click());
        Esperar(t, () => t.FindAll($"[data-relatorio={TipoDeRelatorio.Atendimentos}]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        NaFila(t, () => t.Find("#rel-ate").Change("01/01/2026"));
        Esperar(t, () => t.FindAll("#rel-ate-erro").Count == 1);
        t.Find("#rel-ate-erro").TextContent.Should().Contain("antes da inicial");
        t.Find("[data-acao=csv]").Travado().Should().BeTrue();
        t.Find("[data-acao=pdf]").Travado().Should().BeTrue();
    }
    [Fact]
    public void Receita_prevista_abre_nos_proximos_30_dias_troca_o_horizonte_e_mostra_as_tres_tabelas()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-relatorio]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        NaFila(t, () => t.Find($"#aba-{TipoDeRelatorio.ReceitaPrevista}").Click());
        Esperar(t, () => t.FindAll($"[data-relatorio={TipoDeRelatorio.ReceitaPrevista}]").Count == 1 && t.FindAll("[data-estado=carregando]").Count == 0);
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        t.Find("#rel-de").GetAttribute("value").Should().Be(hoje.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
        t.Find("#rel-horizonte-30").GetAttribute("aria-checked").Should().Be("true", "abre nos próximos 30 dias");
        NaFila(t, () => t.Find("#rel-horizonte-7").Click());
        Esperar(t, () => t.Find("#rel-ate").GetAttribute("value") == hoje.AddDays(6).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
        var tabelas = t.FindAll("[data-relatorio-tabela]").Select(x => x.TextContent).ToList();
        tabelas.Should().Contain(x => x.Contains("Por profissional", StringComparison.Ordinal));
        tabelas.Should().Contain(x => x.Contains("Por tipo de atendimento", StringComparison.Ordinal));
        tabelas.Should().Contain(x => x.Contains("Por quem paga", StringComparison.Ordinal));
    }
}
