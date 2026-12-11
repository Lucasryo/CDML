using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 ("errei, e agora?"), na Recepção do dia. M1: o horário cancelado por engano volta no mesmo dia, pelo "Desfazer" do aviso
/// (sem pergunta) ou pelo "Reativar o horário" do detalhe (com a pergunta). M2: a chegada se desfaz pelo detalhe até o médico chamar,
/// com a pergunta. Sobre a prévia (relógio às 10h de 12/11/2026), dados fictícios.
/// </summary>
public class ReativarEDesfazerChegadaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<RecepcaoDoDia> Recepcao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static IElement Linha(IRenderedFragment t, string paciente) =>
        t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(paciente, StringComparison.Ordinal));

    private static string Nome(IElement linha) => linha.QuerySelector("[data-paciente]")?.TextContent.Trim() ?? linha.QuerySelector("td")!.TextContent.Trim();

    private static string Situacao(IRenderedFragment t, string paciente) => Linha(t, paciente).GetAttribute("data-situacao")!;

    /// <summary>Cancela, pelo detalhe, o primeiro marcado de hoje que ainda pode chegar, e devolve o nome.</summary>
    private static string Cancelar(IRenderedComponent<RecepcaoDoDia> t)
    {
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=chegada]") is not null);
        var paciente = Nome(linha);
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll("[data-acao=cancelar]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=cancelar]").Click());
        Esperar(t, () => t.FindAll("#ca-motivo").Count == 1);
        NaFila(t, () => t.Find("#ca-motivo").Input("Marcado no paciente errado (teste)"));
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelamento]").Click());
        Esperar(t, () => Situacao(t, paciente) == "cancelado");
        return paciente;
    }

    [Fact]
    public async Task O_Desfazer_do_aviso_do_cancelar_reativa_o_horario_sem_pergunta()
    {
        var perguntas = ResponderSimATudo();
        var t = Recepcao();
        var paciente = Cancelar(t);
        var avisos = Services.GetRequiredService<Notificacoes>();
        var aviso = avisos.Itens.Last(n => n.Desfazer is not null && n.Texto.Contains(paciente, StringComparison.Ordinal));

        await t.InvokeAsync(aviso.Desfazer!);
        Esperar(t, () => Situacao(t, paciente) is "agendado" or "confirmado");
        perguntas.Should().BeEmpty("logo após o clique, o Desfazer do aviso não pergunta");
    }

    [Fact]
    public void No_detalhe_o_Reativar_o_horario_pergunta_e_o_nao_deixa_cancelado()
    {
        var dialogos = Services.GetRequiredService<Dialogos>();
        var t = Recepcao();
        var paciente = Cancelar(t);

        if (t.FindAll("[data-acao=reativar]").Count == 0) NaFila(t, () => Linha(t, paciente).Click());
        Esperar(t, () => t.FindAll("[data-acao=reativar]").Count == 1);
        t.Find("[data-acao=reativar]").TextContent.Should().Contain(ReativarNaTela.Acao);

        NaFila(t, () => t.Find("[data-acao=reativar]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        dialogos.Atual!.Titulo.Should().Be($"Reativar o horário de {paciente}?");
        NaFila(t, () => dialogos.Responder(false));
        Esperar(t, () => dialogos.Atual is null);
        Situacao(t, paciente).Should().Be("cancelado", "o não deixa como estava");

        NaFila(t, () => t.Find("[data-acao=reativar]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        Esperar(t, () => Situacao(t, paciente) is "agendado" or "confirmado");
    }

    [Fact]
    public void A_regra_da_tela_so_o_cancelado_hoje_com_horario_e_para_quem_agenda()
    {
        var agora = new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
        var hoje = DateOnly.FromDateTime(agora.DateTime);
        AgendamentoNaTela Linha(SituacaoDoAgendamento s, DateOnly dia, DateTimeOffset? canceladoEm, bool semHorario = false) => new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Exemplo", null,
            Guid.NewGuid(), "Dra. Exemplo", dia, new TimeOnly(11, 0), new TimeOnly(11, 30), TipoDeAgendamento.Consulta, null, null, false, s, null, null, null, null,
            GuiaDoAtendimento.NaoSeAplica, null, "Paciente desistiu", "Joana Exemplo", null, null, 0, semHorario) { CanceladoEm = canceladoEm };

        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje, agora.AddMinutes(-30)), agora, agenda: true).Should().BeTrue();
        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje.AddDays(3), agora.AddMinutes(-30)), agora, agenda: true).Should().BeTrue("horário futuro, cancelado hoje");
        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje, agora.AddMinutes(-30)), agora, agenda: false).Should().BeFalse("sem agendar, não reativa");
        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje.AddDays(3), agora.AddDays(-1)), agora, agenda: true).Should().BeFalse("cancelado ontem vai pelo gerente");
        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje, null), agora, agenda: true).Should().BeFalse();
        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje, agora.AddMinutes(-30), semHorario: true), agora, agenda: true).Should().BeFalse("o sem horário não volta");
        ReativarNaTela.Pode(Linha(SituacaoDoAgendamento.Agendado, hoje, null), agora, agenda: true).Should().BeFalse();
    }

    [Fact]
    public void No_detalhe_o_Desfazer_a_chegada_pergunta_e_volta_a_marcado_ate_o_medico_chamar()
    {
        var dialogos = Services.GetRequiredService<Dialogos>();
        var t = Recepcao();
        // O primeiro que chegou hoje e ainda não foi chamado: o detalhe dele tem o Desfazer.
        string? achado = null;
        foreach (var nome in t.FindAll("tr[data-linha][data-situacao=chegou]").Select(Nome).ToList())
        {
            NaFila(t, () => Linha(t, nome).Click());
            Esperar(t, () => t.FindAll("[data-acao=iniciar]").Count == 1);
            if (t.FindAll("[data-acao=desfazer-chegada]").Count == 1) { achado = nome; break; }
        }

        achado.Should().NotBeNull("a prévia tem quem chegou e ainda não foi chamado");
        var paciente = achado!;
        t.Find("[data-acao=desfazer-chegada]").ClassList.Should().NotContain("botao--principal", "desfazer é secundário");

        NaFila(t, () => t.Find("[data-acao=desfazer-chegada]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        dialogos.Atual!.Titulo.Should().Be($"Desfazer a chegada de {paciente}?");
        NaFila(t, () => dialogos.Responder(false));
        Esperar(t, () => dialogos.Atual is null);
        Situacao(t, paciente).Should().Be("chegou", "o não deixa como estava");

        NaFila(t, () => t.Find("[data-acao=desfazer-chegada]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        Esperar(t, () => Situacao(t, paciente) is "agendado" or "confirmado");
    }
}
