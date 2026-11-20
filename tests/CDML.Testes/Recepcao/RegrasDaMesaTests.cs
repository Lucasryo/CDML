using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras da mesa da secretária, sem banco: a presença do profissional (sequência e estado de agora), quem o imprevisto
/// alcança (com o atraso em cascata), a proposta de remarcação em lote sem repetir horário e a decisão que grava uma vez.
/// Hoje é quinta, 12/11/2026.
/// </summary>
public class RegrasDaMesaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Autor Joana = new(null, "Joana Exemplo");
    private static readonly Guid Profissional = Guid.NewGuid();

    private static DateTimeOffset As(int h, int m) => new(Hoje.ToDateTime(new TimeOnly(h, m)), TimeSpan.FromHours(-3));

    private static PresencaDoProfissional Mov(MovimentoDoProfissional m, int h, int min, params PresencaDoProfissional[] antes) =>
        PresencaDoProfissional.Registrar(Profissional, Hoje, m, As(h, min), null, antes, Joana, As(h, min));

    [Fact]
    public void Presenca_segue_a_sequencia_do_dia_e_recusa_hora_futura_ou_antes_do_ultimo_registro()
    {
        var chegou = Mov(MovimentoDoProfissional.Chegou, 7, 50);
        var pausa = Mov(MovimentoDoProfissional.SaiuParaPausa, 12, 0, chegou);
        Mov(MovimentoDoProfissional.VoltouDaPausa, 13, 0, chegou, pausa).Movimento.Should().Be(MovimentoDoProfissional.VoltouDaPausa);

        var deNovo = () => Mov(MovimentoDoProfissional.Chegou, 8, 0, chegou);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("A chegada já está registrada.");
        var semChegada = () => Mov(MovimentoDoProfissional.SaiuParaPausa, 9, 0);
        semChegada.Should().Throw<RegraVioladaException>().WithMessage("Registre a chegada primeiro.");
        var semPausa = () => Mov(MovimentoDoProfissional.VoltouDaPausa, 9, 0, chegou);
        semPausa.Should().Throw<RegraVioladaException>().WithMessage("Não há pausa aberta*");
        var antes = () => Mov(MovimentoDoProfissional.SaiuParaPausa, 7, 40, chegou);
        antes.Should().Throw<RegraVioladaException>().WithMessage("A hora é antes do último registro (07:50)*");
        var futura = () => PresencaDoProfissional.Registrar(Profissional, Hoje, MovimentoDoProfissional.Chegou, As(11, 0), null, [], Joana, As(10, 0));
        futura.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("hora");

        // Quem foi embora pode voltar (segundo turno no mesmo dia).
        var foi = Mov(MovimentoDoProfissional.FoiEmbora, 12, 0, chegou);
        Mov(MovimentoDoProfissional.Chegou, 14, 0, chegou, foi).Movimento.Should().Be(MovimentoDoProfissional.Chegou);
    }

    [Fact]
    public void Situacao_de_agora_vem_do_registro_do_aviso_e_da_tolerancia()
    {
        var oito = new TimeOnly(8, 0);
        RegrasDaPresenca.Situacao(oito, [], [], As(8, 10), 15).Estado.Should().Be(EstadoDoProfissional.AindaNaoChegou, "dentro da tolerância");
        var atrasado = RegrasDaPresenca.Situacao(oito, [], [], As(8, 25), 15);
        (atrasado.Estado, atrasado.Minutos, atrasado.PedeAcao).Should().Be((EstadoDoProfissional.Atrasado, 25, true));
        RegrasDaPresenca.Situacao(null, [], [], As(8, 25), 15).Estado.Should().Be(EstadoDoProfissional.NaoAtendeHoje);
        RegrasDaPresenca.Situacao(oito, [], [], As(8, 25), 15, temPacientes: false).Estado.Should().Be(EstadoDoProfissional.AindaNaoChegou, "sem ninguém para atender, não é atraso");

        var aviso = ImprevistoDoProfissional.Registrar(Profissional, Hoje, TipoDeImprevisto.Atraso, 40, null, "Trânsito", new TimeOnly(8, 40), [], Joana, As(7, 30));
        var avisou = RegrasDaPresenca.Situacao(oito, [], [aviso], As(8, 25), 15);
        (avisou.Estado, avisou.PrevistoAs, avisou.PedeAcao).Should().Be((EstadoDoProfissional.AvisouAtraso, new TimeOnly(8, 40), false), "quem avisou não pede ação");

        var chegou = Mov(MovimentoDoProfissional.Chegou, 8, 38);
        RegrasDaPresenca.Situacao(oito, [chegou], [aviso], As(9, 0), 15).Estado.Should().Be(EstadoDoProfissional.Presente, "a chegada manda sobre o aviso");
        var pausa = Mov(MovimentoDoProfissional.SaiuParaPausa, 12, 0, chegou);
        var emPausa = RegrasDaPresenca.Situacao(oito, [chegou, pausa], [], As(12, 20), 15);
        (emPausa.Estado, emPausa.Minutos).Should().Be((EstadoDoProfissional.EmPausa, 20));

        var naoVem = ImprevistoDoProfissional.Registrar(Profissional, Hoje, TipoDeImprevisto.NaoVem, null, null, null, null, [], Joana, As(7, 0));
        RegrasDaPresenca.Situacao(oito, [], [naoVem], As(9, 0), 15).Estado.Should().Be(EstadoDoProfissional.NaoVem);
        var saiAntes = ImprevistoDoProfissional.Registrar(Profissional, Hoje, TipoDeImprevisto.SaiAntes, null, new TimeOnly(15, 0), null, null, [], Joana, As(7, 0));
        RegrasDaPresenca.Situacao(oito, [chegou], [saiAntes], As(9, 0), 15).SaiAs.Should().Be(new TimeOnly(15, 0));
        naoVem.Encerrar("O profissional chegou", Joana, As(9, 0));
        RegrasDaPresenca.Situacao(oito, [], [naoVem], As(8, 5), 15).Estado.Should().Be(EstadoDoProfissional.AindaNaoChegou, "o encerrado não vale mais");
    }

    [Fact]
    public void Inicio_do_dia_e_o_turno_ou_o_encaixe_antes_dele_e_sem_turno_o_primeiro_marcado()
    {
        var turno = new TurnoDaAgenda(DayOfWeek.Thursday, new TimeOnly(13, 0), new TimeOnly(19, 0), null, null);
        RegrasDaPresenca.Inicio(turno, [new TimeOnly(14, 0)]).Should().Be(new TimeOnly(13, 0));
        RegrasDaPresenca.Inicio(turno, [new TimeOnly(9, 30), new TimeOnly(14, 0)]).Should().Be(new TimeOnly(9, 30), "o encaixe antes do turno também conta");
        RegrasDaPresenca.Inicio(null, [new TimeOnly(10, 0), new TimeOnly(9, 0)]).Should().Be(new TimeOnly(9, 0));
        RegrasDaPresenca.Inicio(null, []).Should().BeNull();
    }

    private static HorarioDoProfissionalNoDia H(int h, int m, SituacaoDoAgendamento s = SituacaoDoAgendamento.Agendado, int duracao = 30) =>
        new(Guid.NewGuid(), Guid.NewGuid(), new TimeOnly(h, m), duracao, s, false);

    [Fact]
    public void Atraso_anda_em_cascata_e_o_buraco_da_agenda_absorve()
    {
        var dia = new[] { H(8, 0, SituacaoDoAgendamento.Chegou), H(8, 30), H(9, 0), H(10, 0), H(11, 0), H(7, 30, SituacaoDoAgendamento.Atendido) };
        var afetados = RegrasDoImprevisto.Afetados(TipoDeImprevisto.Atraso, 40, null, new TimeOnly(8, 40), dia);

        // 08:00 começa 08:40 (+40); 08:30 → 09:10 (+40); 09:00 → 09:40 (+40); termina 10:10, então 10:00 → 10:10 (+10); termina 10:40 e o buraco até 11:00 absorve.
        afetados.Select(a => (a.Inicio, a.AtrasoPrevisto)).Should().Equal(
            (new TimeOnly(8, 0), 40), (new TimeOnly(8, 30), 40), (new TimeOnly(9, 0), 40), (new TimeOnly(10, 0), 10));
        afetados[0].Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "quem já está na sala de espera também é alcançado");
        RegrasDoImprevisto.ChegadaPrevista(new TimeOnly(8, 0), new TimeOnly(7, 30), 40).Should().Be(new TimeOnly(8, 40));
        RegrasDoImprevisto.ChegadaPrevista(new TimeOnly(8, 0), new TimeOnly(8, 20), 30).Should().Be(new TimeOnly(8, 50), "avisado depois da hora: conta de agora");
    }

    [Fact]
    public void Nao_vem_alcanca_todos_por_atender_e_sai_antes_so_quem_termina_depois_da_saida()
    {
        var dia = new[] { H(8, 0, SituacaoDoAgendamento.Atendido), H(9, 0, SituacaoDoAgendamento.Cancelado), H(10, 0, SituacaoDoAgendamento.Confirmado), H(14, 40), H(15, 0) };
        RegrasDoImprevisto.Afetados(TipoDeImprevisto.NaoVem, null, null, null, dia).Select(a => a.Inicio).Should().Equal(new TimeOnly(10, 0), new TimeOnly(14, 40), new TimeOnly(15, 0));
        RegrasDoImprevisto.Afetados(TipoDeImprevisto.SaiAntes, null, new TimeOnly(15, 0), null, dia).Select(a => a.Inicio)
            .Should().Equal([new TimeOnly(14, 40), new TimeOnly(15, 0)], "14:40 termina 15:10, depois da saída");

        var semMinutos = () => RegrasDoImprevisto.Afetados(TipoDeImprevisto.Atraso, null, null, new TimeOnly(9, 0), dia);
        semMinutos.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("minutos");
        var semSaida = () => RegrasDoImprevisto.Conferir(TipoDeImprevisto.SaiAntes, null, null);
        semSaida.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("saiAs");
    }

    [Fact]
    public void Proposta_em_lote_nao_da_o_mesmo_horario_a_dois_e_respeita_o_filtro()
    {
        var agenda = AgendaDoProfissional.Criar(Profissional, 30, [new TurnoDaAgenda(DayOfWeek.Friday, new TimeOnly(8, 0), new TimeOnly(9, 30), null, null)], null, null, Joana, As(7, 0));
        var sexta = Hoje.AddDays(1);
        var ocupado = Agendamento.Marcar(Guid.NewGuid(), Profissional, sexta, new TimeOnly(8, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Joana, As(7, 0));
        (Guid, Guid, int)[] pedidos = [(Guid.NewGuid(), Guid.NewGuid(), 30), (Guid.NewGuid(), Guid.NewGuid(), 30), (Guid.NewGuid(), Guid.NewGuid(), 30)];

        var propostas = RegrasDoImprevisto.Propor(pedidos, [agenda], Hoje, _ => null, [ocupado], [], Hoje.ToDateTime(new TimeOnly(10, 0)), _ => true, Joana, As(10, 0));

        propostas.Select(p => (p.Horario?.Data, p.Horario?.Inicio)).Should().Equal(
            (sexta, new TimeOnly(8, 30)), (sexta, new TimeOnly(9, 0)), (sexta.AddDays(7), new TimeOnly(8, 0)));

        var semLugar = RegrasDoImprevisto.Propor(pedidos.Take(1).ToList(), [agenda], Hoje, _ => null, [ocupado], [], Hoje.ToDateTime(new TimeOnly(10, 0)), _ => false, Joana, As(10, 0));
        (semLugar.Single().Horario, semLugar.Single().SemHorario).Should().Be((null, "Nenhum horário livre nos próximos 30 dias: remarque pela agenda."));

        var soDepoisDas9 = RegrasDoImprevisto.Propor(pedidos.Take(1).ToList(), [agenda], Hoje, _ => null, [ocupado], [], Hoje.ToDateTime(new TimeOnly(10, 0)),
            h => h.Inicio >= new TimeOnly(9, 0), Joana, As(10, 0));
        soDepoisDas9.Single().Horario!.Inicio.Should().Be(new TimeOnly(9, 0));
    }

    [Fact]
    public void Decisao_grava_uma_vez_e_encerrar_pede_o_motivo()
    {
        var a = H(9, 0);
        var i = ImprevistoDoProfissional.Registrar(Profissional, Hoje, TipoDeImprevisto.NaoVem, null, null, null, null,
            [new AfetadoPrevisto(a.AgendamentoId, a.PacienteId, a.Inicio, 30, a.Situacao, null)], Joana, As(7, 0));
        var afetado = i.Afetado(a.AgendamentoId);
        afetado.RegistrarAviso(MeioDoContato.Telefone, false, Joana, As(7, 10));
        afetado.Pendente.Should().BeTrue("aviso sem decisão continua pendente");
        afetado.Decidir(DecisaoSobreAfetado.Mantido, "Fica no horário", Joana, As(7, 20));
        var deNovo = () => afetado.Decidir(DecisaoSobreAfetado.Cancelado, null, Joana, As(7, 30));
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("Este paciente já foi mantido*");
        i.Pendentes.Should().Be(0);

        var semMotivo = () => i.Encerrar(" ", Joana, As(9, 0));
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        i.Encerrar("O profissional chegou", Joana, As(9, 0));
        var deNovoEncerrar = () => i.Encerrar("de novo", Joana, As(9, 1));
        deNovoEncerrar.Should().Throw<RegraVioladaException>().WithMessage("Este imprevisto já foi encerrado*");
        var deFora = () => i.Afetado(Guid.NewGuid());
        deFora.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("afetados");
    }

    [Fact]
    public void R7_atraso_conta_do_primeiro_paciente_pendente_e_nao_do_inicio_do_turno()
    {
        // Decidido em 19/11: turno às 8h e 1º paciente às 10h30. Às 10h não está atrasado; às 10h50, "atrasado 20 min".
        var oito = new TimeOnly(8, 0);
        var dezEMeia = new TimeOnly(10, 30);
        var referencia = RegrasDaPresenca.ReferenciaDoAtraso(oito, [dezEMeia, new TimeOnly(11, 0)], semHorarioEsperando: false);

        referencia.Should().Be(dezEMeia);
        RegrasDaPresenca.Situacao(referencia, [], [], As(10, 0), 0).Estado.Should().Be(EstadoDoProfissional.AindaNaoChegou);
        var atrasado = RegrasDaPresenca.Situacao(referencia, [], [], As(10, 50), 0);
        (atrasado.Estado, atrasado.Minutos).Should().Be((EstadoDoProfissional.Atrasado, 20));

        RegrasDaPresenca.ReferenciaDoAtraso(oito, [new TimeOnly(7, 30)], false).Should().Be(oito, "nunca antes do início do dia");
        RegrasDaPresenca.ReferenciaDoAtraso(oito, [dezEMeia], semHorarioEsperando: true).Should().Be(oito, "quem chegou sem horário espera desde já");
        RegrasDaPresenca.ReferenciaDoAtraso(oito, [], false).Should().Be(oito, "sem paciente pendente, a Situacao não acusa atraso (temPacientes)");
        RegrasDaPresenca.ReferenciaDoAtraso(null, [dezEMeia], false).Should().BeNull();
    }
}
