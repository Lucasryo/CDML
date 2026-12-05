using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Os guias da agenda da v88 (dono, 28/11/2026: "colocar como guia"), sobre a prévia (quinta, 12/11/2026, 10h): Remarcar (novo
/// horário sugerido → avisar com a mensagem pronta → pronto), Encaixe / chegou sem horário (quem → com quem, pela fila menor →
/// confirmar) e Bloquear horário ou ausência (quando → motivo → afetados, cada um com Remarcar no lugar). Um pop-out por vez.
/// </summary>
public class GuiasDaAgendaTests : ContextoDasTelas
{
    private static void Principal(IRenderedFragment t, string fluxo) => NaFila(t, () => t.Find($"[data-fluxo={fluxo}] [data-acao=fluxo-principal]").Click());

    private static bool Ligado(IRenderedFragment t, string fluxo) =>
        t.FindAll($"[data-fluxo={fluxo}] [data-acao=fluxo-principal]") is { Count: 1 } b && !b[0].Travado();

    private static int Principais(IRenderedFragment t) => t.FindAll(".sobreposto .botao--principal").Count;

    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto) where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void Remarcar_sugere_o_mesmo_turno_mostra_a_mensagem_pronta_e_libera_o_horario_antigo()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]").Count > 0);
        NaFila(t, () => t.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]")[0].Click());
        Esperar(t, () => t.FindAll("[data-popout-agendamento] [data-acao=remarcar]").Count == 1);
        var paciente = t.Find("[data-popout-agendamento] strong").TextContent;
        // O desfazer só existe enquanto o horário antigo não passou (a prévia está às 10h de 12/11).
        var antigo = TimeOnly.Parse(System.Text.RegularExpressions.Regex.Match(t.Find("[data-popout-agendamento] .t-12").TextContent, @"\d{2}:\d{2}").Value, System.Globalization.CultureInfo.InvariantCulture);
        NaFila(t, () => t.Find("[data-popout-agendamento] [data-acao=remarcar]").Click());

        // Passo 1: o próximo livre do mesmo profissional já vem escolhido (o resumo diz para onde vai).
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar][data-passo='1'] [data-proximo-livre]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle("um pop-out por vez: o detalhe do horário fechou");
        t.Find("[data-proximo-livre]").TextContent.Should().MatchRegex("(Mesmo turno|Próximo horário livre)");
        t.Find("[data-novo-horario]").TextContent.Should().NotBe("—", "a sugestão já vale: um clique a menos");
        Ligado(t, "remarcar").Should().BeTrue();
        Principais(t).Should().Be(1, "uma ação principal só (LICOES 25): a sugestão já usada fica secundária");

        // Passo 2: a mensagem pronta, com o primeiro nome; nada é enviado daqui.
        Principal(t, "remarcar");
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar][data-passo='2'] [data-mensagem-remarcacao]").Count == 1);
        var primeiro = paciente.Split(' ')[0];
        t.Find("[data-mensagem-remarcacao]").TextContent.Should().StartWith($"Olá, {primeiro}!").And.Contain("mudou: era").And.Contain("e agora é");
        t.Find("[data-fluxo=remarcar] [data-acao=fluxo-principal]").TextContent.Should().Be("Remarcar");
        Principais(t).Should().Be(1);

        Principal(t, "remarcar");
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar][data-concluido=true]").Count == 1);
        // D1 (teste de uso, 01/12/2026): "ficou livre" só quando a regra dos livres confirma; o horário que já passou (a prévia está
        // às 10h) não volta a ser oferecido.
        t.Find("[data-fluxo=remarcar]").TextContent.Should().Contain($"Pronto: {paciente} remarcado")
            .And.Contain(antigo > new TimeOnly(10, 0) ? "O horário antigo ficou livre" : "O horário antigo não ficou livre")
            .And.Contain("Paciente ainda não avisado");
        t.FindAll("[data-fluxo=remarcar] [data-acao=fluxo-desfazer]").Should().HaveCount(antigo > new TimeOnly(10, 0) ? 1 : 0, "voltar ao antigo só enquanto ele não passou");
        Principais(t).Should().Be(0, "no fim, só Fechar e a cópia da mensagem");

        // D1 (revisão da Qualidade do d1d92555): o horário que não ficou livre não se oferece à lista de espera ao fechar.
        NaFila(t, () => t.Find("[data-fluxo=remarcar] [data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar]").Count == 0);
        if (antigo <= new TimeOnly(10, 0)) t.FindAll("[data-flutuante=vaga-aberta]").Should().BeEmpty("o horário antigo já passou: nada a oferecer");
    }

    /// <summary>D1: a vaga do horário que não ficou livre vai marcada Ocupada; a que ficou livre, não (as outras vagas seguem como antes).</summary>
    [Fact]
    public void A_vaga_que_nao_ficou_livre_vai_marcada_ocupada()
    {
        new CDML.Aplicacao.Recepcao.VagaPedida(Guid.NewGuid(), new DateOnly(2026, 11, 12), new TimeOnly(9, 0)).Ocupada.Should().BeFalse("o padrão de toda vaga é livre");
        var codigo = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../src/CDML.Web/Telas/Recepcao/Agenda.razor"));
        codigo.Should().Contain("_vagaDoRemarcar is { Ocupada: false } vaga", "a Agenda só oferece à lista de espera a vaga que ficou livre");
    }

    [Fact]
    public void Remarcar_sem_horario_escolhido_nao_segue_e_diz_por_que()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]").Count > 0);
        NaFila(t, () => t.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]")[0].Click());
        Esperar(t, () => t.FindAll("[data-popout-agendamento] [data-acao=remarcar]").Count == 1);
        NaFila(t, () => t.Find("[data-popout-agendamento] [data-acao=remarcar]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar] [data-acao=rm-encaixe]").Count == 1 && t.FindAll("[data-fluxo=remarcar] .esqueleto").Count == 0);

        // O encaixe pede a hora: sem ela, o botão desliga e diz o que falta.
        NaFila(t, () => t.Find("[data-acao=rm-encaixe]").Click());
        Esperar(t, () => t.FindAll("#rm-hora").Count == 1);
        Ligado(t, "remarcar").Should().BeFalse();
        t.Find("[data-fluxo=remarcar] [data-motivo-do-botao]").TextContent.Should().Be("Escolha o novo horário.");
        NaFila(t, () => t.Find("#rm-hora").Input("19:40"));
        Esperar(t, () => Ligado(t, "remarcar"));
        t.Find("[data-fluxo=remarcar]").TextContent.Should().Contain("Entra como encaixe");
    }

    [Fact]
    public void Remarcar_para_outro_dia_esvazia_o_vai_para_e_desliga_o_confirmar_ate_escolher_a_hora()
    {
        // U2 (teste de uso 01/12): ao trocar o dia, o "Vai para" continuava no 1º livre de hoje e o confirmar seguia ligado.
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]").Count > 0);
        NaFila(t, () => t.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]")[0].Click());
        Esperar(t, () => t.FindAll("[data-popout-agendamento] [data-acao=remarcar]").Count == 1);
        NaFila(t, () => t.Find("[data-popout-agendamento] [data-acao=remarcar]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar][data-passo='1'] [data-proximo-livre]").Count == 1);
        var sugerido = t.Find("[data-novo-horario]").TextContent;
        sugerido.Should().NotContain("escolha a hora", "prova negativa: antes de trocar o dia, a sugestão vale");
        Ligado(t, "remarcar").Should().BeTrue();

        // O primeiro dia útil à frente em que o profissional tem livre (a prévia está em 12/11/2026).
        // v108: o dia sai da faixa de dias (a seta anda uma semana; o dia riscado não se escolhe).
        const string Quando = "[data-escolha-de-horario=rm-quando]";
        var dia = Enumerable.Range(4, 14).Select(n => new DateOnly(2026, 11, 12).AddDays(n)).First(d =>
        {
            var doDia = $"{Quando} [data-dia-da-faixa='{d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}']";
            for (var semana = 0; semana < 4 && t.FindAll(doDia).Count == 0; semana++) NaFila(t, () => t.Find($"{Quando} [data-acao=semana-seguinte]").Click());
            if (t.Find(doDia).Travado()) return false;
            NaFila(t, () => t.Find(doDia).Click());
            Esperar(t, () => t.Find(doDia).GetAttribute("aria-pressed") == "true" && t.FindAll($"{Quando} [data-hora-livre], [data-sem-livre-no-dia]").Count > 0);
            return t.FindAll($"{Quando} [data-hora-livre]").Count > 0;
        });
        var rotulo = dia.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        t.Find("[data-novo-horario]").TextContent.Should().Contain("escolha a hora", "o livre de antes não vale para o dia novo");
        Ligado(t, "remarcar").Should().BeFalse("sem hora no dia novo não se confirma");
        t.Find("[data-fluxo=remarcar] [data-motivo-do-botao]").TextContent.Should().Be($"Escolha a hora em {rotulo}.");

        NaFila(t, () => t.Find($"{Quando} [data-hora-livre]").Click());
        Esperar(t, () => Ligado(t, "remarcar"));
        t.Find("[data-novo-horario]").TextContent.Should().Contain(rotulo[..5]).And.NotBe(sugerido);
    }

    [Fact]
    public async Task Encaixe_pela_fila_menor_poe_quem_chegou_na_fila_de_quem_atende_por_ordem_de_chegada()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("[data-acao=encaixe]").Count == 1);
        t.FindAll("[data-acao=sem-horario]").Should().BeEmpty("os dois botões viraram um guia só");
        NaFila(t, () => t.Find("[data-acao=encaixe]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe][data-passo='1'] #ep-busca").Count == 1);
        Ligado(t, "encaixe").Should().BeFalse("sem paciente não se segue");

        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => Ligado(t, "encaixe"));
        Principal(t, "encaixe");

        // Passo 2: a fila menor sugerida, com quantos esperam; os outros em pílulas.
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe][data-passo='2'] [data-fila-menor]").Count == 1);
        IrPorParticular(t, "en-convenio");
        t.Find("[data-fila-menor]").TextContent.Should().MatchRegex("(ninguém esperando|esperando, cerca de \\d+ min)");
        Principais(t).Should().Be(1);
        var caio = t.FindAll("[data-fluxo=encaixe] [data-fila-menor], [data-fluxo=encaixe] [data-lista-de-escolha=en-com] button")
            .First(b => b.TextContent.Contains("Dr. Caio Bittencourt", StringComparison.Ordinal));
        if (caio.HasAttribute("data-valor")) NaFila(t, () => t.FindAll("[data-lista-de-escolha=en-com] button").First(b => b.TextContent.Contains("Dr. Caio", StringComparison.Ordinal)).Click());
        else NaFila(t, () => t.Find("[data-acao=fluxo-usar-fila]").Click());
        Esperar(t, () => t.Find("[data-resumo-do-encaixe]").TextContent.Contains("Dr. Caio Bittencourt", StringComparison.Ordinal));
        Principal(t, "encaixe");

        Esperar(t, () => t.FindAll("[data-fluxo=encaixe][data-passo='3'] [data-por-ordem]").Count == 1);
        t.Find("[data-fluxo=encaixe] [data-acao=fluxo-principal]").TextContent.Should().Be("Pôr na fila");
        Principal(t, "encaixe");
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe][data-concluido=true]").Count == 1);
        t.Find("[data-fluxo=encaixe]").TextContent.Should().Contain("na fila").And.Contain("Chegada registrada");
        NaFila(t, () => t.Find("[data-fluxo=encaixe] [data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains(helena.Nome, StringComparison.Ordinal) && l.TextContent.Contains("sem horário", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Encaixe_com_quem_tem_grade_e_chegou_agora_abre_a_chegada_no_lugar_do_guia()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("[data-acao=encaixe]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=encaixe]").Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => Ligado(t, "encaixe"));
        Principal(t, "encaixe");
        Esperar(t, () => t.FindAll("[data-fila-menor]").Count == 1);
        IrPorParticular(t, "en-convenio");
        // Alguém com grade (não o Dr. Caio, que atende por ordem de chegada).
        if (t.Find("[data-fila-menor]").TextContent.Contains("Dr. Caio", StringComparison.Ordinal))
        {
            NaFila(t, () => t.FindAll("[data-lista-de-escolha=en-com] button").First(b => !b.TextContent.Contains("Dr. Caio", StringComparison.Ordinal)).Click());
        }

        Esperar(t, () => !t.Find("[data-resumo-do-encaixe]").TextContent.Contains("Dr. Caio", StringComparison.Ordinal) && Ligado(t, "encaixe"));
        Principal(t, "encaixe");
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe][data-passo='3'] #en-quando").Count == 1);
        t.Find("[data-fluxo=encaixe] [data-acao=fluxo-principal]").TextContent.Should().Be("Encaixar e registrar a chegada");
        Principal(t, "encaixe");

        // O guia fecha e a chegada (conferir e receber) abre no lugar dele, com o horário novo.
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe]").Count == 0 && t.FindAll("[data-fluxo=fluxo-chegada]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle("um pop-out por vez");
        t.Find("[data-fluxo=fluxo-chegada]").TextContent.Should().Contain(helena.Nome);
    }

    [Fact]
    public async Task Bloquear_conta_os_afetados_antes_de_gravar_e_cada_um_remarca_no_lugar_do_guia()
    {
        var t = Abrir<Agenda>(x => x.FindAll(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]").Count > 0 && x.FindAll("[data-menu-da-linha=configurar]").Count == 1);
        // O profissional que tem paciente em aberto hoje: o bloqueio do dia inteiro alcança esse paciente.
        var bloco = t.FindAll(".grade-agenda__bloco[data-situacao=agendado]")[0];
        var agendamento = bloco.QuerySelector("button[data-agendamento]")!.GetAttribute("data-agendamento");
        var profissional = (await Services.GetRequiredService<IAgendaNaTela>().DiaAsync(new DateOnly(2026, 11, 12)))
            .Profissionais.First(c => c.Horarios.Any(h => h.Agendamentos.Any(a => a.AgendamentoId.ToString() == agendamento)));

        NaFila(t, () => t.Find("[data-menu-da-linha=configurar]").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu=bloquear]").Count == 1);
        NaFila(t, () => t.Find("[data-item-do-menu=bloquear]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-passo='1'] #bl-alcance").Count == 1);
        NaFila(t, () => t.FindComponents<CDML.Web.Design.CampoEscolha>().First(c => c.Instance.Id == "bl-alcance").Instance.ValorChanged.InvokeAsync(profissional.ProfissionalId.ToString()));
        Esperar(t, () => t.Find("[data-conta-afetados]").TextContent.Trim() is var n && n != "…" && n != "nenhum");
        t.Find("[data-fluxo=bloqueio]").TextContent.Should().Contain("continua").And.Contain("remarque");
        Principais(t).Should().Be(1);

        Principal(t, "bloqueio");
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-passo='2'] [data-fluxo-pilulas=bl-motivos]").Count == 1);
        Ligado(t, "bloqueio").Should().BeFalse("o motivo é obrigatório no bloqueio");
        NaFila(t, () => t.Find("[data-fluxo-pilulas=bl-motivos] [data-valor=Congresso]").Click());
        Esperar(t, () => Ligado(t, "bloqueio"));
        Principal(t, "bloqueio");

        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-concluido=true] [data-afetados] [data-afetado]").Count > 0);
        var antes = t.FindAll("[data-afetado]").Count;
        t.Find("[data-fluxo=bloqueio]").TextContent.Should().Contain("para remarcar");

        // Remarcar um afetado: o guia de bloqueio sai, o de remarcar entra (um pop-out por vez); ao fechar, volta o bloqueio.
        NaFila(t, () => t.Find("[data-afetado] [data-acao=remarcar-afetado]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar]").Count == 1);
        t.FindAll("[data-fluxo=bloqueio]").Should().BeEmpty();
        t.FindAll(".sobreposto").Should().ContainSingle();
        t.Find("[data-fluxo=remarcar] [data-fluxo-quem]").TextContent.Should().Be("Fechar volta ao bloqueio");
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar] [data-proximo-livre]").Count == 1);
        Principal(t, "remarcar");
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar][data-passo='2']").Count == 1);
        Principal(t, "remarcar");
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar][data-concluido=true]").Count == 1);
        NaFila(t, () => t.Find("[data-fluxo=remarcar] [data-acao=fluxo-fechar]").Click());

        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-concluido=true]").Count == 1 && t.FindAll("[data-fluxo=bloqueio] .esqueleto").Count == 0);
        t.FindAll("[data-afetado]").Count.Should().Be(antes - 1, "o remarcado sai da lista");
        t.Find("[data-fluxo=bloqueio]").TextContent.Should().Contain("Remarcado");
    }

    [Fact]
    public void Minha_agenda_o_medico_avisa_que_nao_vem_pelo_guia_com_os_afetados()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("minha-agenda");
        var t = Abrir<MinhaAgenda>(x => x.FindAll("[data-menu-da-linha=minha-agenda]").Count == 1);
        NaFila(t, () => t.Find("[data-menu-da-linha=minha-agenda]").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu=bloquear]").Count == 1);
        NaFila(t, () => t.Find("[data-item-do-menu=bloquear]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-passo='1'] [data-fluxo-pilulas=bl-tipo]").Count == 1);
        t.FindAll("#bl-alcance").Should().BeEmpty("o médico só bloqueia a própria agenda");

        NaFila(t, () => t.Find("[data-fluxo-pilulas=bl-tipo] [data-valor=nao-vem]").Click());
        Esperar(t, () => t.Find("[data-conta-afetados]").TextContent.Trim() != "…");
        Principal(t, "bloqueio");
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-passo='2']").Count == 1);
        Ligado(t, "bloqueio").Should().BeTrue("na ausência o motivo é opcional");
        t.Find("[data-fluxo=bloqueio] [data-acao=fluxo-principal]").TextContent.Should().Be("Avisar a recepção");
        Principal(t, "bloqueio");

        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-concluido=true]").Count == 1);
        t.Find("[data-fluxo=bloqueio]").TextContent.Should().Contain("Recepção avisada");
        NaFila(t, () => t.Find("[data-fluxo=bloqueio] [data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("[data-ausencia]").Count == 1);
        t.Find("[data-ausencia]").TextContent.Should().Contain("Não venho em 13/11/2026");
    }
}
