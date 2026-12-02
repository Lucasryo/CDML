using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v103 (dono, 02/12/2026: "calendário também na agenda igual colocamos na recepção do dia"): o título do período da Agenda é o
/// MESMO botão da Recepção do dia (Design/EscolhaDoDia), que abre o calendário com os dias fechados riscados. No Dia, o escolhido
/// vira o dia da grade; na Semana, a semana dele (o título segue "seg a dom"). As setas e o "Hoje" continuam. Sobre a prévia;
/// o relógio parado marca quinta, 12/11/2026, 10h.
/// </summary>
public class CalendarioNaAgendaTests : ContextoDasTelas
{
    private IRenderedComponent<Agenda> AbrirAgenda(string endereco)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(endereco);
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-calendario-do-dia] [data-acao=escolher-dia]").Count == 1);
        return t;
    }

    [Fact]
    public void No_dia_o_titulo_abre_o_calendario_risca_o_domingo_e_o_escolhido_vira_o_dia_da_grade()
    {
        var t = AbrirAgenda("recepcao/agenda");
        var botao = t.Find("[data-calendario-do-dia] [data-acao=escolher-dia]");
        botao.GetAttribute("aria-expanded").Should().Be("false");
        t.Find("h2[data-dia]").GetAttribute("data-dia").Should().Be("2026-11-12");
        t.FindAll("[data-acao=anterior], [data-acao=proximo]").Should().HaveCount(2, "as setas continuam");

        NaFila(t, () => botao.Click());
        Esperar(t, () => t.FindAll("#ag-dia-calendario [data-dia]").Count == 30);
        t.Find("#ag-dia-calendario [data-dia='2026-11-12']").GetAttribute("aria-pressed").Should().Be("true", "o dia da tela vem marcado");
        Esperar(t, () => t.Find("#ag-dia-calendario [data-dia='2026-11-22']").GetAttribute("data-situacao") == "sem-atendimento");

        // Esc fecha sem mudar o dia.
        NaFila(t, () => t.Find("[data-calendario-de=ag-dia]").KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("#ag-dia-calendario").Count == 0);
        t.Find("h2[data-dia]").GetAttribute("data-dia").Should().Be("2026-11-12");

        NaFila(t, () => t.Find("[data-acao=escolher-dia]").Click());
        Esperar(t, () => t.FindAll("#ag-dia-calendario [data-dia='2026-11-17']").Count == 1);
        NaFila(t, () => t.Find("#ag-dia-calendario [data-dia='2026-11-17']").Click());
        Esperar(t, () => t.Find("h2[data-dia]").GetAttribute("data-dia") == "2026-11-17");
        t.FindAll("#ag-dia-calendario").Should().BeEmpty("escolhido o dia, o calendário fecha");
        t.Find("[data-acao=escolher-dia]").TextContent.Should().Contain("17/11/2026");
        t.FindAll("[data-acao=hoje]").Should().ContainSingle("fora de hoje, o \"Hoje\" volta");
    }

    [Fact]
    public void Na_semana_o_dia_escolhido_leva_a_semana_dele_e_o_titulo_segue_de_segunda_a_domingo()
    {
        var t = AbrirAgenda("recepcao/agenda?visao=semana");
        t.Find("[data-acao=escolher-dia]").TextContent.Should().Contain("seg, 09/11 a dom, 15/11");

        NaFila(t, () => t.Find("[data-acao=escolher-dia]").Click());
        Esperar(t, () => t.FindAll("#ag-dia-calendario [data-dia='2026-11-25']").Count == 1);
        NaFila(t, () => t.Find("#ag-dia-calendario [data-dia='2026-11-25']").Click());
        Esperar(t, () => t.Find("[data-acao=escolher-dia]").TextContent.Contains("seg, 23/11 a dom, 29/11", StringComparison.Ordinal));
        t.Find("h2[data-dia]").GetAttribute("data-dia").Should().Be("2026-11-25");
    }
}
