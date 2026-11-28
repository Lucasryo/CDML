using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>O que os guias da agenda (v88) decidem sozinhos: turno, mensagem, espera estimada, fila menor, motivos e afetados.</summary>
public class RegrasDosGuiasDaAgendaTests
{
    private static readonly Guid Livia = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Caio = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly DateOnly Dia = new(2026, 12, 1);

    private static AgendamentoNaTela Horario(Guid profissional, DateOnly data, int hora, SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, string paciente = "Paciente Fictícia")
        => new(Guid.NewGuid(), Guid.NewGuid(), paciente, null, profissional, "Profissional", data, new TimeOnly(hora, 0), new TimeOnly(hora, 30),
            TipoDeAgendamento.Consulta, null, null, false, situacao, null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);

    [Theory]
    [InlineData(8, PeriodoDoDia.Manha, "manhã")]
    [InlineData(11, PeriodoDoDia.Manha, "manhã")]
    [InlineData(12, PeriodoDoDia.Tarde, "tarde")]
    [InlineData(17, PeriodoDoDia.Tarde, "tarde")]
    [InlineData(18, PeriodoDoDia.Noite, "noite")]
    public void O_turno_segue_a_regra_da_lista_de_espera(int hora, PeriodoDoDia turno, string nome)
    {
        RegrasDosGuiasDaAgenda.Turno(new TimeOnly(hora, 59)).Should().Be(turno);
        RegrasDosGuiasDaAgenda.NomeDoTurno(new TimeOnly(hora, 0)).Should().Be(nome);
    }

    [Fact]
    public void A_mensagem_de_remarcacao_diz_o_antes_e_o_novo_com_o_primeiro_nome()
    {
        var m = RegrasDosGuiasDaAgenda.MensagemDeRemarcacao("Rosa Inventada Lima", "Clínica Fictícia", "Dra. Lívia Moraes",
            new DateOnly(2026, 12, 1), new TimeOnly(9, 0), new DateOnly(2026, 12, 3), new TimeOnly(10, 30));
        m.Should().StartWith("Olá, Rosa!").And.Contain("com Dra. Lívia Moraes mudou").And.EndWith("responda esta mensagem. Clínica Fictícia")
            .And.Contain("era ter, 01/12 às 09:00").And.Contain("agora é qui, 03/12 às 10:30").And.NotContain("Inventada");
        RegrasDosGuiasDaAgenda.MensagemDeRemarcacao("Rosa", null, "Dr. X", Dia, new TimeOnly(9, 0), Dia, new TimeOnly(10, 0)).Should().EndWith("responda esta mensagem.");
    }

    [Fact]
    public void A_espera_estimada_e_quem_esta_na_frente_vezes_a_duracao()
    {
        RegrasDosGuiasDaAgenda.EsperaEstimada(3, 20).Should().Be(60);
        RegrasDosGuiasDaAgenda.EsperaEstimada(0, 20).Should().Be(0);
        RegrasDosGuiasDaAgenda.EsperaEstimada(2, 0).Should().Be(60, "sem duração cadastrada, 30 minutos");
        RegrasDosGuiasDaAgenda.EsperaEstimada(-1, 30).Should().Be(0);
    }

    [Fact]
    public void A_fila_menor_vem_primeiro_e_o_nome_desempata()
    {
        var filas = RegrasDosGuiasDaAgenda.PelaFilaMenor(
        [
            new FilaDoProfissional(Livia, "Dra. Lívia", null, false, 2, 60, 30),
            new FilaDoProfissional(Caio, "Dr. Caio", null, true, 0, 0, 20),
            new FilaDoProfissional(Guid.NewGuid(), "Dra. Ana", null, false, 0, 0, 30),
            new FilaDoProfissional(Guid.NewGuid(), "Dr. Bruno", null, false, 2, 40, 20),
        ]);
        filas.Select(f => f.Nome).Should().Equal("Dr. Caio", "Dra. Ana", "Dr. Bruno", "Dra. Lívia");
    }

    [Fact]
    public void Os_motivos_juntam_os_de_partida_e_os_recentes_sem_repetir_e_com_limite()
    {
        RegrasDosGuiasDaAgenda.Motivos([]).Should().Equal(RegrasDosGuiasDaAgenda.MotivosDePartida);
        var m = RegrasDosGuiasDaAgenda.Motivos(["  férias ", null, "Curso de atualização", "Reforma", ""]);
        m.Should().HaveCount(RegrasDosGuiasDaAgenda.PilulasDeMotivo);
        m.Should().Contain("Curso de atualização").And.NotContain("férias", "Férias já está nas de partida (sem olhar maiúscula)").And.NotContain("Reforma", "passou do limite");
    }

    [Fact]
    public void Os_afetados_sao_os_em_aberto_do_profissional_no_periodo_e_nas_horas()
    {
        var antes = Horario(Livia, Dia.AddDays(-1), 9);
        var nove = Horario(Livia, Dia, 9, paciente: "Nove");
        var confirmado = Horario(Livia, Dia.AddDays(1), 14, SituacaoDoAgendamento.Confirmado, "Confirmado");
        var atendido = Horario(Livia, Dia, 10, SituacaoDoAgendamento.Atendido);
        var cancelado = Horario(Livia, Dia, 11, SituacaoDoAgendamento.Cancelado);
        var doCaio = Horario(Caio, Dia, 9, paciente: "Do Caio");
        var todos = new[] { confirmado, antes, nove, atendido, cancelado, doCaio, nove };

        RegrasDosGuiasDaAgenda.Afetados(todos, Livia, Dia, Dia.AddDays(1), null, null).Select(a => a.Paciente).Should().Equal("Nove", "Confirmado");
        RegrasDosGuiasDaAgenda.Afetados(todos, Livia, Dia, null, null, null).Select(a => a.Paciente).Should().Equal(["Nove"], "sem último dia, só o primeiro");
        RegrasDosGuiasDaAgenda.Afetados(todos, null, Dia, null, null, null).Select(a => a.Paciente).Should().Equal("Nove", "Do Caio");
        // Com horas, só quem cruza o intervalo: 09:00–09:30 cruza 09:15–12:00; não cruza 09:30–12:00.
        RegrasDosGuiasDaAgenda.Afetados(todos, Livia, Dia, null, new TimeOnly(9, 15), new TimeOnly(12, 0)).Should().ContainSingle();
        RegrasDosGuiasDaAgenda.Afetados(todos, Livia, Dia, null, new TimeOnly(9, 30), new TimeOnly(12, 0)).Should().BeEmpty();
    }
}
