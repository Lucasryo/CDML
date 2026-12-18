using Bunit;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v95 (dono, 29/11/2026: "quero PROFISSIONAL e o tipo de atendimento é o que selecionar, sem isso de especialidade"; "ele TEM que
/// aparecer para todos os tipos"; "Retira isso de retorno grátis também!"). O defeito que ele mostrou: com o profissional escolhido, a
/// busca do tipo dizia "Nada com…" porque a lista filtrava pela especialidade dele. Prévia (quinta, 12/11/2026, 10:00), fictícios: a
/// Dra. Lívia Moraes tem "Clínica geral" guardada por baixo, e a "Infiltração" é um tipo guardado com "Dermatologia".
/// </summary>
public class AgendarSemEspecialidadeTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";

    [Fact]
    public async Task Com_o_profissional_escolhido_o_tipo_mostra_todos_e_a_busca_acha_o_de_outra_especialidade()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        var ativos = (await Services.GetRequiredService<IMarcacaoNaTela>().TiposAsync()).Where(x => x.Ativo).ToList();
        ativos.Should().Contain(x => x.Nome == "Infiltração", "a prévia tem o tipo guardado com outra especialidade");

        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-tipo").Count == 1);
        t.Markup.Should().NotContain("especialidade", "o guia não fala em especialidade");
        t.FindAll("#fa-retorno").Should().BeEmpty("o retorno é um tipo comum: o \"Consulta ou retorno\" saiu");

        NaFila(t, () => t.Find("#fa-tipo").Click());
        Esperar(t, () => t.FindAll("[id^=fa-tipo-op-]").Count > 0);
        t.FindAll("[id^=fa-tipo-op-]").Should().HaveCount(ativos.Count, "o profissional escolhido mostra TODOS os tipos ativos");
        NaFila(t, () => t.Find("[data-escolha-popout=fa-tipo] [data-escolha-busca]").Input("infilt"));
        Esperar(t, () => t.FindAll("[id^=fa-tipo-op-]").Count == 1);
        t.FindAll("[data-escolha-nada]").Should().BeEmpty("nunca mais \"Nada com…\" quando o tipo existe");
        t.Find("[id^=fa-tipo-op-]").TextContent.Should().Contain("Infiltração");

        // O "Com quem" é só profissional (e "Qualquer profissional"): nenhuma especialidade para escolher.
        NaFila(t, () => t.Find("#fa-tipo").Click());
        Esperar(t, () => t.FindAll("[id^=fa-tipo-op-]").Count == 0);
        NaFila(t, () => t.Find("#fa-com").Click());
        Esperar(t, () => t.FindAll("[id^=fa-com-op-]").Count > 0);
        t.FindAll("[id^=fa-com-op-]").Select(o => o.GetAttribute("data-opcao")).Should().OnlyContain(v => v == "qualquer" || v!.StartsWith("p:"));
    }

    [Fact]
    public async Task Agendar_o_retorno_escolhe_o_tipo_Retorno_e_cobra_o_preco_dele_sem_aviso_de_gratis()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        var retorno = (await Services.GetRequiredService<IMarcacaoNaTela>().TiposAsync()).First(x => x.Ativo && x.Natureza == TipoDeAgendamento.Retorno);
        var amanha = new DateOnly(2026, 11, 13);
        var livre = (await Services.GetRequiredService<IMarcacaoNaTela>().LivresDoDiaAsync(livia.ProfissionalId, amanha)).Horarios[0];

        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&retorno=1&dia={amanha:yyyy-MM-dd}&hora={livre:HH\\:mm}");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-tipo").Count == 1);
        t.Find("#fa-tipo").GetAttribute("data-valor").Should().Be(retorno.TipoId.ToString(), "quem vem de Retornos chega com o tipo Retorno");
        t.Markup.Should().NotContain("grátis").And.NotContain("data-retorno-gratis");

        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='3']").Count == 1);
        t.FindAll("[data-nada-a-cobrar]").Should().BeEmpty();
        t.Markup.Should().NotContain("grátis");
    }

    [Fact]
    public async Task Sem_historico_o_tipo_nao_vem_sozinho_e_a_tela_diz_no_campo_e_no_botao_o_que_falta()
    {
        // CI v95 (robô LivresPeloHorarioDaClinica): o Psic. Rafael não tem horário marcado, então nada é sugerido (nunca um palpite). A tela
        // diz o que falta no campo do tipo e no botão; escolhido o tipo, o "Próximo" libera.
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var rafael = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Psic. Rafael Queiroz");
        rafael.TipoMaisUsado.Should().BeNull("a prévia não tem horário dele");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={rafael.ProfissionalId}");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-tipo[data-tipo-escolhido=nao]").Count == 1);
        Esperar(t, () => t.FindAll($"{Fluxo} [data-resumo-do-fluxo]").Count == 1 && t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Contains("Rafael", StringComparison.Ordinal));
        t.Find($"{Fluxo}").TextContent.Should().Contain("Escolha o que vai ser feito: a duração e o preço vêm do tipo.", "o campo diz o que falta");
        Esperar(t, () => t.FindAll("[data-motivo-do-botao]").Any(m => m.TextContent.Contains("Escolha o tipo de atendimento.", StringComparison.Ordinal)));
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeTrue();
        t.FindAll($"{Fluxo} [data-valor-do-fluxo]").Should().BeEmpty("v122 (B6): sem o tipo não há preço a mostrar, o valor vem dele");

        EscolherNoChip(t, "fa-tipo", "Consulta");
        Esperar(t, () => t.FindAll("#fa-tipo[data-tipo-escolhido=sim]").Count == 1);
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());
        t.Find($"{Fluxo}").TextContent.Should().NotContain("Escolha o que vai ser feito");
    }
}
