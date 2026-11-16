using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>A regra de quem recebe a confirmação por WhatsApp, e quando, e o ciclo da mensagem. Sem banco.</summary>
public class RegraDoWhatsAppTests
{
    private static readonly CalendarioFalso Calendario = new();
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    [Theory]
    [InlineData("(11) 98765-4321", "5511987654321")]
    [InlineData("+55 11 98765-4321", "5511987654321")]
    [InlineData("011987654321", "5511987654321")]
    [InlineData("21 99876 5432", "5521998765432")]
    [InlineData("(11) 3456-7890", null)]   // fixo
    [InlineData("(00) 90000-0001", null)]  // DDD inventado
    [InlineData("(10) 98765-4321", null)]  // DDD com zero não existe
    [InlineData("98765-4321", null)]       // sem DDD
    [InlineData("", null)]
    [InlineData(null, null)]
    public void So_celular_brasileiro_com_DDD_vira_numero_do_WhatsApp(string? telefone, string? esperado) =>
        TelefoneCelular.Normalizar(telefone).Should().Be(esperado);

    [Fact]
    public void A_trilha_e_a_tela_nunca_mostram_o_numero_inteiro() =>
        TelefoneCelular.Mascarar("5511987654321").Should().Be("+55 (11) 9****-4321");

    [Fact]
    public void Na_quinta_vai_a_confirmacao_de_sexta()
    {
        var dias = RegraDaConfirmacaoPorWhatsApp.DiasAConfirmar(new DateOnly(2026, 11, 12), Calendario.EhDiaUtil, Calendario.ProximoDiaUtil);
        dias.Should().Be((new DateOnly(2026, 11, 13), new DateOnly(2026, 11, 13)));
    }

    [Fact]
    public void Na_sexta_vao_as_de_sabado_domingo_e_segunda()
    {
        var dias = RegraDaConfirmacaoPorWhatsApp.DiasAConfirmar(new DateOnly(2026, 11, 13), Calendario.EhDiaUtil, Calendario.ProximoDiaUtil);
        dias.Should().Be((new DateOnly(2026, 11, 14), new DateOnly(2026, 11, 16)));
    }

