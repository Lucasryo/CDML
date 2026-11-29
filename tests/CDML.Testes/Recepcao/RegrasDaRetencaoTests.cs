using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras da retenção sem banco: quem cai em cada regra, quem fica fora e por quê, o intervalo mínimo entre convites, o canal
/// (consentimento × aceite do convite), quem agendou depois do convite, o custo do lote e o cadastro da regra. Hoje é 15/11/2026.
/// Dados fictícios.
/// </summary>
public class RegrasDaRetencaoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 15);
    private static readonly Autor Joana = new(null, "Joana Matos");
    private static readonly DateTimeOffset Agora = new(2026, 11, 15, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Livia = Guid.NewGuid();
    private static readonly Guid Caio = Guid.NewGuid();
    private static readonly Guid Eletro = Guid.NewGuid();
    private static readonly Guid Aurora = Guid.NewGuid();

    private static DadosDaRegraDeRetencao Dados(TipoDaRegraDeRetencao tipo = TipoDaRegraDeRetencao.SemVoltar, int dias = 365, Guid? profissional = null,
        string? especialidade = null, Guid? tipoDeAtendimento = null, int? idadeMinima = null, int? idadeMaxima = null,
        PagamentoNaRetencao pagamento = PagamentoNaRetencao.Qualquer, Guid? convenio = null, int intervalo = 90, int janela = 30, string? nome = "Sem voltar há 1 ano",
        DateOnly? desde = null, DateOnly? ate = null) =>
        new(nome, tipo, dias, profissional, especialidade, tipoDeAtendimento, idadeMinima, idadeMaxima, pagamento, convenio, ModeloDaRetencao.ConviteDeRetorno, intervalo, janela,
            desde ?? Hoje.AddDays(-30), ate);

    private static RegraDeRetencao Regra(DadosDaRegraDeRetencao? dados = null) => RegraDeRetencao.Criar(dados ?? Dados(), Joana, Agora);

    private static PacienteNaRetencao Paciente(DateOnly? nascimento = null, bool ativo = true, bool mesclado = false, bool naoRecebe = false, bool retorno = false) =>
        new(Guid.NewGuid(), nascimento ?? new DateOnly(1970, 5, 5), ativo, mesclado, naoRecebe, retorno);

    private static VisitaNaRetencao Atendido(int diasAtras, Guid? profissional = null, string? especialidade = "Cardiologia", Guid? tipo = null, Guid? convenio = null) =>
        new(profissional ?? Livia, especialidade, tipo, convenio, Hoje.AddDays(-diasAtras), SituacaoDoAgendamento.Atendido, Agora.AddDays(-diasAtras - 10));

    private static VisitaNaRetencao Marcado(int diasAFrente, Guid? profissional = null, string? especialidade = "Cardiologia", Guid? tipo = null,
        SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, DateTimeOffset? criadoEm = null) =>
        new(profissional ?? Livia, especialidade, tipo, null, Hoje.AddDays(diasAFrente), situacao, criadoEm ?? Agora.AddDays(-1));

    private static AvaliacaoDaRetencao Avaliar(RegraDeRetencao regra, PacienteNaRetencao p, IEnumerable<VisitaNaRetencao> visitas, IEnumerable<ConviteFeito>? convites = null,
        IEnumerable<DispensaDaRetencao>? dispensas = null) =>
        RegrasDaRetencao.Avaliar(regra, p, visitas, convites ?? [], dispensas ?? [], Hoje);

    [Fact]
    public void Cai_quem_esta_sem_voltar_ha_pelo_menos_os_dias_da_regra_contando_o_ultimo_atendido()
    {
        var regra = Regra();

        var a = Avaliar(regra, Paciente(), [Atendido(400), Atendido(500)]);
        (a.Cai, a.DiasSem, a.Estado, a.Ultimo!.Data).Should().Be((true, 400, EstadoNaRetencao.ParaConvidar, Hoje.AddDays(-400)));

        Avaliar(regra, Paciente(), [Atendido(364)]).Cai.Should().BeFalse("ainda não passou um ano");
        Avaliar(regra, Paciente(), [Atendido(365)]).Cai.Should().BeTrue("o dia exato conta");
        Avaliar(regra, Paciente(), [Atendido(500), Atendido(30)]).Cai.Should().BeFalse("voltou há 30 dias");
        Avaliar(regra, Paciente(), []).Cai.Should().BeFalse("nunca foi atendido: não é retenção");
        var faltou = Atendido(30) with { Situacao = SituacaoDoAgendamento.Faltou };
        Avaliar(regra, Paciente(), [Atendido(400), faltou]).Cai.Should().BeTrue("falta não é atendimento");
    }

    [Fact]
    public void Regra_por_tipo_de_atendimento_so_conta_aquele_tipo_e_por_profissional_ou_especialidade_so_os_dele()
    {
        var ecg = Regra(Dados(TipoDaRegraDeRetencao.SemTipoDeAtendimento, 330, tipoDeAtendimento: Eletro, nome: "ECG anual"));
        Avaliar(ecg, Paciente(), [Atendido(400, tipo: Eletro), Atendido(20)]).Cai.Should().BeTrue("a consulta recente não é o eletrocardiograma");
        Avaliar(ecg, Paciente(), [Atendido(100, tipo: Eletro)]).Cai.Should().BeFalse();
        Avaliar(ecg, Paciente(), [Atendido(400)]).Cai.Should().BeFalse("nunca fez o eletrocardiograma");

        var daLivia = Regra(Dados(profissional: Livia));
        Avaliar(daLivia, Paciente(), [Atendido(400, Livia), Atendido(10, Caio, "Ultrassonografia")]).Cai.Should().BeTrue("a visita recente foi com outro profissional");

        // v95 (dono, adendo 3): a especialidade guardada numa regra antiga não filtra; toda visita conta.
        var cardio = Regra(Dados(especialidade: "cardiologia"));
        Avaliar(cardio, Paciente(), [Atendido(400, especialidade: "Cardiologia"), Atendido(10, Caio, "Ultrassonografia")]).Cai.Should().BeFalse("a visita recente conta, de qualquer área");
        Avaliar(cardio, Paciente(), [Atendido(400, Caio, "Ultrassonografia")]).Cai.Should().BeTrue();
    }

    [Fact]
    public void Idade_e_pagamento_fora_da_regra_nao_caem_e_sem_nascimento_fica_fora_marcado()
    {
        var quarenta = Regra(Dados(idadeMinima: 40, idadeMaxima: 70));
        Avaliar(quarenta, Paciente(new DateOnly(1990, 1, 1)), [Atendido(400)]).Should().Match<AvaliacaoDaRetencao>(a => !a.Cai && a.Fora == null);
        Avaliar(quarenta, Paciente(new DateOnly(1970, 1, 1)), [Atendido(400)]).Cai.Should().BeTrue();
        var semNascimento = new PacienteNaRetencao(Guid.NewGuid(), null, true, false, false, false);
        Avaliar(quarenta, semNascimento, [Atendido(400)]).Fora.Should().Be(ForaDaRetencao.SemNascimento, "o sistema não adivinha a idade");
        Avaliar(Regra(), semNascimento, [Atendido(400)]).Cai.Should().BeTrue("sem faixa de idade, o nascimento não importa");

        var particular = Regra(Dados(pagamento: PagamentoNaRetencao.Particular));
        Avaliar(particular, Paciente(), [Atendido(400, convenio: Aurora)]).Cai.Should().BeFalse();
        Avaliar(particular, Paciente(), [Atendido(400)]).Cai.Should().BeTrue();
        var soAurora = Regra(Dados(pagamento: PagamentoNaRetencao.Convenio, convenio: Aurora));
        Avaliar(soAurora, Paciente(), [Atendido(400, convenio: Aurora)]).Cai.Should().BeTrue();
        Avaliar(soAurora, Paciente(), [Atendido(400, convenio: Guid.NewGuid())]).Cai.Should().BeFalse();
    }

    [Fact]
    public void Exclusoes_tiram_da_lista_com_o_motivo()
    {
        var regra = Regra();
        Avaliar(regra, Paciente(ativo: false), [Atendido(400)]).Fora.Should().Be(ForaDaRetencao.Inativo);
        Avaliar(regra, Paciente(mesclado: true), [Atendido(400)]).Fora.Should().Be(ForaDaRetencao.Mesclado);
        Avaliar(regra, Paciente(naoRecebe: true), [Atendido(400)]).Fora.Should().Be(ForaDaRetencao.NaoRecebe);
        Avaliar(regra, Paciente(retorno: true), [Atendido(400)]).Fora.Should().Be(ForaDaRetencao.RetornoDevido, "a porta dele é Retornos devidos");
        Avaliar(regra, Paciente(), [Atendido(400), Marcado(10)]).Fora.Should().Be(ForaDaRetencao.HorarioMarcado);
        Avaliar(regra, Paciente(), [Atendido(400), Marcado(10, situacao: SituacaoDoAgendamento.Cancelado)]).Cai.Should().BeTrue("horário cancelado não resolve");

        var ecg = Regra(Dados(TipoDaRegraDeRetencao.SemTipoDeAtendimento, 330, tipoDeAtendimento: Eletro, nome: "ECG"));
        Avaliar(ecg, Paciente(), [Atendido(400, tipo: Eletro), Marcado(5)]).Cai.Should().BeTrue("a consulta marcada não é o eletrocardiograma");
        Avaliar(ecg, Paciente(), [Atendido(400, tipo: Eletro), Marcado(5, tipo: Eletro)]).Fora.Should().Be(ForaDaRetencao.HorarioMarcado);

        var p = Paciente();
        var vigente = DispensaDaRetencao.Registrar(regra.Id, p.PacienteId, "Fez em outra clínica", Hoje.AddDays(10), Hoje, Joana, Agora);
        Avaliar(regra, p, [Atendido(400)], dispensas: [vigente]).Fora.Should().Be(ForaDaRetencao.Dispensado);
        var semPrazo = DispensaDaRetencao.Registrar(regra.Id, p.PacienteId, "Mudou de cidade", null, Hoje, Joana, Agora);
        Avaliar(regra, p, [Atendido(400)], dispensas: [semPrazo]).Fora.Should().Be(ForaDaRetencao.Dispensado);
        var deOutraRegra = DispensaDaRetencao.Registrar(Guid.NewGuid(), p.PacienteId, "Outra", null, Hoje, Joana, Agora);
        Avaliar(regra, p, [Atendido(400)], dispensas: [deOutraRegra]).Cai.Should().BeTrue();
        var vencida = DispensaDaRetencao.Registrar(regra.Id, p.PacienteId, "Até ontem", Hoje, Hoje, Joana, Agora);
        vencida.Vigente(Hoje.AddDays(1)).Should().BeFalse();
        RegrasDaRetencao.Avaliar(regra, p, [Atendido(400)], [], [vencida], Hoje.AddDays(1)).Cai.Should().BeTrue();
    }

    [Fact]
    public void Intervalo_minimo_segura_o_convite_e_o_estado_segue_a_resposta()
    {
        var regra = Regra(Dados(intervalo: 90));
        var p = Paciente();
        ConviteFeito Convite(int diasAtras, RespostaAoConvite r = RespostaAoConvite.Nenhuma, MeioDoConvite m = MeioDoConvite.WhatsAppPeloSistema) => new(Agora.AddDays(-diasAtras), r, m);

        var convidado = Avaliar(regra, p, [Atendido(400)], [Convite(10)]);
        (convidado.Estado, convidado.PodeConvidarEm).Should().Be((EstadoNaRetencao.Convidado, Hoje.AddDays(80)));
        RegrasDaRetencao.PodeConvidar(convidado).Should().BeFalse();
        Avaliar(regra, p, [Atendido(400)], [Convite(10, m: MeioDoConvite.Telefone)]).Estado.Should().Be(EstadoNaRetencao.Convidado, "o telefone conta igual");
        Avaliar(regra, p, [Atendido(400)], [Convite(10, RespostaAoConvite.QuerAgendar)]).Estado.Should().Be(EstadoNaRetencao.QuerAgendar);
        Avaliar(regra, p, [Atendido(400)], [Convite(10, RespostaAoConvite.AgoraNao)]).Estado.Should().Be(EstadoNaRetencao.AgoraNao);
        var depois = Avaliar(regra, p, [Atendido(400)], [Convite(90), Convite(200)]);
        (depois.Estado, RegrasDaRetencao.PodeConvidar(depois)).Should().Be((EstadoNaRetencao.ParaConvidar, true), "o intervalo passou");
    }

    [Fact]
    public void Canal_pede_celular_consentimento_de_whatsapp_e_o_aceite_do_convite()
    {
        RegrasDaRetencao.Canal("(11) 3456-7890", true, true).Should().Be(CanalDoConvite.SemCelular);
        RegrasDaRetencao.Canal(null, true, true).Should().Be(CanalDoConvite.SemCelular);
        RegrasDaRetencao.Canal("(11) 98765-4321", false, true).Should().Be(CanalDoConvite.SemWhatsApp);
        RegrasDaRetencao.Canal("(11) 98765-4321", true, false).Should().Be(CanalDoConvite.SemAceiteDoConvite, "o consentimento da confirmação não cobre o convite");
        RegrasDaRetencao.Canal("(11) 98765-4321", true, true).Should().Be(CanalDoConvite.PodeReceber);
    }

    [Fact]
    public void Agendou_depois_do_convite_e_lido_da_agenda_dentro_da_janela_e_do_que_a_regra_pergunta()
    {
        var regra = Regra(Dados(janela: 30));
        var convite = Agora.AddDays(-40);
        RegrasDaRetencao.AgendouDepois(regra, convite, [Marcado(5, criadoEm: convite.AddDays(3))]).Should().BeTrue();
        RegrasDaRetencao.AgendouDepois(regra, convite, [Marcado(5, criadoEm: convite.AddDays(31))]).Should().BeFalse("fora da janela");
        RegrasDaRetencao.AgendouDepois(regra, convite, [Marcado(5, criadoEm: convite.AddDays(-1))]).Should().BeFalse("marcado antes do convite");
        RegrasDaRetencao.AgendouDepois(regra, convite, [Marcado(5, situacao: SituacaoDoAgendamento.Cancelado, criadoEm: convite.AddDays(2))]).Should().BeFalse();
        var ecg = Regra(Dados(TipoDaRegraDeRetencao.SemTipoDeAtendimento, 330, tipoDeAtendimento: Eletro, nome: "ECG"));
        RegrasDaRetencao.AgendouDepois(ecg, convite, [Marcado(5, criadoEm: convite.AddDays(2))]).Should().BeFalse("marcou consulta, não o eletrocardiograma");
    }

    [Fact]
    public void Custo_do_lote_arredonda_para_dois_centavos_e_sem_preco_nao_inventa()
    {
        RegrasDaRetencao.CustoEstimado(3, 0.3125m).Should().Be(0.94m, "0,9375 → 0,94");
        RegrasDaRetencao.CustoEstimado(0, 0.35m).Should().Be(0m);
        RegrasDaRetencao.CustoEstimado(10, null).Should().BeNull();
    }

    [Fact]
    public void A_chave_do_convite_e_unica_por_regra_paciente_e_dia_e_cabe_no_banco()
    {
        var regra = Guid.NewGuid();
        var paciente = Guid.NewGuid();
        var chave = RegrasDaRetencao.Chave(regra, paciente, Hoje);
        chave.Should().Be(RegrasDaRetencao.Chave(regra, paciente, Hoje)).And.NotBe(RegrasDaRetencao.Chave(regra, paciente, Hoje.AddDays(1)));
        chave.Length.Should().BeLessThanOrEqualTo(MensagemDeWhatsApp.ChaveMaxima);
    }

    [Theory]
    [InlineData("", "nome")]
    [InlineData("dias", "dias")]
    [InlineData("tipo", "tipoDeAtendimento")]
    [InlineData("profissional-e-especialidade", "especialidade")]
    [InlineData("idade", "idade")]
    [InlineData("convenio", "convenio")]
    [InlineData("intervalo", "intervalo")]
    [InlineData("janela", "janela")]
    [InlineData("vigencia", "vigenteAte")]
    public void Cadastro_da_regra_recusa_o_que_nao_faz_sentido_com_o_campo(string erro, string campo)
    {
        var d = erro switch
        {
            "" => Dados(nome: " "),
            "dias" => Dados(dias: 3),
            "tipo" => Dados(TipoDaRegraDeRetencao.SemTipoDeAtendimento),
            "profissional-e-especialidade" => Dados(profissional: Livia, especialidade: "Cardiologia"),
            "idade" => Dados(idadeMinima: 70, idadeMaxima: 40),
            "convenio" => Dados(convenio: Aurora),
            "intervalo" => Dados(intervalo: 5),
            "janela" => Dados(janela: 120),
            _ => Dados(desde: Hoje, ate: Hoje.AddDays(-1)),
        };
        var acao = () => RegraDeRetencao.Criar(d, Joana, Agora);
        acao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    [Fact]
    public void Regra_tem_vigencia_e_desativada_sai_de_uso()
    {
        var r = Regra(Dados(desde: Hoje.AddDays(1)));
        r.Vigente(Hoje).Should().BeFalse("ainda não começou");
        r.Vigente(Hoje.AddDays(1)).Should().BeTrue();
        var ate = Regra(Dados(desde: Hoje.AddDays(-10), ate: Hoje.AddDays(-1)));
        ate.Vigente(Hoje).Should().BeFalse("já acabou");
        var ativa = Regra();
        ativa.Desativar(Joana, Agora);
        (ativa.Vigente(Hoje), ativa.DesativadaPorNome).Should().Be((false, "Joana Matos"));
        ativa.Invoking(x => x.Desativar(Joana, Agora)).Should().Throw<RegraVioladaException>();
        ativa.Reativar(Joana, Agora);
        ativa.Vigente(Hoje).Should().BeTrue();
    }

    [Fact]
    public void Nao_receber_mais_tira_o_aceite_e_falecimento_nao_volta_atras()
    {
        var p = PreferenciaDeRetencao.Nova(Guid.NewGuid());
        p.Invoking(x => x.RegistrarAceite(true, null, Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("origem");
        p.RegistrarAceite(true, "Ficha assinada", Joana, Agora);
        p.AceitaConvites.Should().BeTrue();

        p.NaoReceberMais(MotivoDeNaoReceber.PacientePediu, null, Joana, Agora).Should().BeTrue();
        (p.NaoRecebe, p.AceitaConvites).Should().Be((true, false));
        p.NaoReceberMais(MotivoDeNaoReceber.PacientePediu, null, Joana, Agora).Should().BeFalse("o mesmo pedido de novo não muda nada");
        p.RegistrarAceite(true, "Pediu para voltar a receber", Joana, Agora);
        p.NaoRecebe.Should().BeFalse("aceitar de novo é a vontade mais nova do paciente");

        p.NaoReceberMais(MotivoDeNaoReceber.Faleceu, "A família avisou", Joana, Agora);
        p.Invoking(x => x.RegistrarAceite(true, "Engano", Joana, Agora)).Should().Throw<RegraVioladaException>();
        p.Invoking(x => x.NaoReceberMais(MotivoDeNaoReceber.Outro, null, Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("observacao");
    }

    [Fact]
    public void Resposta_ao_convite_vale_a_mais_nova_e_parar_de_receber_nao_volta()
    {
        var c = ConviteDeRetencao.PeloWhatsApp(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Joana, Agora);
        c.RegistrarResposta(RespostaAoConvite.AgoraNao, Agora).Should().BeTrue();
        c.RegistrarResposta(RespostaAoConvite.AgoraNao, Agora).Should().BeFalse("tocou de novo");
        c.RegistrarResposta(RespostaAoConvite.QuerAgendar, Agora).Should().BeTrue("mudou de ideia");
        c.RegistrarResposta(RespostaAoConvite.PararDeReceber, Agora).Should().BeTrue();
        c.RegistrarResposta(RespostaAoConvite.QuerAgendar, Agora).Should().BeFalse();
        c.Resposta.Should().Be(RespostaAoConvite.PararDeReceber);

        var acao = () => ConviteDeRetencao.PorContato(Guid.NewGuid(), Guid.NewGuid(), MeioDoConvite.Telefone, " ", RespostaAoConvite.Nenhuma, Joana, Agora);
        acao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("resumo");
        var falso = () => ConviteDeRetencao.PorContato(Guid.NewGuid(), Guid.NewGuid(), MeioDoConvite.WhatsAppPeloSistema, "x", RespostaAoConvite.Nenhuma, Joana, Agora);
        falso.Should().Throw<RegraVioladaException>("o convite pelo sistema só nasce do envio");
    }

    [Fact]
    public void Modelos_do_convite_sao_marketing_sem_dado_de_saude_e_os_botoes_voltam_interpretados()
    {
        foreach (var m in new[] { ModelosDoWhatsApp.ConviteDeRetorno, ModelosDoWhatsApp.LembreteDeCuidado })
        {
            m.Categoria.Should().Be("MARKETING");
            m.Corpo.Should().NotContain("{{profissional}}").And.NotContain("{{data}}").And.Contain("{{primeiro_nome}}").And.Contain("{{clinica}}");
            m.Botoes.Should().Equal("Quero agendar", "Agora não", "Parar de receber");
        }

        ModelosDoWhatsApp.Interpretar(FinalidadeDaMensagem.ConviteDeRetencao, " quero AGENDAR ").Should().Be(RespostaDoPaciente.QuerAgendar);
        ModelosDoWhatsApp.Interpretar(FinalidadeDaMensagem.ConviteDeRetencao, "Agora não").Should().Be(RespostaDoPaciente.AgoraNao);
        ModelosDoWhatsApp.Interpretar(FinalidadeDaMensagem.ConviteDeRetencao, "Parar de receber").Should().Be(RespostaDoPaciente.PararDeReceber);
        ModelosDoWhatsApp.Interpretar(FinalidadeDaMensagem.ConfirmacaoDeHorario, "Quero agendar").Should().Be(RespostaDoPaciente.Nenhuma, "o botão é do convite");
        ModelosDoWhatsApp.TextoPreenchido(ModelosDoWhatsApp.ConviteDeRetorno, new CDML.Aplicacao.Portas.ConviteNaMensagem("Maria", "Clínica Exemplo"))
            .Should().StartWith("Olá, Maria! Faz um tempo que você não vem à Clínica Exemplo.");
    }

    [Fact]
    public void O_filtro_da_lista_soma_estado_canal_profissional_especialidade_e_nome()
    {
        static PacienteDaRetencaoNaTela Na(string nome, EstadoNaRetencao estado, CanalDoConvite canal, Guid profissional, string? especialidade) =>
            new(Guid.NewGuid(), nome, 60, null, Hoje.AddDays(-400), 400, "Dra. Exemplo", null, null, estado, null, canal, null, profissional, false, profissional, especialidade);
        var ana = Na("Ana Exemplo Lima", EstadoNaRetencao.ParaConvidar, CanalDoConvite.PodeReceber, Livia, "Cardiologia");
        var bia = Na("Bia Exemplo Souza", EstadoNaRetencao.QuerAgendar, CanalDoConvite.SemCelular, Caio, "Clínica médica");
        var lista = new[] { ana, bia };

        FiltroDaRetencao.Nenhum.Ativo.Should().BeFalse();
        lista.Where(FiltroDaRetencao.Nenhum.Aceita).Should().HaveCount(2, "sem filtro, todos");
        lista.Where(new FiltroDaRetencao { Estados = [EstadoNaRetencao.QuerAgendar] }.Aceita).Should().Equal(bia);
        lista.Where(new FiltroDaRetencao { Canais = [CanalDoConvite.PodeReceber] }.Aceita).Should().Equal(ana);
        lista.Where(new FiltroDaRetencao { Profissionais = [Caio] }.Aceita).Should().Equal(bia);
        lista.Where(new FiltroDaRetencao { Especialidade = " cardiologia " }.Aceita).Should().HaveCount(2, "v95: a especialidade não filtra");
        lista.Where(new FiltroDaRetencao { Paciente = "souza" }.Aceita).Should().Equal(bia);
        lista.Where(new FiltroDaRetencao { Estados = [EstadoNaRetencao.ParaConvidar], Canais = [CanalDoConvite.SemCelular] }.Aceita).Should().BeEmpty("os critérios somam");
        new FiltroDaRetencao { Canais = [CanalDoConvite.SemCelular] }.Ativo.Should().BeTrue();
    }

    [Theory]
    [InlineData(365, 400, FaixaSemVoltar.AteUmaVezEMeia)]
    [InlineData(365, 547, FaixaSemVoltar.AteUmaVezEMeia)]
    [InlineData(365, 548, FaixaSemVoltar.AteODobro)]
    [InlineData(365, 730, FaixaSemVoltar.AteODobro)]
    [InlineData(365, 731, FaixaSemVoltar.MaisDoDobro)]
    [InlineData(90, 135, FaixaSemVoltar.AteUmaVezEMeia)]
    [InlineData(90, 181, FaixaSemVoltar.MaisDoDobro)]
    public void A_faixa_parte_do_X_da_regra(int x, int dias, FaixaSemVoltar faixa) => FaixasSemVoltar.Da(dias, x).Should().Be(faixa);

    [Theory]
    [InlineData(365, "1 ano a 1,5 ano", "1,5 ano a 2 anos", "mais de 2 anos")]
    [InlineData(90, "3 meses a 4,5 meses", "4,5 meses a 6 meses", "mais de 6 meses")]
    [InlineData(180, "6 meses a 9 meses", "9 meses a 1 ano", "mais de 1 ano")]
    public void Os_rotulos_das_faixas_falam_a_lingua_da_recepcao(int x, string a, string b, string c) =>
        Enum.GetValues<FaixaSemVoltar>().Select(f => FaixasSemVoltar.Rotulo(f, x)).Should().Equal(a, b, c);

    [Fact]
    public void A_faixa_filtra_pelo_X_da_regra_e_sem_o_X_nao_esconde_ninguem()
    {
        static PacienteDaRetencaoNaTela Ha(int dias) =>
            new(Guid.NewGuid(), $"Paciente Exemplo {dias}", 60, null, Hoje.AddDays(-dias), dias, "Dra. Exemplo", null, null, EstadoNaRetencao.ParaConvidar, null,
                CanalDoConvite.PodeReceber, null, Livia, false, Livia, null);
        var lista = new[] { Ha(400), Ha(600), Ha(800) };
        var filtro = new FiltroDaRetencao { Faixas = [FaixaSemVoltar.AteODobro] };
        filtro.Ativo.Should().BeTrue();
        lista.Where(filtro.Aceita).Should().HaveCount(3, "sem o X da regra, a faixa não esconde ninguém");
        lista.Where((filtro with { DiasDaRegra = 365 }).Aceita).Select(p => p.DiasSem).Should().Equal(600);
    }
}
