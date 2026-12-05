using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Testes.Telas;

/// <summary>
/// v89 (dono, 28/11/2026): toda entrada de agendar abre o guia "Paciente novo + agendar", com o que a origem sabe já preenchido (o
/// livre da grade, o endereço dos retornos e da Minha agenda) e a Recepção do dia tem "Agendar" como ação principal. Sobre a prévia
/// (quinta, 12/11/2026, 10h). Dados fictícios.
/// </summary>
public class AgendarPeloGuiaTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";
    private const string DiaEscolhido = "[data-escolha-de-horario=fa-quando] [data-dia-da-faixa][aria-pressed=true]";

    /// <summary>A recepção que pode tudo, menos agendar.</summary>
    private sealed class SemAgendar : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Recepção Exemplo Sem Agendar";
        public bool Pode(string permissao) => permissao != P.Agendar;
    }

    [Fact]
    public async Task O_livre_da_grade_abre_o_guia_com_o_profissional_e_o_dia_e_o_paciente_leva_ao_passo_2()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
        t.FindAll("[data-flutuante=agendar]").Should().BeEmpty("o pop-out antigo saiu: o livre abre o guia");

        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        t.Find("#fa-com").GetAttribute("data-valor").Should().StartWith("p:", "o profissional do livre vem escolhido");
        t.Find(DiaEscolhido).GetAttribute("data-dia-da-faixa").Should().Be("2026-11-12", "e o dia do livre");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeFalse("o horário do livre já está escolhido: dá para seguir");
    }

    [Fact]
    public async Task O_endereco_dos_retornos_abre_o_guia_no_passo_2_com_paciente_profissional_e_dia()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().Contain(helena.Nome, "o paciente vem do endereço");
        t.Find("#fa-com").GetAttribute("data-valor").Should().Be($"p:{livia.ProfissionalId}");
        t.Find(DiaEscolhido).GetAttribute("data-dia-da-faixa").Should().Be("2026-11-16");
    }

    /// <summary>
    /// CI v89 ("recepção marca o retorno", 2ª falha): o prazo do retorno caiu num domingo; o guia abria com "Sem atendimento neste
    /// dia", "Sem horário livre nas próximas semanas" e o "Outro dia" vazio. Regra: abre no primeiro livre da profissional a partir
    /// do prazo, com as pílulas do dia e o aviso do porquê; nada de "próximas semanas".
    /// </summary>
    [Fact]
    public async Task O_retorno_num_dia_sem_atendimento_abre_no_proximo_livre_a_partir_do_prazo()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-15");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-escolha-de-horario=fa-quando] [data-hora-livre]").Count > 0);
        var dia = DateOnly.ParseExact(t.Find(DiaEscolhido).GetAttribute("data-dia-da-faixa")!, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        dia.Should().BeAfter(new DateOnly(2026, 11, 15), "o domingo do prazo não tem atendimento: abre no primeiro livre depois dele");
        t.Find("[data-aviso-do-dia]").TextContent.Should().Contain("15/11");
        t.Markup.Should().NotContain("Sem horário livre nas próximas semanas");
        t.Markup.Should().NotContain("Sem atendimento neste dia");
        t.Markup.Should().NotContain("@if");
    }

    [Fact]
    public async Task Prova_negativa_o_dia_sem_atendimento_vem_riscado_na_faixa_e_nao_se_escolhe()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-escolha-de-horario=fa-quando] [data-hora-livre]").Count > 0);
        // v108: a faixa de dias no lugar do "Outro dia": o domingo da semana seguinte vem riscado (desligado) e diz por quê.
        NaFila(t, () => t.Find("[data-escolha-de-horario=fa-quando] [data-acao=semana-seguinte]").Click());
        Esperar(t, () => t.FindAll("[data-escolha-de-horario=fa-quando] [data-dia-da-faixa='2026-11-22']").Count == 1);
        var domingo = t.Find("[data-escolha-de-horario=fa-quando] [data-dia-da-faixa='2026-11-22']");
        domingo.Travado().Should().BeTrue("domingo: sem atendimento, não se escolhe");
        domingo.GetAttribute("aria-label").Should().Contain("sem atendimento");
        t.FindAll("[data-escolha-de-horario=fa-quando] [data-hora-livre]").Should().NotBeEmpty("o dia escolhido não muda: os livres dele continuam embaixo");
        t.Find("[data-escolha-de-horario=fa-quando] .horas").GetAttribute("aria-label").Should().Contain("16/11");
        t.Markup.Should().NotContain("Sem horário livre nas próximas semanas", "ninguém procurou as próximas semanas: a frase mentiria");
    }

    /// <summary>v108 (nota da Qualidade): trocar o dia na faixa apaga a hora do dia de antes; o Confirmar desliga até escolher de novo.</summary>
    [Fact]
    public async Task Trocar_o_dia_na_faixa_apaga_a_hora_do_dia_de_antes()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-escolha-de-horario=fa-quando] [data-hora-livre]").Count > 0);
        NaFila(t, () => t.FindAll("[data-escolha-de-horario=fa-quando] [data-hora-livre]")[0].Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());

        NaFila(t, () => t.Find("[data-escolha-de-horario=fa-quando] [data-dia-da-faixa='2026-11-17']").Click());
        Esperar(t, () => t.Find(DiaEscolhido).GetAttribute("data-dia-da-faixa") == "2026-11-17");
        t.FindAll("[data-escolha-de-horario=fa-quando] [data-hora-livre][aria-pressed=true]").Should().BeEmpty("a hora do dia 16 não vale no dia 17");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeTrue("sem hora no dia novo não se segue");
    }

    [Fact]
    public void Recepcao_do_dia_tem_Agendar_como_acao_principal_e_abre_o_mesmo_guia()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll(".pagina__cab [data-acao=agendar]").Count == 1);
        t.Find(".pagina__cab [data-acao=agendar]").ClassList.Should().Contain("botao--principal");
        t.FindAll(".pagina__cab [data-acao=encaixe]").Should().ContainSingle("ao lado de \"Encaixar paciente\"");
        NaFila(t, () => t.Find(".pagina__cab [data-acao=agendar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
    }

    [Fact]
    public void Agendar_com_o_encaixe_aberto_fecha_o_encaixe_e_nunca_abre_um_guia_por_cima_do_outro()
    {
        // v96 (robô das mudanças, 1366): com "Encaixar paciente" aberto, o "Agendar" abria o segundo guia por cima do primeiro.
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll(".pagina__cab [data-acao=encaixe]").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab [data-acao=encaixe]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe]").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab [data-acao=agendar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
        t.FindAll("[data-fluxo=encaixe]").Should().BeEmpty("abrir o Agendar fecha o Encaixe: um guia por vez");
        NaFila(t, () => t.Find(".pagina__cab [data-acao=encaixe]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe]").Count == 1);
        t.FindAll(Fluxo).Should().BeEmpty("e o contrário também");
    }

    [Fact]
    public void Prova_negativa_sem_a_permissao_de_agendar_o_botao_nao_aparece()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SemAgendar());
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("[data-acao=agendar]").Should().BeEmpty("quem não agenda não vê o Agendar");
        t.FindAll(Fluxo).Should().BeEmpty();
    }

    /// <summary>v89 (Chefe, 28/11/2026): "Repetir (série)" dentro do guia, no passo "quando", com a regra de sempre e a prévia das datas.</summary>
    [Fact]
    public async Task Repetir_ate_a_data_mostra_a_previa_das_datas_e_marca_a_serie_no_guia()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-escolha-de-horario=fa-quando] [data-hora-livre]").Count > 0);
        IrPorParticular(t, "fa-convenio");
        Esperar(t, () => t.FindAll("[data-escolha-de-horario=fa-quando] [data-hora-livre]").Count > 0);
        NaFila(t, () => t.FindAll("[data-escolha-de-horario=fa-quando] [data-hora-livre]")[0].Click());
        Esperar(t, () => t.FindAll("[data-repetir]").Count == 1);

        NaFila(t, () => t.Find("[data-repetir]").Change(true));
        Esperar(t, () => t.FindAll("[data-campos-da-serie]").Count == 1);
        t.Find("[data-dia-da-serie=Monday]").HasAttribute("checked").Should().BeTrue("o dia do horário já vem marcado");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeTrue("prova negativa: sem ver as datas, não segue");
        t.Find($"{Fluxo} [data-motivo-do-botao]").TextContent.Should().Be("Veja as datas da série.");

        // Prova negativa: "até" na mesma semana é uma sessão só, e a regra recusa.
        NaFila(t, () => t.Find("#fa-termina-data").Click());
        Esperar(t, () => t.FindAll("#fa-serie-ate").Count == 1);
        NaFila(t, () => t.Find("#fa-serie-ate").Change("18/11/2026"));
        NaFila(t, () => t.Find("[data-acao=ver-datas-da-serie]").Click());
        Esperar(t, () => t.Markup.Contains("2 a 52", StringComparison.Ordinal));
        t.FindAll("[data-previa-da-serie]").Should().BeEmpty();

        NaFila(t, () => t.Find("#fa-serie-ate").Change("14/12/2026"));
        NaFila(t, () => t.Find("[data-acao=ver-datas-da-serie]").Click());
        Esperar(t, () => t.FindAll("[data-previa-da-serie] .sessoes__item").Count == 5);
        t.FindAll("[data-previa-da-serie] .sessoes__item").Should().OnlyContain(li => li.TextContent.Contains("seg", StringComparison.OrdinalIgnoreCase));
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='3'] [data-confirmar-serie]").Count == 1);
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Should().StartWith("Marcar a série");
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-serie-marcada]").Count == 1);
        t.Find("[data-serie-marcada]").TextContent.Should().Contain("sessões marcadas");
        t.FindAll("[data-flutuante=agendar]").Should().BeEmpty("o pop-out antigo saiu de vez");
    }

    /// <summary>
    /// CI v89 (sábado de manhã): o robô escolhia o horário ("Usar") e depois o tipo, e o "Próximo" ficava desligado com "Escolha o
    /// horário." — trocar o tipo apagava o horário. Regra: trocar o tipo ou o convênio não apaga o horário que ainda cabe.
    /// </summary>
    [Fact]
    public async Task Trocar_o_tipo_e_o_convenio_depois_do_horario_nao_apaga_o_horario_que_cabe()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-acao=fluxo-usar-horario]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=fluxo-usar-horario]").Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());
        var com = t.FindAll("[data-resumo-do-fluxo] .resumo-acao__linha").First(l => l.TextContent.StartsWith("Com", StringComparison.Ordinal)).TextContent;
        com.Should().Contain("Lívia");

        // Outro tipo (o primeiro que não é o escolhido) e o convênio de novo: o horário continua.
        NaFila(t, () => t.Find("#fa-tipo").Click());
        Esperar(t, () => t.FindAll("[id^=fa-tipo-op-]").Count > 1);
        var atual = t.Find("#fa-tipo").GetAttribute("data-valor");
        NaFila(t, () => t.FindAll("[id^=fa-tipo-op-]").First(o => o.GetAttribute("data-opcao") != atual).Click());
        Esperar(t, () => t.FindAll("[id^=fa-tipo-op-]").Count == 0);
        EscolherNoChip(t, "fa-convenio", "Particular");

        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeFalse("o horário escolhido continua: trocar o tipo não o apaga");
        t.FindAll("[data-resumo-do-fluxo] .resumo-acao__linha").First(l => l.TextContent.StartsWith("Com", StringComparison.Ordinal)).TextContent
            .Should().Contain("Lívia").And.NotContain("—");
    }
}
