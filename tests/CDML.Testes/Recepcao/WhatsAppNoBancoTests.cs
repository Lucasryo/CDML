using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A confirmação por WhatsApp sobre o motor e um PostgreSQL de verdade, com a porta do WhatsApp de mentira (nenhuma chamada à
/// Meta). Hoje é quinta, 12/11/2026, 10h: a confirmação de hoje pergunta pelos horários de sexta, 13/11. Dados fictícios.
/// </summary>
public class WhatsAppNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
        PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ListaDeEspera,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid ComWhatsApp, Guid SemConsentimento, Guid SoFixo);

    private static DadosDoPaciente Paciente(string nome, string cpf, string telefone, bool consenteWhatsApp) =>
        new(nome, null, new DateOnly(1980, 3, 14), cpf, SexoDoPaciente.Feminino, telefone, null, null, null, consenteWhatsApp, false, false,
            consenteWhatsApp ? "Ficha assinada na recepção" : null, null, null, null, null, null);

    private static async Task<Cenario> CenarioAsync(bool ligar = true)
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null,
            NomeDaClinica: "Clínica Exemplo"))).Sucesso.Should().BeTrue();
        var prof = await a.Servico<CDML.Aplicacao.Faturamento.IServicoDeCadastrosDoFaturamento>()
            .CriarProfissionalAsync(new CDML.Aplicacao.Faturamento.DadosDoProfissional("Dra. Exemplo Zap", "CRM", "654322", "SP", "225125", "Cardiologia"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        if (ligar)
        {
            (await a.Servico<IServicoDoWhatsApp>().SalvarAsync(new DadosDoWhatsApp(true, new TimeOnly(10, 0), true))).Sucesso.Should().BeTrue();
        }

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 6).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var pacientes = a.Servico<IServicoDePacientes>();
        var com = await pacientes.CadastrarAsync(Paciente("Maria Exemplo Zap", RecepcaoNoBancoTests.Cpf("418237466"), "(11) 98765-4321", true));
        var sem = await pacientes.CadastrarAsync(Paciente("João Exemplo Sem", RecepcaoNoBancoTests.Cpf("418237467"), "(11) 98765-1111", false));
        var fixo = await pacientes.CadastrarAsync(Paciente("Ana Exemplo Fixo", RecepcaoNoBancoTests.Cpf("418237468"), "(11) 3456-7890", true));
        com.Sucesso.Should().BeTrue(com.Mensagem);
        sem.Sucesso.Should().BeTrue(sem.Mensagem);
        fixo.Sucesso.Should().BeTrue(fixo.Mensagem);
        return new Cenario(a, prof.Valor, com.Valor, sem.Valor, fixo.Valor);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, Guid paciente, DateOnly dia, int hora, int minuto = 0)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, c.Profissional, dia, new TimeOnly(hora, minuto), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<ResumoDaConfirmacao> RodarAsync(Cenario c) => c.A.Servico<ExecutorDaConfirmacaoPorWhatsApp>().ExecutarAsync();

    [FatoComBanco]
    public async Task So_recebe_quem_consentiu_e_tem_celular_com_o_minimo_e_uma_vez_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);
        await MarcarAsync(c, c.SemConsentimento, Sexta, 10);
        await MarcarAsync(c, c.SoFixo, Sexta, 11);
        await MarcarAsync(c, c.ComWhatsApp, new DateOnly(2026, 11, 16), 9); // segunda: não é amanhã

        var r1 = await RodarAsync(c);
        var r2 = await RodarAsync(c);

        (r1.Enviadas, r2.Enviadas).Should().Be((1, 0));
        var (_, pedido) = a.WhatsApp.Pedidos.Should().ContainSingle().Subject;
        pedido.Para.Should().Be("5511987654321");
        pedido.Horario.Should().Be(new HorarioNaMensagem("Maria", "Clínica Exemplo", "Dra. Exemplo Zap", Sexta, new TimeOnly(9, 0)));
        var m = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();
        (m.AgendamentoId, m.Situacao, m.TelefoneMascarado).Should().Be((ag, SituacaoDaMensagem.Enviada, "+55 (11) 9****-4321"));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "whatsapp.confirmacao.enviada" && x.UsuarioNome == Autor.Sistema.Nome)).Should().Be(1);

        var dia = await a.Servico<IServicoDoWhatsApp>().ConfirmacoesAsync(Sexta);
        dia.Itens.Select(i => i.SemEnvio).Should().BeEquivalentTo(new string?[] { null, "Sem consentimento para WhatsApp", "Sem celular válido no cadastro" });
    }

    [FatoComBanco]
    public async Task Nada_sai_sem_a_clinica_ligar_em_dia_nao_util_nem_fora_da_hora()
    {
        var c = await CenarioAsync(ligar: false);
        await using var a = c.A;
        await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);

        (await RodarAsync(c)).PorQueNada.Should().Contain("não ligou");

        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDoWhatsApp>().SalvarAsync(new DadosDoWhatsApp(true, new TimeOnly(11, 0), false))).Sucesso.Should().BeTrue();
        (await RodarAsync(c)).PorQueNada.Should().Be("Fora da janela de envio.");

        a.Relogio.Hoje = new DateOnly(2026, 11, 14); // sábado
        (await RodarAsync(c)).PorQueNada.Should().Be("Hoje não é dia útil.");
        a.WhatsApp.Pedidos.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Recusa_da_Meta_fica_com_o_motivo_e_nao_sei_nunca_e_reenviado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag1 = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);
        a.WhatsApp.Responder = _ => new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "A Meta demorou demais para responder.");

        (await RodarAsync(c)).SemConfirmacao.Should().Be(1);
        a.WhatsApp.Responder = _ => null!;
        await RodarAsync(c);

        a.WhatsApp.Pedidos.Should().HaveCount(1, "o que não se sabe nunca é reenviado sozinho");
        var m = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();
        m.Situacao.Should().Be(SituacaoDaMensagem.SemConfirmacao);
        (await a.Servico<IServicoDoWhatsApp>().SelosAsync([ag1]))[ag1].Texto.Should().Be("WhatsApp sem confirmação");

        // O status que a Meta manda depois, pela chave (biz_opaque_callback_data), resolve o "não sei".
        await a.Servico<ProcessadorDoWebhookDoWhatsApp>().ProcessarAsync(new LoteDoWebhookDoWhatsApp(
            [new StatusDoWhatsApp("wamid.TARDE", "delivered", DateTimeOffset.Now, m.ChaveDeIdempotencia, null)], []));
        var depois = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();
        (depois.Situacao, depois.IdNaMeta).Should().Be((SituacaoDaMensagem.Entregue, "wamid.TARDE"));

        // Recusa: outro horário, o motivo da Meta fica.
        await MarcarAsync(c, c.ComWhatsApp, Sexta, 14);
        a.WhatsApp.Responder = _ => new RespostaDoWhatsApp(DesfechoExterno.Recusado, null, "código 131026: o número não recebe WhatsApp.");
        (await RodarAsync(c)).Recusadas.Should().Be(1);
        (await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync(x => x.Situacao == SituacaoDaMensagem.Falhou)).Motivo.Should().Contain("131026");
    }

    [FatoComBanco]
    public async Task Envio_interrompido_no_meio_vira_sem_confirmacao_e_nao_e_reenviado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);
        var banco = a.Banco();
        {
            banco.Add(MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConfirmacaoDeHorario, RegraDaConfirmacaoPorWhatsApp.Chave(ag, Sexta, new TimeOnly(9, 0)),
                "cdml_confirmacao_de_horario", "5511987654321", ag, c.ComWhatsApp, c.Profissional, null, Sexta, new TimeOnly(9, 0), Autor.Sistema, a.Relogio.Agora.AddHours(-1)));
            await banco.SaveChangesAsync();
        }

        var r = await RodarAsync(c);

        (r.Interrompidas, r.Enviadas).Should().Be((1, 0));
        a.WhatsApp.Pedidos.Should().BeEmpty();
        (await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync()).Situacao.Should().Be(SituacaoDaMensagem.SemConfirmacao);
    }

    [FatoComBanco]
    public async Task Confirmo_confirma_pelo_paciente_e_o_mesmo_evento_duas_vezes_nao_faz_duas_coisas()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);
        await RodarAsync(c);
        var m = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();
        var lote = new LoteDoWebhookDoWhatsApp(
            [new StatusDoWhatsApp(m.IdNaMeta!, "delivered", DateTimeOffset.Now, m.ChaveDeIdempotencia, null)],
            [new RecebidaDoWhatsApp("wamid.RESP1", "5511987654321", DateTimeOffset.Now, TipoDaMensagemRecebida.Botao, "Confirmo", m.IdNaMeta)]);

        var r1 = await a.Servico<ProcessadorDoWebhookDoWhatsApp>().ProcessarAsync(lote);
        var r2 = await a.Servico<ProcessadorDoWebhookDoWhatsApp>().ProcessarAsync(lote);

        (r1.Confirmados, r1.Recebidas, r2.Recebidas, r2.Repetidas, r2.StatusAplicados).Should().Be((1, 1, 0, 1, 0));
        var agendamento = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag);
        (agendamento.Situacao, agendamento.ConfirmadoPorNome).Should().Be((SituacaoDoAgendamento.Confirmado, "Paciente, por WhatsApp"));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "agenda.confirmado" && x.EntidadeId == ag)).Should().Be(1);
        (await a.Banco().Set<MensagemRecebidaDoWhatsApp>().CountAsync()).Should().Be(1);
        (await a.Servico<IServicoDoWhatsApp>().PendentesAsync()).Should().Be(0);
        (await a.Servico<IServicoDoWhatsApp>().SelosAsync([ag]))[ag].Texto.Should().Be("Confirmado pelo WhatsApp");
    }

    [FatoComBanco]
    public async Task Preciso_remarcar_vira_pendencia_e_o_sistema_nao_mexe_no_horario()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);
        await RodarAsync(c);
        var m = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();

        await a.Servico<ProcessadorDoWebhookDoWhatsApp>().ProcessarAsync(new LoteDoWebhookDoWhatsApp([],
            [new RecebidaDoWhatsApp("wamid.RESP2", "5511987654321", DateTimeOffset.Now, TipoDaMensagemRecebida.Botao, "Preciso remarcar", m.IdNaMeta)]));

        var agendamento = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag);
        (agendamento.Situacao, agendamento.Data, agendamento.Inicio).Should().Be((SituacaoDoAgendamento.Agendado, Sexta, new TimeOnly(9, 0)));
        var servico = a.Servico<IServicoDoWhatsApp>();
        (await servico.PendentesAsync()).Should().Be(1);
        var lida = (await servico.MensagensDosPacientesAsync()).Should().ContainSingle().Subject;
        (lida.Quem, lida.Interpretacao, lida.PedeAcao).Should().Be(("Maria Exemplo Zap", RespostaDoPaciente.PediuRemarcar, true));

        (await servico.ResolverAsync(lida.Id)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoWhatsApp>().PendentesAsync()).Should().Be(0);
        (await a.Servico<IServicoDoWhatsApp>().ResolverAsync(lida.Id)).Mensagem.Should().Contain("Já resolvida");
    }

    [FatoComBanco]
    public async Task Confirmo_de_horario_que_mudou_nao_confirma_o_novo_e_texto_livre_acha_o_paciente_pelo_celular()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);
        await RodarAsync(c);
        var m = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();
        (await a.Servico<IServicoDaAgenda>().RemarcarAsync(ag, Sexta, new TimeOnly(15, 0), false)).Sucesso.Should().BeTrue();

        await a.Servico<ProcessadorDoWebhookDoWhatsApp>().ProcessarAsync(new LoteDoWebhookDoWhatsApp([],
        [
            new RecebidaDoWhatsApp("wamid.RESP3", "5511987654321", DateTimeOffset.Now, TipoDaMensagemRecebida.Botao, "Confirmo", m.IdNaMeta),
            new RecebidaDoWhatsApp("wamid.RESP4", "5511987654321", DateTimeOffset.Now, TipoDaMensagemRecebida.Texto, "Posso levar acompanhante?", null),
        ]));

        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
        var recebidas = await a.Banco().Set<MensagemRecebidaDoWhatsApp>().OrderBy(x => x.IdNaMeta).ToListAsync();
        recebidas.Should().OnlyContain(x => x.PedeAcao);
        recebidas[0].Efeito.Should().Contain("horário mudou");
        recebidas[1].PacienteId.Should().Be(c.ComWhatsApp);

        // A remarcação pede confirmação nova (chave nova), e a de antes não vale para o selo do horário novo.
        (await a.Servico<IServicoDoWhatsApp>().SelosAsync([ag])).Should().BeEmpty();
        await RodarAsync(c);
        a.WhatsApp.Pedidos.Should().HaveCount(2);
    }

    [FatoComBanco]
    public async Task So_a_administracao_configura_e_testa_e_a_recepcao_le_as_respostas()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoWhatsApp>();
        (await servico.SalvarAsync(new DadosDoWhatsApp(false, new TimeOnly(10, 0), false))).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await servico.EnviarTesteAsync("(11) 98765-4321")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        await servico.Invoking(s => s.EstadoAsync()).Should().ThrowAsync<UnauthorizedAccessException>();

        a.Usuario.EntrarComoGestor();
        var gestor = a.Servico<IServicoDoWhatsApp>();
        (await gestor.EnviarTesteAsync("(11) 3456-7890")).Campo.Should().Be("numero");
        var teste = await gestor.EnviarTesteAsync("(11) 98765-4321");
        teste.Valor!.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        var estado = await gestor.EstadoAsync();
        (estado.UltimoTeste!.Situacao, estado.ConfirmacaoLigada, estado.EnderecoDoWebhook).Should().Be((SituacaoDaMensagem.Enviada, true, "/integracoes/whatsapp/webhook"));
        estado.Modelos.Select(m => m.Nome).Should().Equal("cdml_confirmacao_de_horario", "cdml_oferta_de_horario");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "whatsapp.configuracao")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Oferta_de_vaga_vai_pelo_modelo_proprio_so_a_quem_consentiu_e_a_resposta_vira_pendencia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoWhatsApp>();

        var sem = await servico.OferecerVagaAsync(new OfertaDeVagaPorWhatsApp(c.SemConsentimento, c.Profissional, Sexta, new TimeOnly(16, 0), null));
        sem.Valor!.Desfecho.Should().Be(DesfechoDaOferta.SemConsentimento);
        var feita = await a.Servico<IServicoDoWhatsApp>().OferecerVagaAsync(new OfertaDeVagaPorWhatsApp(c.ComWhatsApp, c.Profissional, Sexta, new TimeOnly(16, 0), Guid.NewGuid()));
        feita.Valor!.Desfecho.Should().Be(DesfechoDaOferta.Enviada);
        var de_novo = await a.Servico<IServicoDoWhatsApp>().OferecerVagaAsync(new OfertaDeVagaPorWhatsApp(c.ComWhatsApp, c.Profissional, Sexta, new TimeOnly(16, 0), null));
        de_novo.Valor!.Desfecho.Should().Be(DesfechoDaOferta.JaOferecida);
        a.WhatsApp.Pedidos.Should().ContainSingle().Which.Finalidade.Should().Be(FinalidadeDaMensagem.OfertaDeVaga);

        var m = await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync();
        await a.Servico<ProcessadorDoWebhookDoWhatsApp>().ProcessarAsync(new LoteDoWebhookDoWhatsApp([],
            [new RecebidaDoWhatsApp("wamid.RESP5", "5511987654321", DateTimeOffset.Now, TipoDaMensagemRecebida.Botao, "Quero o horário", m.IdNaMeta)]));
        var r = await a.Banco().Set<MensagemRecebidaDoWhatsApp>().SingleAsync();
        (r.Interpretacao, r.PedeAcao).Should().Be((RespostaDoPaciente.AceitouVaga, true));
        (await a.Banco().Set<Agendamento>().CountAsync(x => x.Inicio == new TimeOnly(16, 0))).Should().Be(0, "o sistema não marca sozinho");
    }

    [Fact]
    public async Task Lista_de_espera_avisa_a_vaga_pelo_whatsapp_so_com_a_oferta_ligada_e_nunca_duas_vezes()
    {
        var desligada = await CenarioAsync(ligar: false);
        await using (var a = desligada.A)
        {
            (await a.Servico<IAvisoDeVagaAoPaciente>().LigadoAsync()).Should().BeFalse("a clínica não ligou a oferta de vaga");
        }

        var c = await CenarioAsync();
        await using var b = c.A;
        (await b.Servico<IAvisoDeVagaAoPaciente>().LigadoAsync()).Should().BeTrue();
        var marcacao = b.Servico<IServicoDaMarcacao>();
        var espera = await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(c.ComWhatsApp, c.Profissional, null, null, 0, null, null, PrioridadeDaEspera.Normal, null));
        espera.Sucesso.Should().BeTrue(espera.Mensagem);
        var vaga = new VagaPedida(c.Profissional, Sexta, new TimeOnly(16, 0));
        (await b.Servico<IConsultasDaAgenda>().QuemCombinaAsync(vaga)).AvisoLigado.Should().BeTrue("o botão Avisar por mensagem aparece");

        var aviso = await marcacao.AvisarVagaAsync(espera.Valor, vaga);
        aviso.Valor.Should().Be(RespostaDoAvisoDeVaga.Enviado, aviso.Mensagem);
        b.WhatsApp.Pedidos.Should().ContainSingle().Which.Finalidade.Should().Be(FinalidadeDaMensagem.OfertaDeVaga);
        (await b.Banco().Set<MensagemDeWhatsApp>().SingleAsync()).ReferenciaId.Should().Be(espera.Valor, "a mensagem aponta o pedido da lista");

        var de_novo = await marcacao.AvisarVagaAsync(espera.Valor, vaga);
        (de_novo.Sucesso, de_novo.Campo).Should().Be((false, "aviso"), "o mesmo horário já foi oferecido a este paciente");
        b.WhatsApp.Pedidos.Should().ContainSingle("nunca se reenvia sozinho");
        (await b.Banco().Set<OfertaDeVaga>().CountAsync()).Should().Be(1, "a recusa da regra não registra oferta");
    }

    [Theory]
    [InlineData(DesfechoDaOferta.Enviada, RespostaDoAvisoDeVaga.Enviado)]
    [InlineData(DesfechoDaOferta.NaoSeSabe, RespostaDoAvisoDeVaga.NaoSei)]
    [InlineData(DesfechoDaOferta.Recusada, RespostaDoAvisoDeVaga.Recusado)]
    [InlineData(DesfechoDaOferta.SemConsentimento, RespostaDoAvisoDeVaga.Recusado)]
    [InlineData(DesfechoDaOferta.SemCelular, RespostaDoAvisoDeVaga.Recusado)]
    [InlineData(DesfechoDaOferta.SoEmArquivo, RespostaDoAvisoDeVaga.Recusado)]
    public void Desfecho_do_whatsapp_vira_uma_das_tres_respostas(DesfechoDaOferta desfecho, RespostaDoAvisoDeVaga esperada) =>
        AvisoDeVagaPeloWhatsApp.Traduzir(new OfertaFeita(desfecho, null, "frase")).Should().Be(esperada);

    [Theory]
    [InlineData(DesfechoDaOferta.Desligada)]
    [InlineData(DesfechoDaOferta.JaOferecida)]
    public void Desligada_ou_ja_oferecida_volta_como_frase(DesfechoDaOferta desfecho) =>
        FluentActions.Invoking(() => AvisoDeVagaPeloWhatsApp.Traduzir(new OfertaFeita(desfecho, null, "Ligue para o paciente.")))
            .Should().Throw<RegraVioladaException>().WithMessage("Ligue para o paciente.");
}
