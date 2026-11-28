using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// CI v91 (robô LivresPeloHorarioDaClinica): o livre clicado na semana chega escolhido no guia de agendar, com a profissional, o dia
/// e a hora, como horário normal. O livre que combina com a lista de espera abre "Vaga de …"; o "Agendar outro paciente" dali leva
/// ao mesmo guia. Prévia (quinta, 12/11/2026, 10:00), dados fictícios.
/// </summary>
public class LivreDaSemanaChegaNoGuiaTelaTests : ContextoDasTelas
{
    [Fact]
    public async Task O_livre_clicado_na_semana_chega_escolhido_no_guia()
    {
        var rafael = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Psic. Rafael Queiroz");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?visao=semana&profissional={rafael.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda[data-grade=semana] button.livre[data-livre]").Count > 3);

        var alvo = t.FindAll(".grade-agenda[data-grade=semana] button.livre[data-livre]")[3];
        var hora = alvo.GetAttribute("data-livre")!;
        var comEspera = alvo.HasAttribute("data-espera");
        NaFila(t, () => alvo.Click());
        if (comEspera)
        {
            Esperar(t, () => t.FindAll("[data-acao=agendar-outro]").Count > 0);
            NaFila(t, () => t.FindAll("[data-acao=agendar-outro]")[0].Click());
        }

        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").Count == 1
            && t.Find("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").TextContent.Contains(hora, StringComparison.Ordinal));
        var resumo = t.Find("[data-fluxo=paciente-agendar] [data-resumo-do-fluxo]").TextContent;
        resumo.Should().Contain("Rafael Queiroz").And.Contain(hora, "a hora clicada chega escolhida");
        t.FindAll("[data-aviso-do-dia]").Should().BeEmpty("o livre da semana cabe com o tipo que o guia escolhe");
    }
}
