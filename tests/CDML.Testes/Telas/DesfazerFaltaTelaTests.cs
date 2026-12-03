using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v110 (dono, 03/12/2026: "desfazer o faltou caso o paciente fique marcado como faltou e depois chegue"). Na Recepção do dia, a
/// linha em Faltou de hoje ganha o "Desfazer" (e o detalhe, o "Desfazer falta"); a confirmação é curta ("O paciente chegou?"); desfeita,
/// a linha volta e o fluxo da chegada abre. Sobre a prévia (relógio às 10h de 12/11/2026), dados fictícios.
/// </summary>
public class DesfazerFaltaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<RecepcaoDoDia> Recepcao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static IElement Linha(IRenderedFragment t, string paciente) =>
        t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(paciente, StringComparison.Ordinal));

    /// <summary>Registra a falta de quem já passou do horário (o primeiro com "Faltou" na linha) e devolve o nome.</summary>
    private static string Faltar(IRenderedComponent<RecepcaoDoDia> t)
    {
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=falta]") is not null);
        var paciente = linha.QuerySelector("[data-paciente]")?.TextContent.Trim() ?? linha.QuerySelector("td")!.TextContent.Trim();
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=falta]")!.Click());
        Esperar(t, () => Linha(t, paciente).QuerySelector("[data-acao-rapida=desfazer-falta]") is not null);
        return paciente;
    }

    [Fact]
    public void Na_linha_o_Desfazer_pergunta_se_chegou_volta_o_horario_e_abre_a_chegada()
    {
        var perguntas = ResponderSimATudo();
        var t = Recepcao();
        var paciente = Faltar(t);
        Linha(t, paciente).QuerySelector("[data-feito=Faltou]").Should().NotBeNull();
        Linha(t, paciente).QuerySelector("[data-acao-rapida=desfazer-falta]")!.GetAttribute("aria-label").Should().Be($"Desfazer falta de {paciente}");

        NaFila(t, () => Linha(t, paciente).QuerySelector("[data-acao-rapida=desfazer-falta]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada]").Count == 1);
        perguntas.Should().Equal($"Registrar falta de {paciente}?", FaltaDesfeitaNaTela.Pergunta);
        Linha(t, paciente).QuerySelector("[data-feito=Faltou]").Should().BeNull("a falta saiu");
        Linha(t, paciente).QuerySelector("[data-acao-rapida=chegada]").Should().NotBeNull("o horário voltou: o Chegou está na linha");
        t.Find("[data-fluxo=fluxo-chegada]").TextContent.Should().Contain(paciente, "o fluxo da chegada abre para quem chegou");
    }

    /// <summary>
    /// Design e UX (v110): com a confirmação aberta, nada está gravando: o "Faltou" e o "Desfazer" da linha não mostram o giro (antes,
    /// o Botao girava enquanto esperava a resposta). "Voltar" não muda nada.
    /// </summary>
    [Fact]
    public async Task Com_a_pergunta_aberta_o_botao_da_linha_nao_gira_e_Voltar_nao_muda_nada()
    {
        var dialogos = Services.GetRequiredService<CDML.Web.Design.Dialogos>();
        var t = Recepcao();
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=falta]") is not null);
        var paciente = linha.QuerySelector("[data-paciente]")!.TextContent.Trim();

        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=falta]")!.Click());
        Esperar(t, () => dialogos.Atual is not null);
        Linha(t, paciente).QuerySelector("[data-acao-rapida=falta]")!.GetAttribute("aria-busy").Should().BeNull("a pergunta aberta não é gravação");
        await t.InvokeAsync(() => dialogos.Responder(true));
        Esperar(t, () => Linha(t, paciente).QuerySelector("[data-acao-rapida=desfazer-falta]") is not null);

        NaFila(t, () => Linha(t, paciente).QuerySelector("[data-acao-rapida=desfazer-falta]")!.Click());
        Esperar(t, () => dialogos.Atual is not null);
        Linha(t, paciente).QuerySelector("[data-acao-rapida=desfazer-falta]")!.GetAttribute("aria-busy").Should().BeNull("a pergunta aberta não é gravação");
        await t.InvokeAsync(() => dialogos.Responder(false));
        Esperar(t, () => dialogos.Atual is null);
        Linha(t, paciente).QuerySelector("[data-feito=Faltou]").Should().NotBeNull("Voltar não desfaz a falta");
        t.FindAll("[data-fluxo=fluxo-chegada]").Should().BeEmpty();
    }

    [Fact]
    public void No_detalhe_o_Desfazer_falta_e_a_acao_principal()
    {
        ResponderSimATudo();
        var t = Recepcao();
        var paciente = Faltar(t);
        NaFila(t, () => Linha(t, paciente).Click());
        Esperar(t, () => t.FindAll("[data-acao=desfazer-falta]").Count == 1);
        t.Find("[data-acao=desfazer-falta]").ClassList.Should().Contain("botao--principal");
        t.Find("[data-acao=desfazer-falta]").TextContent.Should().Contain(FaltaDesfeitaNaTela.Acao);
    }

    [Fact]
    public void A_regra_da_tela_so_hoje_so_falta_e_so_quem_registra_a_chegada()
    {
        var hoje = new DateOnly(2026, 11, 12);
        AgendamentoNaTela Linha(SituacaoDoAgendamento s, DateOnly dia, DateTimeOffset? confirmado = null) => new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Exemplo", null, Guid.NewGuid(),
            "Dra. Exemplo", dia, new TimeOnly(9, 0), new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null, null, false, s, confirmado, null, null, null, GuiaDoAtendimento.NaoSeAplica,
            null, null, null, null, null, 0);

        FaltaDesfeitaNaTela.Pode(Linha(SituacaoDoAgendamento.Faltou, hoje), hoje, registraChegada: true).Should().BeTrue();
        FaltaDesfeitaNaTela.Pode(Linha(SituacaoDoAgendamento.Faltou, hoje), hoje, registraChegada: false).Should().BeFalse("sem registrar chegada, não desfaz");
        FaltaDesfeitaNaTela.Pode(Linha(SituacaoDoAgendamento.Faltou, hoje.AddDays(-1)), hoje, registraChegada: true).Should().BeFalse("dia passado fica");
        FaltaDesfeitaNaTela.Pode(Linha(SituacaoDoAgendamento.Cancelado, hoje), hoje, registraChegada: true).Should().BeFalse();

        FaltaDesfeitaNaTela.Explicacao(Linha(SituacaoDoAgendamento.Faltou, hoje)).Should().Be("A falta sai e o horário volta a agendado.");
        FaltaDesfeitaNaTela.Explicacao(Linha(SituacaoDoAgendamento.Faltou, hoje, DateTimeOffset.UnixEpoch)).Should().EndWith("volta a confirmado.");
        FaltaDesfeitaNaTela.NaLinha(Linha(SituacaoDoAgendamento.Faltou, hoje, DateTimeOffset.UnixEpoch)).Situacao.Should().Be(SituacaoDoAgendamento.Confirmado);
        FaltaDesfeitaNaTela.Mensagem(new FaltaDesfeita(SituacaoDoAgendamento.Agendado, null)).Should().Be("Falta desfeita.");
        var sobreposta = FaltaDesfeitaNaTela.Mensagem(new FaltaDesfeita(SituacaoDoAgendamento.Agendado, "o horário das 09:00 já tem Paciente Exemplo do Encaixe (09:00 às 09:30)"));
        sobreposta.Should().Be("Falta desfeita. O horário das 09:00 já tem Paciente Exemplo do Encaixe (09:00 às 09:30): combine a ordem com o profissional.");
        FaltaDesfeitaNaTela.PedeAtencao(sobreposta).Should().BeTrue("pede ação: atenção, fixo até fechar (Design e UX)");
        FaltaDesfeitaNaTela.PedeAtencao("Falta desfeita.").Should().BeFalse("sem sobreposição, o sucesso de 5 s");
        FaltaDesfeitaNaTela.PedeAtencao("Falta registrada.").Should().BeFalse();
    }

    [Fact]
    public void O_aviso_de_atencao_fica_ate_fechar_em_ambar()
    {
        var avisos = new CDML.Web.Design.Notificacoes(new RelogioDeTeste());
        avisos.Atencao("Falta desfeita. O horário das 09:00 já tem Paciente Exemplo do Encaixe (09:00 às 09:30): combine a ordem com o profissional.");
        var n = avisos.Itens.Should().ContainSingle().Subject;
        (n.Tipo, n.Prazo).Should().Be(("atencao", (TimeSpan?)null), "fica até alguém fechar");
        Services.AddSingleton(avisos);
        var camada = RenderComponent<CDML.Web.Design.CamadaDeDialogos>();
        camada.Find("[data-pilha-de-avisos] .notificacao").ClassList.Should().Contain("notificacao--atencao");
        camada.FindAll("[data-pilha-de-avisos] .notificacao__tempo").Should().BeEmpty("sem a linha do prazo");
    }
}
