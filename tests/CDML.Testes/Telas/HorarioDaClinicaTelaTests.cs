using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Configuracao.AClinica;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v91 (dono, a pedido da cliente): a grade dos profissionais saiu de vez. No lugar de Agenda › "Grade dos profissionais" fica o
/// "Horário da clínica": os dias, abre e fecha e a duração padrão, que valem para todos. Sobre a prévia (o motor de verdade).
/// A prévia é quinta, 12/11/2026, 10:00. v93 (adendo A): o horário mora em Configuração › A clínica › Horário e feriados; a Agenda
/// leva para lá.
/// </summary>
public class HorarioDaClinicaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<HorarioEFeriados> AbrirPeloMenu()
    {
        var t = RenderComponent<HorarioEFeriados>();
        Esperar(t, () => t.FindAll("[data-acao=editar-horario]").Count == 1 && t.FindAll("[data-dia-da-semana]").Count == 7);
        NaFila(t, () => t.Find("[data-acao=editar-horario]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=horario-da-clinica] #hc-abre").Count == 1);
        return t;
    }

    [Fact]
    public void Na_Agenda_o_Horario_da_clinica_leva_para_A_clinica_e_o_endereco_antigo_tambem()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-menu-da-linha=configurar]").Count == 1);
        NaFila(t, () => t.Find("[data-menu-da-linha=configurar]").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu=horario-da-clinica]").Count == 1);
        t.FindAll("[data-item-do-menu=grade]").Should().BeEmpty("a \"Grade dos profissionais\" saiu");
        NaFila(t, () => t.Find("[data-item-do-menu=horario-da-clinica]").Click());
        t.WaitForAssertion(() => nav.Uri.Should().EndWith("/configuracao/a-clinica/horario"), TimeSpan.FromSeconds(5));

        nav.NavigateTo("recepcao/agenda?acao=horario-da-clinica");
        var antiga = RenderComponent<Agenda>();
        antiga.WaitForAssertion(() => nav.Uri.Should().EndWith("/configuracao/a-clinica/horario"), TimeSpan.FromSeconds(5));
        antiga.FindAll("[data-flutuante=horario-da-clinica]").Should().BeEmpty("o pop-out saiu da Agenda");
    }

    [Fact]
    public async Task O_horario_da_clinica_vem_com_o_padrao_e_salvar_muda_os_livres_de_todos()
    {
        var t = AbrirPeloMenu();
        t.Find("#hc-abre").GetAttribute("value").Should().Be("07:00");
        t.Find("#hc-fecha").GetAttribute("value").Should().Be("19:00");
        t.Find("#hc-duracao").GetAttribute("value").Should().Be("30");
        t.FindAll("[data-dia-da-clinica]").Where(c => c.HasAttribute("checked")).Should().HaveCount(6, "de segunda a sábado");
        t.FindAll("[data-turnos], [data-dia-da-grade]").Should().BeEmpty("nada da grade antiga");

        NaFila(t, () => t.Find("#hc-abre").Input("08:00"));
        NaFila(t, () => t.Find("#hc-fecha").Input("12:00"));
        NaFila(t, () => t.Find("#hc-duracao").Input("20"));
        NaFila(t, () => t.Find("[data-dia-da-clinica=Saturday]").Change(false));
        NaFila(t, () => t.Find("[data-acao=salvar-horario-da-clinica]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=horario-da-clinica]").Count == 0);
        Esperar(t, () => t.Find("[data-dia-da-semana=Monday]").TextContent.Contains("08:00 às 12:00", StringComparison.Ordinal));
        t.Find("[data-dia-da-semana=Saturday]").TextContent.Should().Be("Fechada", "a tabela da aba mostra o que foi gravado");
        t.Find("[data-duracao-padrao]").TextContent.Should().Contain("20 min");

        var agenda = Services.GetRequiredService<IAgendaNaTela>();
        var marcacao = Services.GetRequiredService<IMarcacaoNaTela>();
        foreach (var p in (await agenda.ProfissionaisAsync()).Take(3))
        {
            var livres = await marcacao.LivresDoDiaAsync(p.ProfissionalId, new DateOnly(2026, 11, 16));
            livres.Horarios.Should().NotBeEmpty().And.OnlyContain(h => h >= new TimeOnly(8, 0) && h < new TimeOnly(12, 0), $"{p.Nome} segue o horário da clínica");
            livres.Horarios.Should().NotContain(h => h.Minute % 20 != 0, "o passo é a duração padrão nova (20 min)");
            (await marcacao.LivresDoDiaAsync(p.ProfissionalId, new DateOnly(2026, 11, 21))).Horarios.Should().BeEmpty("sábado fechado");
        }
    }

    [Fact]
    public async Task Prova_negativa_fechar_antes_de_abrir_recusa_no_campo_e_nada_muda()
    {
        var t = AbrirPeloMenu();
        NaFila(t, () => t.Find("#hc-abre").Input("18:00"));
        NaFila(t, () => t.Find("#hc-fecha").Input("08:00"));
        NaFila(t, () => t.Find("[data-acao=salvar-horario-da-clinica]").Click());
        Esperar(t, () => t.FindAll("#hc-fecha-erro").Count == 1);
        t.Find("#hc-fecha-erro").TextContent.Should().Contain("fecha depois de abrir");
        t.FindAll("[data-flutuante=horario-da-clinica]").Should().ContainSingle("a recusa não fecha o pop-out");
        var h = await Services.GetRequiredService<IFilaNaTela>().HorarioDaClinicaAsync();
        (h.Abre, h.Fecha).Should().Be((new TimeOnly(7, 0), new TimeOnly(19, 0)), "nada gravado");
    }
}
