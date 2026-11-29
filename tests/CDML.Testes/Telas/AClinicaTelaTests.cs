using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Configuracao.AClinica;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v93 (adendo A do dono: "tudo perto um do outro"): a porta Configuração › A clínica junta os dados e o timbre (que saíram de
/// Integrações), o horário e os feriados com os bloqueios futuros, e o cadastro das salas (que saiu de Salas e painel). Sobre a
/// prévia (o motor de verdade), quinta, 12/11/2026, 10:00; dados fictícios.
/// </summary>
public class AClinicaTelaTests : ContextoDasTelas
{
    [Fact]
    public void Dados_e_timbre_a_previa_acompanha_o_que_se_digita_e_o_CNPJ_incompleto_e_recusado_no_campo()
    {
        var t = RenderComponent<DadosETimbre>();
        Esperar(t, () => t.FindAll("#cl-nome").Count == 1);
        t.FindAll("[data-porta] a, [data-porta] [role=tab]").Select(a => a.TextContent.Trim()).Should().Contain(["Dados e timbre", "Horário e feriados", "Salas"]);

        NaFila(t, () => t.Find("#cl-nome").Input("Clínica Exemplo do Timbre"));
        NaFila(t, () => t.Find("#cl-endereco").Input("Rua Inventada, 100"));
        Esperar(t, () => t.Find("[data-previa-do-timbre] [data-timbre-clinica]").TextContent.Contains("Clínica Exemplo do Timbre", StringComparison.Ordinal));
        t.Find("[data-previa-do-timbre] [data-timbre-clinica]").TextContent.Should().Contain("Rua Inventada, 100", "a prévia é o cabeçalho da folha, ao vivo");

        // Prova do contrário: o CNPJ incompleto é recusado junto do campo, e nada é gravado.
        NaFila(t, () => t.Find("#cl-cnpj").Input("12.345"));
        NaFila(t, () => t.Find("[data-acao=salvar-clinica]").Click());
        Esperar(t, () => t.FindAll("#cl-cnpj-erro").Count == 1);
        t.Find("#cl-cnpj-erro").TextContent.Should().Contain("14 números");
    }

    [Fact]
    public async Task Horario_e_feriados_lado_a_lado_o_feriado_novo_entra_e_os_bloqueios_futuros_aparecem_so_para_ver()
    {
        var t = RenderComponent<HorarioEFeriados>();
        Esperar(t, () => t.FindAll("[data-dia-da-semana]").Count == 7 && t.FindAll("[data-feriados] tr[data-linha]").Count > 0);
        t.Find("[data-dia-da-semana=Monday]").TextContent.Should().Be("07:00 às 19:00");
        t.Find("[data-dia-da-semana=Sunday]").TextContent.Should().Be("Fechada");
        // QA do Design: sem cartão dentro de cartão (cada parte é título, frase e tabela) e feriados da prévia sem "(exemplo)".
        t.FindAll("[data-horario-da-clinica].cartao, [data-feriados].cartao, [data-bloqueios-futuros].cartao, .cartao .cartao").Should().BeEmpty();
        t.Find("[data-feriados]").TextContent.Should().NotContain("(exemplo)").And.Contain("Padroeira da cidade").And.Contain("Data magna do estado");

        NaFila(t, () => t.Find("[data-acao=novo-feriado]").Click());
        Esperar(t, () => t.FindAll("#fer-nome").Count == 1);
        NaFila(t, () => t.Find("#fer-data").Change("20/01/2027"));
        NaFila(t, () => t.Find("#fer-nome").Input("Padroeiro inventado"));
        NaFila(t, () => t.Find("[data-acao=adicionar-feriado]").Click());
        Esperar(t, () => t.Find("[data-feriados]").TextContent.Contains("Padroeiro inventado", StringComparison.Ordinal));

        // Um bloqueio de verdade (pelo motor) aparece na lista de baixo, que só mostra; bloquear é pelo guia da Agenda.
        var agenda = Services.GetRequiredService<IAgendaNaTela>();
        var livia = (await agenda.ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        var r = await agenda.BloquearAsync(new CDML.Aplicacao.Recepcao.DadosDoBloqueio(livia.ProfissionalId, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 11), null, null, "Congresso inventado"));
        r.Ok.Should().BeTrue(r.Mensagem);
        var depois = RenderComponent<HorarioEFeriados>();
        Esperar(depois, () => depois.FindAll("[data-bloqueios-futuros] tr[data-linha]").Count > 0);
        var linha = depois.FindAll("[data-bloqueios-futuros] tr[data-linha]").Single(l => l.TextContent.Contains("Congresso inventado", StringComparison.Ordinal));
        linha.TextContent.Should().Contain("07/12/2026 a 11/12/2026").And.Contain("Dra. Lívia Moraes");
        depois.Find("[data-acao=bloquear-horario]").GetAttribute("href").Should().Be("recepcao/agenda?acao=bloquear");
        depois.FindAll("[data-bloqueios-futuros] button[data-acao=remover-bloqueio]").Should().BeEmpty("a lista só mostra");
    }

    [Fact]
    public void Bloquear_horario_abre_o_guia_de_bloqueio_na_Agenda()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao/agenda?acao=bloquear");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio]").Count == 1);
    }

    [Fact]
    public void Salas_o_cadastro_mora_em_A_clinica_e_Salas_e_painel_fica_com_a_sala_padrao_e_os_limites()
    {
        var t = RenderComponent<CadastroDasSalas>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        var antes = t.FindAll("tr[data-linha]").Count;
        NaFila(t, () => t.Find("[data-acao=nova-sala]").Click());
        Esperar(t, () => t.FindAll("#ns-nome").Count == 1);
        NaFila(t, () => t.Find("#ns-nome").Input("Consultório Inventado"));
        NaFila(t, () => t.Find("[data-acao=criar-sala]").Click());
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == antes + 1);
        t.Markup.Should().Contain("Consultório Inventado");

        var painel = RenderComponent<SalasEPainel>();
        Esperar(painel, () => painel.FindAll("tr[data-linha]").Count > 0);
        painel.FindAll("[data-acao=nova-sala], [data-acao=criar-sala]").Should().BeEmpty("o cadastro das salas saiu daqui");
        painel.Find("[data-acao=cadastro-das-salas]").GetAttribute("href").Should().Be("configuracao/a-clinica/salas");
        painel.Find("[data-acao=limites]").Should().NotBeNull("os limites da fila ficam na recepção");
    }
}
