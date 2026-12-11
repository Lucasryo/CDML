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
/// v118 (A3, "errei, e agora?"): o "Marcar atendido" na pessoa errada se desfaz no mesmo dia pela recepção. Logo após o clique, o aviso
/// traz "Desfazer"; depois, a linha de hoje em Atendido tem "Desfazer o atendido", com a pergunta que diz para onde o paciente volta.
/// Sobre a prévia (relógio às 10h de 12/11/2026), dados fictícios.
/// </summary>
public class DesfazerAtendidoTelaTests : ContextoDasTelas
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

    /// <summary>Marca atendido, pelo detalhe, o primeiro que chegou (particular: a guia de convênio não volta) e devolve o nome.</summary>
    private string MarcarAtendido(IRenderedComponent<RecepcaoDoDia> t)
    {
        var linha = t.FindAll("tr[data-linha][data-situacao=chegou]")[0];
        var paciente = Nome(linha);
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll("[data-acao=atendido]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=atendido]").Click());
        var avisos = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => avisos.Itens.Any(n => n.Desfazer is not null && n.Texto.Contains(paciente, StringComparison.Ordinal)));
        return paciente;
    }

    [Fact]
    public async Task O_Desfazer_do_aviso_devolve_o_paciente_a_sala_de_espera_sem_pergunta()
    {
        var perguntas = ResponderSimATudo();
        var t = Recepcao();
        var paciente = MarcarAtendido(t);
        var aviso = Services.GetRequiredService<Notificacoes>().Itens.Last(n => n.Desfazer is not null);

        await t.InvokeAsync(aviso.Desfazer!);
        Esperar(t, () => t.FindAll("tr[data-linha][data-situacao=chegou]").Any(l => l.TextContent.Contains(paciente, StringComparison.Ordinal)));
        perguntas.Should().BeEmpty("logo após o clique, o Desfazer do aviso não pergunta");
    }

    [Fact]
    public void Na_linha_o_Desfazer_o_atendido_pergunta_e_volta_a_chegou()
    {
        var perguntas = ResponderSimATudo();
        var t = Recepcao();
        var paciente = MarcarAtendido(t);
        Esperar(t, () => t.FindAll("tr[data-linha][data-situacao=atendido]").Any(l => l.TextContent.Contains(paciente, StringComparison.Ordinal)));
        if (t.FindAll("[data-acao=desfazer-atendido]").Count == 0) NaFila(t, () => Linha(t, paciente).Click());
        Esperar(t, () => t.FindAll("[data-acao=desfazer-atendido]").Count == 1);
        t.Find("[data-acao=desfazer-atendido]").TextContent.Should().Contain(AtendidoDesfeitoNaTela.Acao);
        t.Find("[data-acao=desfazer-atendido]").ClassList.Should().NotContain("botao--principal", "desfazer é secundário");

        NaFila(t, () => t.Find("[data-acao=desfazer-atendido]").Click());
        Esperar(t, () => t.FindAll("tr[data-linha][data-situacao=chegou]").Any(l => l.TextContent.Contains(paciente, StringComparison.Ordinal)));
        perguntas.Should().Contain($"Desfazer o atendido de {paciente}?");
    }

    [Fact]
    public void A_regra_da_tela_so_hoje_so_atendido_so_quem_registra_a_chegada_e_sem_guia_enviada()
    {
        var hoje = new DateOnly(2026, 11, 12);
        AgendamentoNaTela Linha(SituacaoDoAgendamento s, DateOnly dia, GuiaDoAtendimento guia = GuiaDoAtendimento.NaoSeAplica) => new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Exemplo", null,
            Guid.NewGuid(), "Dra. Exemplo", dia, new TimeOnly(9, 0), new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null, null, false, s, null, null, null, null, guia,
            null, null, null, null, null, 0);

        AtendidoDesfeitoNaTela.Pode(Linha(SituacaoDoAgendamento.Atendido, hoje), hoje, registraChegada: true).Should().BeTrue();
        AtendidoDesfeitoNaTela.Pode(Linha(SituacaoDoAgendamento.Atendido, hoje), hoje, registraChegada: false).Should().BeFalse("sem registrar chegada, não desfaz");
        AtendidoDesfeitoNaTela.Pode(Linha(SituacaoDoAgendamento.Atendido, hoje.AddDays(-1)), hoje, registraChegada: true).Should().BeFalse("o de outro dia vai pelo gerente");
        AtendidoDesfeitoNaTela.Pode(Linha(SituacaoDoAgendamento.Chegou, hoje), hoje, registraChegada: true).Should().BeFalse();
        AtendidoDesfeitoNaTela.Pode(Linha(SituacaoDoAgendamento.Atendido, hoje, GuiaDoAtendimento.Enviada), hoje, registraChegada: true).Should().BeFalse("a guia já foi ao faturamento");
        AtendidoDesfeitoNaTela.Explicacao(Linha(SituacaoDoAgendamento.Atendido, hoje)).Should().StartWith("O paciente volta a marcado.");
    }
}
