using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras do pré-atendimento, sem banco (dados fictícios): o estado e a ordem da central de confirmação, a próxima tentativa,
/// o roteiro da ligação e o que falta na ficha; quando o horário precisa de autorização (pelo cadastro do convênio), o estado
/// dela, a urgência e o que vai para a guia; a ligação recebida. Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class RegrasDoPreAtendimentoTests
{
    private static readonly Autor Recepcionista = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Sexta = new(2026, 11, 13);
    private const string Ultrassom = "40901122";

    private static HorarioParaConfirmar Horario(SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, int hora = 9, bool primeiraVez = false, int faltas = 0,
        bool telefone = true, SituacaoDaMensagem? whatsApp = null, RespostaDoPaciente resposta = RespostaDoPaciente.Nenhuma, params TentativaDeContato[] tentativas) =>
        new(situacao, new TimeOnly(hora, 0), primeiraVez, faltas, telefone, whatsApp, resposta, tentativas);

    private static TentativaDeContato Tentativa(ResultadoDoContato r, int minutosAtras) => new(r, MeioDoContato.Telefone, Agora.AddMinutes(-minutosAtras));

    private static ConvenioDeFaturamento Convenio(ExigenciaDeAutorizacao exige, params string[] codigos) =>
        ConvenioDeFaturamento.Criar(Guid.NewGuid(), "300009", 30, 30, exige, codigos, Guid.NewGuid(), Agora);

    private static Agendamento Marcado(Guid? convenio, DateOnly? data = null, string? codigo = Ultrassom) =>
        Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), data ?? Sexta, new TimeOnly(9, 0), 20, TipoDeAgendamento.Exame, convenio, false, codigo, null, Recepcionista, Agora);

    // ───────────── Central de confirmação ─────────────

    [Fact]
    public void O_estado_segue_as_tentativas_e_o_que_o_whatsapp_contou()
    {
        RegrasDaConfirmacao.Estado(Horario(), Agora).Should().Be(EstadoDaConfirmacao.ALigar);
        RegrasDaConfirmacao.Estado(Horario(SituacaoDoAgendamento.Confirmado), Agora).Should().Be(EstadoDaConfirmacao.Confirmado);
        RegrasDaConfirmacao.Estado(Horario(SituacaoDoAgendamento.Cancelado), Agora).Should().Be(EstadoDaConfirmacao.Desmarcou);
        RegrasDaConfirmacao.Estado(Horario(SituacaoDoAgendamento.Chegou), Agora).Should().Be(EstadoDaConfirmacao.ForaDaFila);
        RegrasDaConfirmacao.Estado(Horario(resposta: RespostaDoPaciente.PediuRemarcar, whatsApp: SituacaoDaMensagem.Lida), Agora).Should().Be(EstadoDaConfirmacao.PediuRemarcar);
        RegrasDaConfirmacao.Estado(Horario(tentativas: Tentativa(ResultadoDoContato.PediuParaRemarcar, 5)), Agora).Should().Be(EstadoDaConfirmacao.PediuRemarcar);
        RegrasDaConfirmacao.Estado(Horario(tentativas: Tentativa(ResultadoDoContato.NumeroErrado, 5)), Agora).Should().Be(EstadoDaConfirmacao.SemContato);
        RegrasDaConfirmacao.Estado(Horario(telefone: false), Agora).Should().Be(EstadoDaConfirmacao.SemContato, "sem telefone e sem WhatsApp, não há como ligar");

        var recente = Horario(tentativas: Tentativa(ResultadoDoContato.NaoAtendeu, 30));
        RegrasDaConfirmacao.Estado(recente, Agora).Should().Be(EstadoDaConfirmacao.Aguardando);
        RegrasDaConfirmacao.ProximaTentativa(recente).Should().Be(Agora.AddMinutes(90), "duas horas depois da última tentativa sem resposta");
        RegrasDaConfirmacao.Estado(Horario(tentativas: Tentativa(ResultadoDoContato.DeixouRecado, 150)), Agora).Should().Be(EstadoDaConfirmacao.LigarDeNovo);
        RegrasDaConfirmacao.Estado(Horario(tentativas: [Tentativa(ResultadoDoContato.NaoAtendeu, 400), Tentativa(ResultadoDoContato.NaoAtendeu, 250), Tentativa(ResultadoDoContato.DeixouRecado, 130)]), Agora)
            .Should().Be(EstadoDaConfirmacao.SemContato, $"{RegrasDaConfirmacao.TentativasMaximas} tentativas sem resposta esgotam");
    }

    [Fact]
    public void Liga_primeiro_quem_pediu_remarcar_depois_a_primeira_vez_e_quem_falta_e_entre_iguais_o_horario_mais_cedo()
    {
        var itens = new (string Nome, HorarioParaConfirmar H)[]
        {
            ("comum cedo", Horario(hora: 8)),
            ("comum tarde", Horario(hora: 15)),
            ("faltou uma", Horario(hora: 16, faltas: 1)),
            ("primeira vez", Horario(hora: 17, primeiraVez: true)),
            ("pediu remarcar", Horario(hora: 18, resposta: RespostaDoPaciente.PediuRemarcar, whatsApp: SituacaoDaMensagem.Lida)),
            ("confirmado", Horario(SituacaoDoAgendamento.Confirmado, hora: 7)),
            ("tentar mais tarde", Horario(hora: 7, tentativas: Tentativa(ResultadoDoContato.NaoAtendeu, 10))),
        };
        itens.OrderBy(i => RegrasDaConfirmacao.Ordem(i.H, Agora)).Select(i => i.Nome).Should()
            .Equal("pediu remarcar", "primeira vez", "faltou uma", "comum cedo", "comum tarde", "tentar mais tarde", "confirmado");
        RegrasDaConfirmacao.PorQueLigarPrimeiro(Horario(primeiraVez: true, faltas: 1, whatsApp: SituacaoDaMensagem.Entregue)).Should()
            .Equal("Primeira vez na clínica", "1 falta", "Não respondeu ao WhatsApp");
        RegrasDaConfirmacao.PorQueLigarPrimeiro(Horario(whatsApp: SituacaoDaMensagem.Falhou)).Should().Equal("O WhatsApp não chegou");
    }

    [Fact]
    public void Progresso_conta_confirmados_e_quem_ja_chegou_e_ignora_cancelados()
    {
        RegrasDaConfirmacao.Progresso([SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.Cancelado])
            .Should().Be((2, 3));
    }

    [Fact]
    public void Roteiro_traz_o_horario_o_que_trazer_o_preparo_a_autorizacao_e_o_que_falta_na_ficha()
    {
        var roteiro = RegrasDaConfirmacao.Roteiro(new DadosDoRoteiro("Lia Exemplo Torres", null, "Dra. Exemplo", "Ultrassom de abdome", Sexta, new TimeOnly(8, 20), "Convênio Alfa",
            true, "Jejum de 8 horas.", EstadoDaAutorizacaoPrevia.Aguardando, ["CPF", "um celular"]), 14);
        roteiro.Should().HaveCount(6);
        roteiro[0].Should().Be("Boa tarde, aqui é da recepção da clínica. Falo com Lia?");
        roteiro[1].Should().Be("Estou ligando para confirmar ultrassom de abdome com Dra. Exemplo sexta-feira, 13/11, às 08:20.");
        roteiro[2].Should().Contain("primeira vez").And.Contain("carteirinha do Convênio Alfa");
        roteiro[3].Should().Be("Preparo: Jejum de 8 horas.");
        roteiro[4].Should().Contain("já foi pedida");
        roteiro[5].Should().Be("Aproveite para completar a ficha: CPF e um celular.");

        var menor = RegrasDaConfirmacao.Roteiro(new DadosDoRoteiro("Davi Exemplo", "Clara Exemplo", "Dra. Exemplo", "Consulta", Sexta, new TimeOnly(9, 0), null, false, null, null, []), 9);
        menor.Should().Equal("Bom dia, aqui é da recepção da clínica. Falo com Clara Exemplo, responsável por Davi?",
            "Estou ligando para confirmar consulta com Dra. Exemplo sexta-feira, 13/11, às 09:00.");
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
