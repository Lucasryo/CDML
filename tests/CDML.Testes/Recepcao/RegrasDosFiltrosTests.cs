using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras dos filtros, sem banco (docs/decisoes/filtros.md): a escolha vazia aceita tudo, o particular, os atalhos de período,
/// a busca sem acento e cada critério dos filtros da recepção. As mesmas regras rodam nas consultas (FiltrosNoBancoTests).
/// Dados inventados. Hoje é quinta, 12/11/2026.
/// </summary>
public class RegrasDosFiltrosTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid DraLivia = Guid.NewGuid(), PsicRafael = Guid.NewGuid(), ConvenioA = Guid.NewGuid(), Sessao = Guid.NewGuid();

    private static AgendamentoNaTela Horario(Guid profissional, SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, Guid? convenio = null, bool encaixe = false,
        string paciente = "João Exemplo Inventado", NivelDePrioridade prioridade = NivelDePrioridade.Comum) =>
        new(Guid.NewGuid(), Guid.NewGuid(), paciente, null, profissional, "Profissional", Hoje, new TimeOnly(9, 0), new TimeOnly(9, 30), TipoDeAgendamento.Consulta,
            convenio, convenio is null ? null : "Convênio Fictício A", encaixe, situacao, null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0,
            Prioridade: prioridade);

    // ───── As peças ─────

    [Fact]
    public void Escolha_vazia_aceita_tudo_e_a_escolhida_so_o_que_foi_escolhido()
    {
        Escolha.Aceita([], 3).Should().BeTrue();
        Escolha.Aceita(null, 3).Should().BeTrue();
        Escolha.Aceita([1, 2], 3).Should().BeFalse();
        Escolha.AceitaAlgum([SituacaoNaAgenda.PediuRemarcar], [SituacaoNaAgenda.Confirmado, SituacaoNaAgenda.PediuRemarcar]).Should().BeTrue();
    }

    [Fact]
    public void Convenio_escolhido_e_particular_sao_coisas_diferentes()
    {
        EscolhaDeConvenio.Todos.Aceita(null).Should().BeTrue();
        EscolhaDeConvenio.Todos.Aceita(ConvenioA).Should().BeTrue();
        var soParticular = new EscolhaDeConvenio([], true);
        (soParticular.Aceita(null), soParticular.Aceita(ConvenioA)).Should().Be((true, false));
        var soA = new EscolhaDeConvenio([ConvenioA], false);
        (soA.Aceita(null), soA.Aceita(ConvenioA), soA.Aceita(Guid.NewGuid())).Should().Be((false, true, false));
        var aOuParticular = new EscolhaDeConvenio([ConvenioA], true);
        (aOuParticular.Aceita(null), aOuParticular.Aceita(ConvenioA)).Should().Be((true, true));
    }

    [Theory]
    [InlineData("hoje", "2026-11-12", "2026-11-12")]
    [InlineData("7d", "2026-11-06", "2026-11-12")]
    [InlineData("30d", "2026-10-14", "2026-11-12")]
    [InlineData("mes", "2026-11-01", "2026-11-30")]
    [InlineData("mes-passado", "2026-10-01", "2026-10-31")]
    [InlineData("prox7", "2026-11-12", "2026-11-18")]
    [InlineData("180d+", null, "2026-05-15")]
    [InlineData("2026-11-01..2026-11-05", "2026-11-01", "2026-11-05")]
    [InlineData("..2026-11-05", null, "2026-11-05")]
    public void Atalho_de_periodo_vira_datas_a_partir_de_hoje(string atalho, string? de, string ate)
    {
        var p = IntervaloDeDatas.DoAtalho(atalho, Hoje)!;
        p.De.Should().Be(de is null ? null : DateOnly.Parse(de, System.Globalization.CultureInfo.InvariantCulture));
        p.Ate.Should().Be(DateOnly.Parse(ate, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ontem-e-hoje")]
    [InlineData("2026-11-05..2026-11-01")]
    [InlineData("..")]
    [InlineData("2026-13-01..")]
    public void Atalho_desconhecido_ou_periodo_ao_contrario_e_ignorado(string? atalho) =>
        IntervaloDeDatas.DoAtalho(atalho, Hoje).Should().BeNull("endereço velho ou digitado à mão não quebra a tela nem filtra errado");

    [Fact]
    public void Periodo_inclui_as_duas_pontas_e_ponta_nula_nao_limita()
    {
        var p = new IntervaloDeDatas(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 5));
        (p.Contem(new DateOnly(2026, 11, 1)), p.Contem(new DateOnly(2026, 11, 5)), p.Contem(new DateOnly(2026, 11, 6))).Should().Be((true, true, false));
        IntervaloDeDatas.Sempre.Contem((DateOnly?)null).Should().BeTrue("sem período, a data que falta não esconde o item");
        p.Contem((DateOnly?)null).Should().BeFalse("com período, o item sem data não está nele");
    }

    [Fact]
    public void Busca_ignora_acento_e_maiuscula_e_procura_em_qualquer_campo()
    {
        TextoDaBusca.Contem("joao", "João Exemplo").Should().BeTrue();
        TextoDaBusca.Contem("ÉXEMPLO", null, "João Exemplo").Should().BeTrue();
        TextoDaBusca.Contem("maria", "João Exemplo").Should().BeFalse();
        TextoDaBusca.Contem("   ", "qualquer").Should().BeTrue("busca em branco não filtra");
    }

    [Fact]
    public void Lista_filtrada_conta_o_que_passou_e_o_que_havia()
    {
        var r = ListaFiltrada.De([1, 2, 3, 4, 5], n => n % 2 == 1);
        (r.Itens.Count, r.Encontrados, r.Total, r.Filtrou).Should().Be((3, 3, 5, true));
        ListaFiltrada.Tudo<int>([1, 2]).Filtrou.Should().BeFalse();
    }

    // ───── A agenda e a fila ─────

    [Fact]
    public void Filtro_da_agenda_vazio_aceita_todo_horario_e_nao_esconde_coluna()
    {
        FiltroDaAgenda.Nenhum.Ativo.Should().BeFalse();
        FiltroDaAgenda.Nenhum.AceitaHorario(Horario(DraLivia)).Should().BeTrue();
        FiltroDaAgenda.Nenhum.AceitaProfissional(PsicRafael, "Psicologia").Should().BeTrue();
    }

    [Fact]
    public void Profissional_e_especialidade_escolhem_as_colunas()
    {
        var f = new FiltroDaAgenda { Profissionais = [DraLivia, PsicRafael], Especialidade = "psicologia" };
        f.FiltraColunas.Should().BeTrue();
        f.FiltraHorarios.Should().BeFalse();
        f.AceitaProfissional(PsicRafael, "Psicologia").Should().BeTrue("especialidade sem diferença de maiúscula");
        f.AceitaProfissional(DraLivia, "Cardiologia").Should().BeFalse("escolhida, mas de outra especialidade");
        f.AceitaProfissional(Guid.NewGuid(), "Psicologia").Should().BeFalse("da especialidade, mas não escolhido");
    }

    [Fact]
    public void Situacao_pediu_remarcar_vale_so_com_o_horario_ainda_aberto_e_soma_a_situacao_do_horario()
    {
        SituacoesNaAgenda.Do(SituacaoDoAgendamento.Confirmado, RespostaDoPaciente.PediuRemarcar).Should().Equal(SituacaoNaAgenda.Confirmado, SituacaoNaAgenda.PediuRemarcar);
        SituacoesNaAgenda.Do(SituacaoDoAgendamento.Agendado, RespostaDoPaciente.PediuCancelar).Should().Equal(SituacaoNaAgenda.Agendado, SituacaoNaAgenda.PediuCancelar);
        SituacoesNaAgenda.Do(SituacaoDoAgendamento.Chegou, RespostaDoPaciente.PediuRemarcar).Should().Equal([SituacaoNaAgenda.Chegou], "quem já chegou não está mais pedindo");

        var pediram = new FiltroDaAgenda { Situacoes = [SituacaoNaAgenda.PediuRemarcar, SituacaoNaAgenda.PediuCancelar] };
        pediram.AceitaHorario(Horario(DraLivia, SituacaoDoAgendamento.Confirmado), pedido: RespostaDoPaciente.PediuRemarcar).Should().BeTrue();
        pediram.AceitaHorario(Horario(DraLivia, SituacaoDoAgendamento.Confirmado)).Should().BeFalse();
        new FiltroDaAgenda { Situacoes = [SituacaoNaAgenda.Confirmado] }.AceitaHorario(Horario(DraLivia, SituacaoDoAgendamento.Confirmado), pedido: RespostaDoPaciente.PediuRemarcar)
            .Should().BeTrue("o confirmado que pediu para remarcar continua confirmado");
    }

    [Fact]
    public void Tipo_convenio_encaixe_primeira_vez_prioridade_e_paciente_escolhem_os_horarios()
    {
        var comConvenio = Horario(DraLivia, convenio: ConvenioA);
        var particularEncaixe = Horario(DraLivia, encaixe: true, paciente: "Ana Exemplo Inventada", prioridade: NivelDePrioridade.Legal);

        new FiltroDaAgenda { Tipos = [Sessao] }.AceitaHorario(comConvenio, tipoId: Sessao).Should().BeTrue();
        new FiltroDaAgenda { Tipos = [Sessao] }.AceitaHorario(comConvenio, tipoId: null).Should().BeFalse("o horário sem tipo de atendimento não é deste tipo");
        new FiltroDaAgenda { Convenio = new EscolhaDeConvenio([], true) }.AceitaHorario(comConvenio).Should().BeFalse();
        new FiltroDaAgenda { Convenio = new EscolhaDeConvenio([], true) }.AceitaHorario(particularEncaixe).Should().BeTrue();
        new FiltroDaAgenda { SoEncaixes = true }.AceitaHorario(comConvenio).Should().BeFalse();
        new FiltroDaAgenda { SoEncaixes = true }.AceitaHorario(particularEncaixe).Should().BeTrue();
        new FiltroDaAgenda { SoPrimeiraVez = true }.AceitaHorario(comConvenio, primeiraVez: true).Should().BeTrue();
        new FiltroDaAgenda { SoPrimeiraVez = true }.AceitaHorario(comConvenio, primeiraVez: false).Should().BeFalse();
        new FiltroDaAgenda { SoPrioridade = true }.AceitaHorario(particularEncaixe).Should().BeTrue();
        new FiltroDaAgenda { SoPrioridade = true }.AceitaHorario(comConvenio).Should().BeFalse();
        new FiltroDaAgenda { Paciente = "ana exemplo" }.AceitaHorario(particularEncaixe).Should().BeTrue();
        new FiltroDaAgenda { Paciente = "ana exemplo" }.AceitaHorario(comConvenio).Should().BeFalse();
    }

    // ───── Lista de espera ─────

    private static EsperaNaTela Espera(Guid? profissional, string? especialidade, PrioridadeDaEspera prioridade = PrioridadeDaEspera.Normal, Guid? convenio = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Exemplo Espera", null, profissional, profissional is null ? null : "Profissional", especialidade, null, null,
            PeriodoDoDia.Qualquer, [], convenio, null, prioridade, null, DateTimeOffset.UnixEpoch, 3, 0, 0, []);

    [Fact]
    public void Pedido_de_qualquer_profissional_da_especialidade_passa_no_filtro_de_um_profissional_dela()
    {
        string? EspecialidadeDo(Guid id) => id == PsicRafael ? "Psicologia" : "Cardiologia";
        var doRafael = new FiltroDaEspera { Profissionais = [PsicRafael] };
        doRafael.Aceita(Espera(null, "Psicologia"), EspecialidadeDo).Should().BeTrue("qualquer psicólogo serve, e ele é psicólogo");
        doRafael.Aceita(Espera(null, "Cardiologia"), EspecialidadeDo).Should().BeFalse();
        doRafael.Aceita(Espera(DraLivia, null), EspecialidadeDo).Should().BeFalse("o pedido é de outra pessoa");
        new FiltroDaEspera { Especialidade = "Cardiologia" }.Aceita(Espera(DraLivia, null), EspecialidadeDo).Should().BeTrue("a especialidade vem da profissional pedida");
        new FiltroDaEspera { Prioridades = [PrioridadeDaEspera.Urgente] }.Aceita(Espera(null, "Psicologia"), EspecialidadeDo).Should().BeFalse();
        new FiltroDaEspera { Convenio = new EscolhaDeConvenio([ConvenioA], false) }.Aceita(Espera(null, "Psicologia", convenio: ConvenioA), EspecialidadeDo).Should().BeTrue();
    }

    // ───── Pré-atendimento ─────

    [Fact]
    public void Confirmacao_filtra_pelo_grupo_profissional_convenio_e_tipo()
    {
        var c = new ConfirmacaoDoHorario(Guid.NewGuid(), Guid.NewGuid(), "Paciente Exemplo", "Dra. Exemplo", Hoje, new TimeOnly(9, 0), SituacaoDoAgendamento.Agendado, null,
            RespostaDoPaciente.Nenhuma, null, null, null, EstadoDaConfirmacao.SemCelular, null, null, DraLivia, ConvenioA, "Convênio Fictício A", Sessao);
        new FiltroDasConfirmacoes { Grupos = [RegrasDaConfirmacao.Grupo(EstadoDaConfirmacao.SemCelular)] }.Aceita(c).Should().BeTrue();
        new FiltroDasConfirmacoes { Grupos = [GrupoDaConfirmacao.Confirmado] }.Aceita(c).Should().BeFalse();
        new FiltroDasConfirmacoes { Profissionais = [PsicRafael] }.Aceita(c).Should().BeFalse();
        new FiltroDasConfirmacoes { Convenio = new EscolhaDeConvenio([], true) }.Aceita(c).Should().BeFalse();
        new FiltroDasConfirmacoes { Tipos = [Sessao], Profissionais = [DraLivia] }.Aceita(c).Should().BeTrue();
    }

    [Fact]
    public void Pedido_do_paciente_filtra_pelo_tipo_pelo_profissional_e_pela_data_na_clinica()
    {
        var recebida = new DateTimeOffset(2026, 11, 12, 1, 30, 0, TimeSpan.Zero);   // 11/11 às 22:30 em Brasília
        var m = new MensagemDoPacienteNaTela(Guid.NewGuid(), recebida, null, "Paciente Exemplo", "+55 (11) 9****-0000", null, null, null, TipoDaMensagemRecebida.Botao,
            RespostaDoPaciente.PediuRemarcar, null, "Pediu para remarcar", true, null, null, ProfissionalId: DraLivia);
        DateOnly NaClinica(DateTimeOffset em) => DateOnly.FromDateTime(em.ToOffset(TimeSpan.FromHours(-3)).DateTime);
        FiltroDosPedidos.TipoDe(m).Should().Be(TipoDePedidoDoPaciente.Remarcar);
        new FiltroDosPedidos { Tipos = [TipoDePedidoDoPaciente.Cancelar] }.Aceita(m, NaClinica).Should().BeFalse();
        new FiltroDosPedidos { Profissionais = [DraLivia] }.Aceita(m, NaClinica).Should().BeTrue();
        new FiltroDosPedidos { RecebidoEm = IntervaloDeDatas.DoAtalho("hoje", Hoje)! }.Aceita(m, NaClinica).Should().BeFalse("na clínica ainda era ontem");
        new FiltroDosPedidos { RecebidoEm = IntervaloDeDatas.DoAtalho("7d", Hoje)! }.Aceita(m, NaClinica).Should().BeTrue();
    }

    [Fact]
    public void Autorizacao_filtra_pelo_prazo_urgente_e_pelos_proximos_sete_dias()
    {
        LinhaDeAutorizacaoPrevia Linha(int diasAFrente, bool urgente, EstadoDaAutorizacaoPrevia estado) =>
            new(Horario(DraLivia, convenio: ConvenioA) with { Data = Hoje.AddDays(diasAFrente) }, "Consulta", null, estado, urgente, "prazo", null, null, null, 0, false, null,
                null, null, null, null, null);
        var urgente = Linha(1, true, EstadoDaAutorizacaoPrevia.APedir);
        var longe = Linha(20, false, EstadoDaAutorizacaoPrevia.Aguardando);
        new FiltroDasAutorizacoes { Prazo = PrazoDaAutorizacao.Urgente }.Aceita(urgente, Hoje).Should().BeTrue();
        new FiltroDasAutorizacoes { Prazo = PrazoDaAutorizacao.Urgente }.Aceita(longe, Hoje).Should().BeFalse();
        new FiltroDasAutorizacoes { Prazo = PrazoDaAutorizacao.ProximosSeteDias }.Aceita(longe, Hoje).Should().BeFalse();
        new FiltroDasAutorizacoes { Estados = [EstadoDaAutorizacaoPrevia.Aguardando] }.Aceita(longe, Hoje).Should().BeTrue();
        new FiltroDasAutorizacoes { Convenio = new EscolhaDeConvenio([], true) }.Aceita(urgente, Hoje).Should().BeFalse("autorização é de convênio");
    }

    [Fact]
    public void Ligacao_filtra_pelo_motivo_e_por_quem_atendeu()
    {
        var l = new LigacaoNaTela(Guid.NewGuid(), DateTimeOffset.UnixEpoch, null, null, MotivoDaLigacao.Remarcar, null, "Joana Recepção");
        new FiltroDasLigacoes { Motivos = [MotivoDaLigacao.Remarcar] }.Aceita(l).Should().BeTrue();
        new FiltroDasLigacoes { Motivos = [MotivoDaLigacao.Agendar] }.Aceita(l).Should().BeFalse();
        new FiltroDasLigacoes { AtendidaPor = ["joana recepção"] }.Aceita(l).Should().BeTrue();
        new FiltroDasLigacoes { AtendidaPor = ["Outra Pessoa"] }.Aceita(l).Should().BeFalse();
    }

    // ───── Recados ─────

    [Fact]
    public void Recado_filtra_pelo_prazo_so_entre_os_abertos_e_pelo_destino()
    {
        var offset = TimeSpan.FromHours(-3);
        DateOnly NaClinica(DateTimeOffset em) => DateOnly.FromDateTime(em.ToOffset(offset).DateTime);
        RecadoNaTela Recado(DateOnly prazo, bool atrasado, SituacaoDoRecado situacao, DestinoDoRecado destino = DestinoDoRecado.Profissional, bool reservado = false) =>
            new(Guid.NewGuid(), null, "Mãe de paciente exemplo", null, reservado ? RegrasDosRecados.AssuntoReservado : "Pedido de receita", null, reservado, reservado, destino,
                destino == DestinoDoRecado.Profissional ? DraLivia : null, "Dra. Exemplo", UrgenciaDoRecado.Urgente, new DateTimeOffset(prazo.ToDateTime(new TimeOnly(17, 0)), offset),
                atrasado, situacao, DateTimeOffset.UnixEpoch, "Joana Recepção", false, null, null, []);
        var atrasado = Recado(Hoje.AddDays(-1), true, SituacaoDoRecado.Aberto);
        var deHoje = Recado(Hoje, false, SituacaoDoRecado.Respondido, DestinoDoRecado.Recepcao);
        var resolvido = Recado(Hoje, false, SituacaoDoRecado.Resolvido);

        new FiltroDosRecados { Prazo = PrazoDoRecado.Atrasado }.Aceita(atrasado, Hoje, NaClinica).Should().BeTrue();
        new FiltroDosRecados { Prazo = PrazoDoRecado.Hoje }.Aceita(deHoje, Hoje, NaClinica).Should().BeTrue();
        new FiltroDosRecados { Prazo = PrazoDoRecado.Hoje }.Aceita(resolvido, Hoje, NaClinica).Should().BeFalse("o resolvido não vence");
        new FiltroDosRecados { Prazo = PrazoDoRecado.ProximosSeteDias }.Aceita(atrasado, Hoje, NaClinica).Should().BeFalse();
        new FiltroDosRecados { Destinos = [DestinoDoRecado.Recepcao] }.Aceita(deHoje, Hoje, NaClinica).Should().BeTrue();
        new FiltroDosRecados { Profissionais = [DraLivia] }.Aceita(deHoje, Hoje, NaClinica).Should().BeFalse("o recado da recepção não é de profissional");
        new FiltroDosRecados { Texto = "receita" }.Aceita(atrasado, Hoje, NaClinica).Should().BeTrue();
        new FiltroDosRecados { Texto = "receita" }.Aceita(Recado(Hoje, false, SituacaoDoRecado.Aberto, reservado: true), Hoje, NaClinica)
            .Should().BeFalse("o assunto reservado não se acha pela busca: quem não lê não descobre o assunto filtrando");
    }

    [Fact]
    public void Filtro_de_pacientes_vazio_nao_esta_ativo()
    {
        FiltroDePacientes.Nenhum.Ativo.Should().BeFalse();
        new FiltroDePacientes { SemCelular = true }.Ativo.Should().BeTrue();
        new FiltroDePacientes { UltimoAtendimento = IntervaloDeDatas.DoAtalho("30d", Hoje)! }.Ativo.Should().BeTrue();
    }
}
