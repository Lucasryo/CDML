using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras do pré-atendimento, sem banco (dados fictícios): o estado de cada horário na tela de confirmações (só pelo
/// WhatsApp, decisão do dono de 15/11/2026: nada de fila de ligações), o progresso e o que falta na ficha; quando o horário
/// precisa de autorização (pelo cadastro do convênio), o estado dela, a urgência e o que vai para a guia; a ligação recebida.
/// Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class RegrasDoPreAtendimentoTests
{
    private static readonly Autor Recepcionista = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Sexta = new(2026, 11, 13);
    private const string Ultrassom = "40901122";

    private static HorarioNaConfirmacao Horario(SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, SituacaoDaMensagem? mensagem = null,
        RespostaDoPaciente pedido = RespostaDoPaciente.Nenhuma, MotivoSemWhatsApp sem = MotivoSemWhatsApp.Nenhum, bool ligado = true, bool vaiSair = false) =>
        new(situacao, mensagem, pedido, sem, ligado, vaiSair);

    private static ConvenioDeFaturamento Convenio(ExigenciaDeAutorizacao exige, params string[] codigos) =>
        ConvenioDeFaturamento.Criar(Guid.NewGuid(), "300009", 30, 30, exige, codigos, Guid.NewGuid(), Agora);

    private static Agendamento Marcado(Guid? convenio, DateOnly? data = null, string? codigo = Ultrassom) =>
        Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), data ?? Sexta, new TimeOnly(9, 0), 20, TipoDeAgendamento.Exame, convenio, false, codigo, null, Recepcionista, Agora);

    // ───────────── Confirmações (só pelo WhatsApp) ─────────────

    [Theory]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.Entregue, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.SemResposta)]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.Lida, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.SemResposta)]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.Falhou, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.NaoEnviada)]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.SemConfirmacao, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.NaoSei)]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.GravadaEmArquivo, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.SoEmArquivo)]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.Lida, RespostaDoPaciente.PediuCancelar, EstadoDaConfirmacao.PediuCancelar)]
    [InlineData(SituacaoDoAgendamento.Agendado, SituacaoDaMensagem.Lida, RespostaDoPaciente.PediuRemarcar, EstadoDaConfirmacao.PediuRemarcar)]
    [InlineData(SituacaoDoAgendamento.Confirmado, SituacaoDaMensagem.Lida, RespostaDoPaciente.PediuCancelar, EstadoDaConfirmacao.PediuCancelar)]
    [InlineData(SituacaoDoAgendamento.Confirmado, SituacaoDaMensagem.Lida, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.Confirmado)]
    [InlineData(SituacaoDoAgendamento.Cancelado, SituacaoDaMensagem.Lida, RespostaDoPaciente.PediuCancelar, EstadoDaConfirmacao.Cancelado)]
    [InlineData(SituacaoDoAgendamento.Chegou, null, RespostaDoPaciente.Nenhuma, EstadoDaConfirmacao.ForaDaFila)]
    public void O_estado_diz_o_que_a_mensagem_fez_e_o_pedido_aberto_vem_antes(SituacaoDoAgendamento s, SituacaoDaMensagem? m, RespostaDoPaciente pedido,
        EstadoDaConfirmacao esperado) =>
        RegrasDaConfirmacao.Estado(Horario(s, m, pedido)).Should().Be(esperado);

    [Fact]
    public void Sem_mensagem_diz_por_que_e_com_o_envio_desligado_ninguem_aparece_como_aguardando()
    {
        RegrasDaConfirmacao.Estado(Horario(sem: MotivoSemWhatsApp.SemConsentimento)).Should().Be(EstadoDaConfirmacao.SemConsentimento);
        RegrasDaConfirmacao.Estado(Horario(sem: MotivoSemWhatsApp.SemCelular)).Should().Be(EstadoDaConfirmacao.SemCelular);
        RegrasDaConfirmacao.Estado(Horario(sem: MotivoSemWhatsApp.SemConsentimento, ligado: false)).Should()
            .Be(EstadoDaConfirmacao.SemConsentimento, "o motivo da ficha vale mesmo desligado: é o que a secretária completa");
        RegrasDaConfirmacao.Estado(Horario(ligado: false, vaiSair: true)).Should().Be(EstadoDaConfirmacao.EnvioDesligado, "desligado, nada vai sair: a tela não promete");
        RegrasDaConfirmacao.Estado(Horario(vaiSair: true)).Should().Be(EstadoDaConfirmacao.VaiSair);
        RegrasDaConfirmacao.Estado(Horario()).Should().Be(EstadoDaConfirmacao.NaoSaiu);
        RegrasDaConfirmacao.Estado(Horario(SituacaoDoAgendamento.Confirmado, ligado: false)).Should().Be(EstadoDaConfirmacao.Confirmado);
        RegrasDaConfirmacao.Estado(Horario(mensagem: SituacaoDaMensagem.Lida) with { Respondeu = RespostaDoPaciente.PediuCancelar }).Should()
            .Be(EstadoDaConfirmacao.Mantido, "pediu, a recepção falou e manteve: não é \"sem resposta\" nem confirmado");
    }

    [Fact]
    public void Os_grupos_separam_o_que_pede_a_secretaria_do_que_so_espera()
    {
        RegrasDaConfirmacao.Grupo(EstadoDaConfirmacao.PediuCancelar).Should().Be(GrupoDaConfirmacao.Pedido);
        RegrasDaConfirmacao.Grupo(EstadoDaConfirmacao.SemResposta).Should().Be(GrupoDaConfirmacao.Aguardando);
        RegrasDaConfirmacao.Grupo(EstadoDaConfirmacao.VaiSair).Should().Be(GrupoDaConfirmacao.Aguardando);
        foreach (var e in new[] { EstadoDaConfirmacao.NaoSei, EstadoDaConfirmacao.NaoEnviada, EstadoDaConfirmacao.SemConsentimento, EstadoDaConfirmacao.SemCelular,
                     EstadoDaConfirmacao.NaoSaiu, EstadoDaConfirmacao.EnvioDesligado, EstadoDaConfirmacao.SoEmArquivo })
        {
            RegrasDaConfirmacao.Grupo(e).Should().Be(GrupoDaConfirmacao.NaoRecebeu, e.ToString());
        }

        Enum.GetValues<EstadoDaConfirmacao>().Select(RegrasDaConfirmacao.Explicacao).Should()
            .NotContain(t => t.Contains("ligue", StringComparison.OrdinalIgnoreCase) || t.Contains("ligar para confirmar", StringComparison.OrdinalIgnoreCase),
                "a clínica não liga para confirmar (decisão do dono, 15/11/2026)");
        RegrasDaConfirmacao.Rotulo(EstadoDaConfirmacao.NaoSei).Should().NotBe(RegrasDaConfirmacao.Rotulo(EstadoDaConfirmacao.NaoEnviada), "\"não sei\" não é \"não enviada\"");
    }

    [Fact]
    public void Progresso_conta_confirmados_e_quem_ja_chegou_e_ignora_cancelados()
    {
        RegrasDaConfirmacao.Progresso([SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.Cancelado])
            .Should().Be((2, 3));
    }

    [Fact]
    public void A_ficha_a_completar_pede_o_consentimento_do_whatsapp_para_deixar_a_confirmacao_automatica_pronta()
    {
        RegrasDaConfirmacao.ACompletar(true, true, "(11) 98765-4321", null, true).Should().BeEmpty();
        RegrasDaConfirmacao.ACompletar(false, false, "(11) 3333-4444", null, false).Should()
            .Equal("CPF", "data de nascimento", "um celular", "se aceita receber a confirmação pelo WhatsApp");
        RegrasDaConfirmacao.ACompletar(true, true, "(11) 3333-4444", "(11) 98765-4321", true).Should().BeEmpty("o outro telefone é celular");
    }

    // ───────────── Autorização prévia ─────────────

    [Fact]
    public void Quem_decide_se_precisa_de_autorizacao_e_o_cadastro_do_convenio()
    {
        RegrasDaAutorizacaoPrevia.Exige(Convenio(ExigenciaDeAutorizacao.Nunca), Ultrassom).Should().BeFalse();
        RegrasDaAutorizacaoPrevia.Exige(Convenio(ExigenciaDeAutorizacao.Sempre), null).Should().BeTrue("sempre pede, mesmo sem código");
        RegrasDaAutorizacaoPrevia.Exige(Convenio(ExigenciaDeAutorizacao.SoNosProcedimentos, Ultrassom), "40.901.122").Should().BeTrue();
        RegrasDaAutorizacaoPrevia.Exige(Convenio(ExigenciaDeAutorizacao.SoNosProcedimentos, Ultrassom), "10101012").Should().BeFalse();
        RegrasDaAutorizacaoPrevia.Exige(Convenio(ExigenciaDeAutorizacao.SoNosProcedimentos, Ultrassom), null).Should().BeFalse();
        RegrasDaAutorizacaoPrevia.Exige(null, Ultrassom).Should().BeFalse("particular não pede");
        RegrasDaAutorizacaoPrevia.CodigoDoHorario(TipoDeAgendamento.Consulta, null, "10101012").Should().Be("10101012", "a consulta usa o código da agenda, como na guia");
        RegrasDaAutorizacaoPrevia.CodigoDoHorario(TipoDeAgendamento.Exame, null, "10101012").Should().BeNull();
    }

    [Fact]
    public void Pedir_responder_e_o_estado_que_a_fila_mostra()
    {
        var convenio = Guid.NewGuid();
        var a = Marcado(convenio);
        RegrasDaAutorizacaoPrevia.Estado(null, convenio, a.Data).Should().Be(EstadoDaAutorizacaoPrevia.APedir);
        var r = AutorizacaoDoAgendamento.Pedir(a, Ultrassom, "PR-001", Recepcionista, Agora);
        RegrasDaAutorizacaoPrevia.Estado(r, convenio, a.Data).Should().Be(EstadoDaAutorizacaoPrevia.Aguardando);
        RegrasDaAutorizacaoPrevia.Estado(r, Guid.NewGuid(), a.Data).Should().Be(EstadoDaAutorizacaoPrevia.APedir, "o paciente trocou de convênio: o pedido antigo não vale");

        r.Negar(a, "Falta o pedido médico", Recepcionista, Agora);
        RegrasDaAutorizacaoPrevia.Estado(r, convenio, a.Data).Should().Be(EstadoDaAutorizacaoPrevia.Negada);
        r.PedirDeNovo(a, "PR-002", Recepcionista, Agora);
        (r.Pedidos, r.MotivoDaNegativa, r.Protocolo).Should().Be((2, (string?)null, "PR-002"));

        var semSenha = () => r.Autorizar(a, " ", Hoje, null, Recepcionista, Agora);
        semSenha.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("senha");
        var antesDoDia = () => r.Autorizar(a, "S123", Hoje, Hoje, Recepcionista, Agora);
        antesDoDia.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("validade");
        r.Autorizar(a, "S123", Hoje, Sexta, Recepcionista, Agora);
        RegrasDaAutorizacaoPrevia.Estado(r, convenio, a.Data).Should().Be(EstadoDaAutorizacaoPrevia.Autorizada);
        RegrasDaAutorizacaoPrevia.ParaAGuia(r, convenio, a.Data).Should().BeSameAs(r);

        // Remarcado para depois da validade: a senha não serve mais para a guia.
        a.Remarcar(Sexta.AddDays(3), new TimeOnly(9, 0), 20, false);
        RegrasDaAutorizacaoPrevia.Estado(r, convenio, a.Data).Should().Be(EstadoDaAutorizacaoPrevia.VenceAntesDoDia);
        RegrasDaAutorizacaoPrevia.ParaAGuia(r, convenio, a.Data).Should().BeNull();
    }

    [Fact]
    public void Particular_e_horario_que_ja_passou_nao_tem_autorizacao_a_trabalhar()
    {
        var particular = () => AutorizacaoDoAgendamento.Pedir(Marcado(null), null, null, Recepcionista, Agora);
        particular.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("convenio");
        var cancelado = Marcado(Guid.NewGuid());
        cancelado.Cancelar("O paciente pediu", Recepcionista, Agora);
        var depois = () => AutorizacaoDoAgendamento.Pedir(cancelado, Ultrassom, null, Recepcionista, Agora);
        depois.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("situacao");
    }

    [Fact]
    public void Urgente_e_o_que_pede_acao_a_ate_tres_dias_do_atendimento()
    {
        RegrasDaAutorizacaoPrevia.Urgente(EstadoDaAutorizacaoPrevia.APedir, Hoje.AddDays(RegrasDaAutorizacaoPrevia.DiasDeAlerta), Hoje).Should().BeTrue();
        RegrasDaAutorizacaoPrevia.Urgente(EstadoDaAutorizacaoPrevia.Aguardando, Hoje.AddDays(4), Hoje).Should().BeFalse();
        RegrasDaAutorizacaoPrevia.Urgente(EstadoDaAutorizacaoPrevia.Autorizada, Hoje, Hoje).Should().BeFalse();
        RegrasDaAutorizacaoPrevia.Prazo(Hoje, Hoje).Should().Be("hoje");
        RegrasDaAutorizacaoPrevia.Prazo(Sexta, Hoje).Should().Be("amanhã");
        RegrasDaAutorizacaoPrevia.Prazo(Hoje.AddDays(5), Hoje).Should().Be("em 5 dias");
    }

    // ───────────── Ligação recebida ─────────────

    [Fact]
    public void Ligacao_guarda_o_motivo_e_outro_pede_a_anotacao()
    {
        var l = LigacaoRecebida.Registrar(null, MotivoDaLigacao.Informacao, Guid.NewGuid(), "  Quer saber o endereço  ", Recepcionista, Agora);
        (l.PacienteId, l.Motivo, l.Observacao, l.RegistradaPorNome).Should().Be(((Guid?)null, MotivoDaLigacao.Informacao, "Quer saber o endereço", "Joana Recepção"));
        var outro = () => LigacaoRecebida.Registrar(Guid.NewGuid(), MotivoDaLigacao.Outro, null, null, Recepcionista, Agora);
        outro.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("observacao");
        var longa = () => LigacaoRecebida.Registrar(null, MotivoDaLigacao.Recado, null, new string('x', 201), Recepcionista, Agora);
        longa.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("observacao");
        typeof(LigacaoRecebida).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Telefone", StringComparison.Ordinal), "o número que ligou não é guardado (LGPD)");
    }
}
