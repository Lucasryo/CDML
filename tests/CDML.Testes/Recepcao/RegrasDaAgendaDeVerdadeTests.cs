using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras da agenda de verdade, sem banco (dados fictícios): a procura do horário livre com a duração do tipo, as datas da
/// série, quem da lista de espera combina com a vaga e em que ordem, as raias da grade, o contato e o tipo de atendimento.
/// Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class RegrasDaAgendaDeVerdadeTests
{
    private static readonly Autor Recepcionista = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateTime AgoraNaClinica = Agora.DateTime;
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Sexta = new(2026, 11, 13);
    private static readonly Guid Profissional = Guid.NewGuid();

    /// <summary>Segunda a sexta, 08:00–12:00 com pausa 10:00–10:30, grade de 30 minutos.</summary>
    private static AgendaDoProfissional Grade(Guid? id = null) => AgendaDoProfissional.Criar(id ?? Profissional, 30,
        Enumerable.Range(1, 5).Select(d => new TurnoDaAgenda((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(10, 0), new TimeOnly(10, 30))),
        null, null, Recepcionista, Agora);

    private static Agendamento Marcado(DateOnly data, int hora, int minuto = 0, int duracao = 30, Guid? profissional = null) =>
        Agendamento.Marcar(Guid.NewGuid(), profissional ?? Profissional, data, new TimeOnly(hora, minuto), duracao, TipoDeAgendamento.Consulta, null, false, null, null, Recepcionista, Agora);

    private static List<string> Horas(IEnumerable<(TimeOnly Inicio, TimeOnly Fim)> h) => h.Select(x => x.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)).ToList();

    [Fact]
    public void Livre_com_a_duracao_do_tipo_cabe_inteiro_no_turno_sem_tocar_pausa_nem_outro_paciente()
    {
        var livres30 = ProcuraDeHorario.Livres(Grade(), Sexta, null, [Marcado(Sexta, 9)], [], null, AgoraNaClinica);
        Horas(livres30).Should().Equal("08:00", "08:30", "09:30", "10:30", "11:00", "11:30");

        // Sessão de 60 minutos (v98-2): anda de hora em hora (o passo da duração) e precisa de uma hora inteira livre; a pausa
        // (10:00–10:30) recomeça a contagem no fim dela, e 11:30 não cabe antes das 12:00.
        var livres60 = ProcuraDeHorario.Livres(Grade(), Sexta, 60, [Marcado(Sexta, 9)], [], null, AgoraNaClinica);
        Horas(livres60).Should().Equal("08:00", "10:30");

        Horas(ProcuraDeHorario.Livres(Grade(), Hoje, null, [], [], null, AgoraNaClinica)).Should().Equal("10:30", "11:00", "11:30");
        ProcuraDeHorario.Livres(Grade(), Sexta, null, [], [], "Feriado municipal", AgoraNaClinica).Should().BeEmpty();
        var bloqueio = BloqueioDaAgenda.Criar(Profissional, Sexta, Sexta, new TimeOnly(8, 0), new TimeOnly(9, 0), "Reunião", Recepcionista, Agora);
        Horas(ProcuraDeHorario.Livres(Grade(), Sexta, null, [], [bloqueio], null, AgoraNaClinica)).Should().StartWith("09:00");
    }

    [Fact]
    public void Proximos_horarios_trazem_as_cinco_primeiras_opcoes_entre_profissionais_respeitando_periodo_e_feriado()
    {
        var outro = Guid.NewGuid();
        var agendas = new[] { Grade(), Grade(outro) };
        var cheio = Enumerable.Range(0, 8).Select(i => Marcado(Sexta, 8 + (i / 2), i % 2 * 30)).Where(a => a.Inicio != new TimeOnly(10, 0)).ToList();
        var achados = ProcuraDeHorario.Proximos(agendas, a => 30, Hoje, 30, _ => null, cheio, [], AgoraNaClinica);
        achados.Should().HaveCount(5);
        achados.Take(3).Should().OnlyContain(h => h.Data == Hoje, "hoje ainda há horário depois das 10h");
        achados[0].Should().Be(new HorarioAchado(Profissional, Hoje, new TimeOnly(10, 30), new TimeOnly(11, 0)), "no mesmo horário, a ordem das agendas");
        achados[1].ProfissionalId.Should().Be(outro);

        var tarde = ProcuraDeHorario.Proximos(agendas, a => 30, Hoje, 30, _ => null, [], [], AgoraNaClinica, PeriodoDoDia.Tarde);
        tarde.Should().BeEmpty("a grade só tem manhã");

        var semFeriado = ProcuraDeHorario.Proximos([Grade()], a => 30, Sexta, 4, d => d == Sexta ? "Feriado" : null, [], [], AgoraNaClinica);
        semFeriado.Should().OnlyContain(h => h.Data == new DateOnly(2026, 11, 16), "sexta é feriado e o fim de semana não tem grade");
    }

    [Fact]
    public void Serie_gera_as_datas_nos_dias_pedidos_toda_semana_ou_a_cada_duas()
    {
        RegrasDaSerie.Datas(new DateOnly(2026, 11, 16), [DayOfWeek.Monday], 1, 4)
            .Should().Equal(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 7));
        RegrasDaSerie.Datas(new DateOnly(2026, 11, 16), [DayOfWeek.Monday, DayOfWeek.Wednesday], 1, 3)
            .Should().Equal(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 23));
        RegrasDaSerie.Datas(new DateOnly(2026, 11, 18), [DayOfWeek.Monday, DayOfWeek.Wednesday], 2, 3)
            .Should().Equal([new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 2)], "a cada duas semanas, contando a semana da primeira");

        var semDia = () => RegrasDaSerie.Datas(Hoje, [], 1, 4);
        semDia.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dias");
        var demais = () => RegrasDaSerie.Datas(Hoje, [DayOfWeek.Monday], 1, 53);
        demais.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("quantidade");
        RegrasDaSerie.DosBits(RegrasDaSerie.Bits([DayOfWeek.Sunday, DayOfWeek.Monday])).Should().Equal(DayOfWeek.Monday, DayOfWeek.Sunday);
    }

    [Fact]
    public void Lista_de_espera_combina_por_profissional_ou_especialidade_periodo_dia_e_duracao_e_ordena_por_prioridade_e_antiguidade()
    {
        var vaga = new VagaNaAgenda(Profissional, "Psicologia", Sexta, new TimeOnly(9, 0), new TimeOnly(9, 30));
        PedidoDeEspera Pedido(Guid? profissional = null, string? especialidade = null, PeriodoDoDia periodos = PeriodoDoDia.Qualquer, DayOfWeek[]? dias = null,
            PrioridadeDaEspera prioridade = PrioridadeDaEspera.Normal, int diasAtras = 0) =>
            PedidoDeEspera.Incluir(Guid.NewGuid(), profissional, especialidade, null, periodos, dias, null, prioridade, null, Recepcionista, Agora.AddDays(-diasAtras));

        RegrasDaListaDeEspera.Combina(Pedido(Profissional), vaga, null).Should().BeTrue();
        RegrasDaListaDeEspera.Combina(Pedido(Guid.NewGuid()), vaga, null).Should().BeFalse("outro profissional");
        // v95 (dono, adendo 3): o pedido sem profissional é de qualquer um; a especialidade guardada não filtra.
        RegrasDaListaDeEspera.Combina(Pedido(especialidade: "Cardiologia"), vaga, null).Should().BeTrue("sem profissional, qualquer um serve");
        RegrasDaListaDeEspera.Combina(Pedido(Profissional, periodos: PeriodoDoDia.Tarde), vaga, null).Should().BeFalse("só à tarde");
        RegrasDaListaDeEspera.Combina(Pedido(Profissional, periodos: PeriodoDoDia.Manha | PeriodoDoDia.Tarde), vaga, null).Should().BeTrue();
        RegrasDaListaDeEspera.Combina(Pedido(Profissional, dias: [DayOfWeek.Monday]), vaga, null).Should().BeFalse("só às segundas");
        RegrasDaListaDeEspera.Combina(Pedido(Profissional), vaga, 60).Should().BeFalse("o tipo de 60 minutos não cabe na vaga de 30");

        var retirado = Pedido(Profissional);
        retirado.Retirar("Desistiu", Recepcionista, Agora);
        RegrasDaListaDeEspera.Combina(retirado, vaga, null).Should().BeFalse("quem saiu da lista não combina");

        var antigo = Pedido(Profissional, diasAtras: 30);
        var urgente = Pedido(Profissional, prioridade: PrioridadeDaEspera.Urgente, diasAtras: 1);
        var recente = Pedido(Profissional, diasAtras: 2);
        RegrasDaListaDeEspera.QuemCombina([recente, antigo, urgente], vaga, _ => null).Should().Equal(urgente, antigo, recente);

        PedidoDeEspera.Incluir(Guid.NewGuid(), null, " ", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null, Recepcionista, Agora)
            .ProfissionalId.Should().BeNull("v95: sem profissional, o pedido é de qualquer profissional");
    }

    [Fact]
    public void Quem_recusa_volta_para_a_lista_com_a_recusa_contada_e_quem_aceita_sai()
    {
        var p = PedidoDeEspera.Incluir(Guid.NewGuid(), Profissional, null, null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Alta, null, Recepcionista, Agora);
        p.RegistrarRecusa();
        (p.Situacao, p.Recusas).Should().Be((SituacaoDaEspera.Aguardando, 1));
        var agendamento = Guid.NewGuid();
        p.Agendar(agendamento, Recepcionista, Agora);
        (p.Situacao, p.AgendamentoId, p.SaiuPorNome).Should().Be((SituacaoDaEspera.Agendado, agendamento, "Joana Recepção"));
        var deNovo = () => p.RegistrarRecusa();
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("Este paciente já saiu da lista*");
        var semMotivo = () => PedidoDeEspera.Incluir(Guid.NewGuid(), Profissional, null, null, 0, null, null, PrioridadeDaEspera.Normal, null, Recepcionista, Agora).Retirar(" ", Recepcionista, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
    }

    [Fact]
    public void Raias_poem_lado_a_lado_quem_se_sobrepoe_e_deixam_inteiro_quem_esta_sozinho()
    {
        var (a, b, c, d) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var raias = RaiasDaGrade.Distribuir([
            (a, new TimeOnly(8, 0), new TimeOnly(8, 30)),
            (b, new TimeOnly(8, 0), new TimeOnly(8, 20)),
            (c, new TimeOnly(8, 20), new TimeOnly(8, 40)),
            (d, new TimeOnly(9, 0), new TimeOnly(9, 30)),
        ]);
        raias[a].Should().Be((0, 2));
        raias[b].Should().Be((1, 2));
        raias[c].Should().Be((1, 2), "c cabe na raia que b liberou");
        raias[d].Should().Be((0, 1), "sozinho, a largura inteira");
    }

    [Fact]
    public void Contato_so_em_horario_aberto_e_outro_pede_a_observacao()
    {
        var a = Marcado(Sexta, 9);
        var c = ContatoDoAgendamento.Registrar(a, MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null, Recepcionista, Agora);
        (c.AgendamentoId, c.RegistradoPorNome).Should().Be((a.Id, "Joana Recepção"));
        var outro = () => ContatoDoAgendamento.Registrar(a, MeioDoContato.Telefone, ResultadoDoContato.Outro, " ", Recepcionista, Agora);
        outro.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("observacao");
        a.Cancelar("O paciente pediu", Recepcionista, Agora);
        var fechado = () => ContatoDoAgendamento.Registrar(a, MeioDoContato.Telefone, ResultadoDoContato.Confirmou, null, Recepcionista, Agora);
        fechado.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("situacao");
    }

    [Fact]
    public void Tipo_de_atendimento_recusa_nome_vazio_duracao_fora_da_escala_e_codigo_errado()
    {
        var t = TipoDeAtendimentoDaAgenda.Criar(" Sessão de psicologia ", TipoDeAgendamento.Consulta, 50, "Psicologia", null, "Chegue 10 minutos antes.", Recepcionista, Agora);
        (t.Nome, t.DuracaoEmMinutos, t.Ativo).Should().Be(("Sessão de psicologia", 50, true));
        var vazio = () => TipoDeAtendimentoDaAgenda.Criar("", TipoDeAgendamento.Consulta, 30, null, null, null, Recepcionista, Agora);
        vazio.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("nome");
        var duracao = () => TipoDeAtendimentoDaAgenda.Criar("Exame", TipoDeAgendamento.Exame, 33, null, null, null, Recepcionista, Agora);
        duracao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("duracao");
        var codigo = () => TipoDeAtendimentoDaAgenda.Criar("Exame", TipoDeAgendamento.Exame, 30, null, "123", null, Recepcionista, Agora);
        codigo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("procedimento");
        t.Desativar(Recepcionista, Agora);
        var deNovo = () => t.Desativar(Recepcionista, Agora);
        deNovo.Should().Throw<RegraVioladaException>();
    }
}