    [Fact]
    public void Na_vespera_de_feriado_vao_as_do_feriado_e_do_dia_util_seguinte()
    {
        // 20/11/2026 (sexta) é feriado no calendário falso: na quinta 19/11 vão as de 20, 21, 22 e 23.
        var dias = RegraDaConfirmacaoPorWhatsApp.DiasAConfirmar(new DateOnly(2026, 11, 19), Calendario.EhDiaUtil, Calendario.ProximoDiaUtil);
        dias.Should().Be((new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 23)));
    }

    [Theory]
    [InlineData(2026, 11, 14)] // sábado
    [InlineData(2026, 11, 20)] // feriado
    public void Em_dia_nao_util_nada_sai(int ano, int mes, int dia) =>
        RegraDaConfirmacaoPorWhatsApp.DiasAConfirmar(new DateOnly(ano, mes, dia), Calendario.EhDiaUtil, Calendario.ProximoDiaUtil).Should().BeNull();

    [Theory]
    [InlineData(9, 59, false)]
    [InlineData(10, 0, true)]
    [InlineData(19, 59, true)]
    [InlineData(20, 0, false)]
    public void So_entre_a_hora_escolhida_e_as_20h(int h, int m, bool dentro) =>
        RegraDaConfirmacaoPorWhatsApp.NaJanela(new TimeOnly(h, m), new TimeOnly(10, 0)).Should().Be(dentro);

    [Theory]
    [InlineData(SituacaoDoAgendamento.Agendado, true, "(11) 98765-4321", MotivoSemWhatsApp.Nenhum)]
    [InlineData(SituacaoDoAgendamento.Agendado, false, "(11) 98765-4321", MotivoSemWhatsApp.SemConsentimento)]
    [InlineData(SituacaoDoAgendamento.Agendado, true, "(11) 3456-7890", MotivoSemWhatsApp.SemCelular)]
    [InlineData(SituacaoDoAgendamento.Agendado, true, null, MotivoSemWhatsApp.SemCelular)]
    [InlineData(SituacaoDoAgendamento.Confirmado, true, "(11) 98765-4321", MotivoSemWhatsApp.JaConfirmado)]
    [InlineData(SituacaoDoAgendamento.Cancelado, true, "(11) 98765-4321", MotivoSemWhatsApp.NaoEstaAberto)]
    public void Recebe_so_quem_consentiu_tem_celular_e_ainda_nao_confirmou(SituacaoDoAgendamento s, bool consente, string? telefone, MotivoSemWhatsApp esperado) =>
        RegraDaConfirmacaoPorWhatsApp.QuemRecebe(s, consente, telefone).Should().Be(esperado);

    [Fact]
    public void Remarcar_muda_a_chave_e_o_horario_novo_pede_confirmacao_nova()
    {
        var id = Guid.NewGuid();
        RegraDaConfirmacaoPorWhatsApp.Chave(id, new DateOnly(2026, 11, 13), new TimeOnly(9, 0))
            .Should().NotBe(RegraDaConfirmacaoPorWhatsApp.Chave(id, new DateOnly(2026, 11, 13), new TimeOnly(9, 30)));
        RegraDaConfirmacaoPorWhatsApp.Chave(id, new DateOnly(2026, 11, 13), new TimeOnly(9, 0)).Length.Should().BeLessThanOrEqualTo(MensagemDeWhatsApp.ChaveMaxima);
    }

    [Fact]
    public void A_mensagem_leva_so_o_primeiro_nome()
    {
        RegraDaConfirmacaoPorWhatsApp.PrimeiroNome("Maria Exemplo da Silva").Should().Be("Maria");
        var texto = ModelosDoWhatsApp.TextoPreenchido(ModelosDoWhatsApp.Confirmacao,
            new CDML.Aplicacao.Portas.HorarioNaMensagem("Maria", "Clínica Exemplo", "Dra. Exemplo", new DateOnly(2026, 11, 13), new TimeOnly(9, 0)));
        texto.Should().Be("Olá, Maria! Seu horário na Clínica Exemplo com Dra. Exemplo está marcado para sexta-feira, 13/11, às 09:00. Você confirma a presença? Se precisar remarcar ou cancelar, toque no botão e a recepção cuida do seu pedido.");
    }

    [Theory]
    [InlineData(19, 30)]
    [InlineData(6, 30)]
    [InlineData(10, 15)]
    public void Hora_fora_da_janela_ou_quebrada_e_recusada(int h, int m)
    {
        var c = ConfiguracaoDoWhatsApp.Padrao();
        var agir = () => c.Definir(true, new TimeOnly(h, m), false, new Autor(null, "Gestora Exemplo"), Agora);
        agir.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("hora");
    }

    [Fact]
    public void Status_so_avancam_e_o_mesmo_status_de_novo_nao_muda_nada()
    {
        var m = Nova();
        m.RegistrarAceite("wamid.A", Agora);
        m.AplicarStatus("read", Agora.AddMinutes(2), "wamid.A", null).Should().BeTrue();
        m.AplicarStatus("delivered", Agora.AddMinutes(1), "wamid.A", null).Should().BeFalse("entregue depois de lida não regride");
        m.AplicarStatus("read", Agora.AddMinutes(2), "wamid.A", null).Should().BeFalse("a reentrega do mesmo status não faz nada");
        m.AplicarStatus("failed", Agora.AddMinutes(3), "wamid.A", "erro").Should().BeFalse("o que já foi lido não falha depois");
        m.Situacao.Should().Be(SituacaoDaMensagem.Lida);
    }

    [Fact]
    public void Um_status_da_Meta_resolve_o_nao_sei_sem_reenviar()
    {
        var m = Nova();
        m.RegistrarSemConfirmacao("Sem resposta da Meta.");
        m.Situacao.Should().Be(SituacaoDaMensagem.SemConfirmacao);
        m.AplicarStatus("delivered", Agora, "wamid.B", null).Should().BeTrue();
        (m.Situacao, m.IdNaMeta, m.Motivo).Should().Be((SituacaoDaMensagem.Entregue, "wamid.B", (string?)null));
    }

    [Fact]
    public void So_a_primeira_resposta_vale()
    {
        var m = Nova();
        m.RegistrarAceite("wamid.C", Agora);
        m.RegistrarResposta(RespostaDoPaciente.Confirmou, Agora).Should().BeTrue();
        m.RegistrarResposta(RespostaDoPaciente.PediuRemarcar, Agora).Should().BeFalse();
        (m.Resposta, m.Situacao).Should().Be((RespostaDoPaciente.Confirmou, SituacaoDaMensagem.Lida));
    }

    [Fact]
    public void Arquivo_nunca_vira_enviada()
    {
        var m = Nova();
        m.RegistrarGravadaEmArquivo("arquivo:x.json", Agora);
        m.AplicarStatus("delivered", Agora, null, null).Should().BeFalse();
        m.Situacao.Should().Be(SituacaoDaMensagem.GravadaEmArquivo);
        MensagemDeWhatsApp.Rotulo(m.Situacao).Should().Contain("não enviada");
    }

    [Theory]
    [InlineData(FinalidadeDaMensagem.ConfirmacaoDeHorario, "Confirmo", RespostaDoPaciente.Confirmou)]
    [InlineData(FinalidadeDaMensagem.ConfirmacaoDeHorario, " confirmo ", RespostaDoPaciente.Confirmou)]
    [InlineData(FinalidadeDaMensagem.ConfirmacaoDeHorario, "Preciso remarcar", RespostaDoPaciente.PediuRemarcar)]
    [InlineData(FinalidadeDaMensagem.ConfirmacaoDeHorario, "Preciso cancelar", RespostaDoPaciente.PediuCancelar)]
    [InlineData(FinalidadeDaMensagem.ConfirmacaoDeHorario, "Quero o horário", RespostaDoPaciente.Nenhuma)]
    [InlineData(FinalidadeDaMensagem.OfertaDeVaga, "Quero o horário", RespostaDoPaciente.AceitouVaga)]
    [InlineData(FinalidadeDaMensagem.OfertaDeVaga, "Não posso", RespostaDoPaciente.RecusouVaga)]
    public void O_botao_quer_dizer_o_que_a_finalidade_diz(FinalidadeDaMensagem f, string botao, RespostaDoPaciente esperado) =>
        ModelosDoWhatsApp.Interpretar(f, botao).Should().Be(esperado);

    [Fact]
    public void O_modelo_de_confirmacao_oferece_confirmar_remarcar_e_cancelar() =>
        ModelosDoWhatsApp.Confirmacao.Botoes.Should().Equal("Confirmo", "Preciso remarcar", "Preciso cancelar");

    [Fact]
    public void Pedido_de_remarcar_ou_cancelar_so_fecha_mudando_a_agenda_ou_mantendo_e_uma_vez_so()
    {
        var m = Nova();
        var pedido = MensagemRecebidaDoWhatsApp.Registrar("wamid.P1", "5511987654321", TipoDaMensagemRecebida.Botao, "Preciso cancelar", Agora, m, null,
            RespostaDoPaciente.PediuCancelar, "Pediu para cancelar.", true);
        pedido.EhPedidoDoHorario.Should().BeTrue();
        var lerComoLido = () => pedido.Resolver(Autor.Sistema, Agora);
        lerComoLido.Should().Throw<RegraVioladaException>().WithMessage("*pedido do paciente*");
        var desfechoInvalido = () => pedido.Fechar(DesfechoDoPedido.Lida, Autor.Sistema, Agora);
        desfechoInvalido.Should().Throw<ArgumentOutOfRangeException>();

        pedido.Fechar(DesfechoDoPedido.HorarioCancelado, new Autor(null, "Joana Recepção"), Agora);
        (pedido.Pendente, pedido.Desfecho, pedido.ResolvidaPorNome).Should().Be((false, DesfechoDoPedido.HorarioCancelado, "Joana Recepção"));
        var deNovo = () => pedido.Fechar(DesfechoDoPedido.Mantido, Autor.Sistema, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("Já resolvida por Joana Recepção.");

        var texto = MensagemRecebidaDoWhatsApp.Registrar("wamid.P2", "5511987654321", TipoDaMensagemRecebida.Texto, "Posso levar acompanhante?", Agora, null, null,
            RespostaDoPaciente.Nenhuma, "Mensagem do paciente.", true);
        texto.EhPedidoDoHorario.Should().BeFalse();
        var fecharTexto = () => texto.Fechar(DesfechoDoPedido.Mantido, Autor.Sistema, Agora);
        fecharTexto.Should().Throw<RegraVioladaException>();
        texto.Resolver(Autor.Sistema, Agora);
        texto.Desfecho.Should().Be(DesfechoDoPedido.Lida);
    }

    private static MensagemDeWhatsApp Nova() => MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConfirmacaoDeHorario, "conf-teste", "cdml_confirmacao_de_horario",
        "5511987654321", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 11, 13), new TimeOnly(9, 0), Autor.Sistema, Agora);
}
