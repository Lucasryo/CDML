using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Portal;

/// <summary>
/// v111: as regras dos avisos do paciente pelo portal, em tabela. Consulta de quinta, 12/11/2026, às 09:00. "Cheguei" vale de 60
/// minutos antes até o horário; "Vou me atrasar", no dia, até 30 minutos depois; "Confirmar presença", antes do horário, só marcada.
/// A vez soma o que falta do atendimento em curso com a duração de quem está antes (contas feitas à mão nos casos).
/// </summary>
public class RegrasDoAvisoDoPacienteTests
{
    private static readonly DateOnly Dia = new(2026, 11, 12);
    private static readonly TimeOnly Inicio = new(9, 0);

    private static DateTime As(string hora, int dias = 0) => Dia.AddDays(dias).ToDateTime(TimeOnly.Parse(hora, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("07:59", false)] // um minuto antes de a janela abrir
    [InlineData("08:00", true)]  // 60 minutos antes: abre
    [InlineData("08:41", true)]
    [InlineData("09:00", true)]  // até o horário, inclusive
    [InlineData("09:01", false)] // passou do horário: o botão some
    [InlineData("12:00", false)]
    public void Cheguei_vale_de_60_minutos_antes_ate_o_horario(string agora, bool esperado) =>
        RegrasDoAvisoDoPaciente.PodeAvisarChegada(Dia, Inicio, SituacaoDoAgendamento.Agendado, false, As(agora)).Should().Be(esperado);

    [Theory]
    [InlineData(-1, "08:30")] // a véspera
    [InlineData(1, "08:30")]  // o dia seguinte
    public void Cheguei_so_no_dia_da_consulta(int dias, string agora) =>
        RegrasDoAvisoDoPaciente.PodeAvisarChegada(Dia, Inicio, SituacaoDoAgendamento.Confirmado, false, As(agora, dias)).Should().BeFalse();

    [Theory]
    [InlineData(SituacaoDoAgendamento.Agendado, true)]
    [InlineData(SituacaoDoAgendamento.Confirmado, true)]
    [InlineData(SituacaoDoAgendamento.Chegou, false)]
    [InlineData(SituacaoDoAgendamento.EmAtendimento, false)]
    [InlineData(SituacaoDoAgendamento.Atendido, false)]
    [InlineData(SituacaoDoAgendamento.Faltou, false)]
    [InlineData(SituacaoDoAgendamento.Cancelado, false)]
    public void Cheguei_e_atraso_so_com_o_horario_marcado_ou_confirmado(SituacaoDoAgendamento situacao, bool esperado)
    {
        RegrasDoAvisoDoPaciente.PodeAvisarChegada(Dia, Inicio, situacao, false, As("08:30")).Should().Be(esperado);
        RegrasDoAvisoDoPaciente.PodeAvisarAtraso(Dia, Inicio, situacao, false, As("08:30")).Should().Be(esperado);
    }

    [Fact]
    public void Atendimento_sem_horario_nao_tem_aviso()
    {
        RegrasDoAvisoDoPaciente.PodeAvisarChegada(Dia, Inicio, SituacaoDoAgendamento.Agendado, true, As("08:30")).Should().BeFalse();
        RegrasDoAvisoDoPaciente.PodeAvisarAtraso(Dia, Inicio, SituacaoDoAgendamento.Agendado, true, As("08:30")).Should().BeFalse();
        RegrasDoAvisoDoPaciente.PodeConfirmar(Dia, Inicio, SituacaoDoAgendamento.Agendado, true, As("08:30")).Should().BeFalse();
    }

    [Theory]
    [InlineData(0, "00:05", true)]  // no dia, desde cedo
    [InlineData(0, "09:30", true)]  // até 30 minutos depois do horário
    [InlineData(0, "09:31", false)]
    [InlineData(-1, "20:00", false)] // a véspera: ainda não é "no dia"
    [InlineData(1, "08:00", false)]
    public void Vou_me_atrasar_so_no_dia_ate_30_minutos_depois(int dias, string agora, bool esperado) =>
        RegrasDoAvisoDoPaciente.PodeAvisarAtraso(Dia, Inicio, SituacaoDoAgendamento.Agendado, false, As(agora, dias)).Should().Be(esperado);

    [Theory]
    [InlineData(SituacaoDoAgendamento.Agendado, -3, "10:00", true)]
    [InlineData(SituacaoDoAgendamento.Agendado, 0, "08:59", true)]
    [InlineData(SituacaoDoAgendamento.Agendado, 0, "09:00", false)]   // o horário chegou: não se confirma mais
    [InlineData(SituacaoDoAgendamento.Confirmado, -3, "10:00", false)] // já confirmada: o botão some
    [InlineData(SituacaoDoAgendamento.Cancelado, -3, "10:00", false)]
    public void Confirmar_presenca_so_da_consulta_marcada_antes_do_horario(SituacaoDoAgendamento situacao, int dias, string agora, bool esperado) =>
        RegrasDoAvisoDoPaciente.PodeConfirmar(Dia, Inicio, situacao, false, As(agora, dias)).Should().Be(esperado);

    [Fact]
    public void O_aviso_de_chegada_e_um_por_consulta_e_o_atraso_so_aceita_10_20_ou_30()
    {
        var agora = new DateTimeOffset(As("08:41"), TimeSpan.FromHours(-3));
        var aviso = AvisoDoPaciente.Novo(Guid.NewGuid(), Guid.NewGuid(), agora);
        FluentActions.Invoking(() => aviso.AvisarAtraso(15, agora)).Should().Throw<RegraVioladaException>().WithMessage("*10, 20 ou 30*");
        aviso.AvisarAtraso(10, agora);
        aviso.AvisarAtraso(30, agora.AddMinutes(2));
        aviso.AtrasoEmMinutos.Should().Be(30, "o último aviso de atraso vale");

        aviso.AvisarChegada(agora.AddMinutes(5));
        aviso.ChegadaAvisadaEm.Should().Be(agora.AddMinutes(5), "guarda quando avisou");
        FluentActions.Invoking(() => aviso.AvisarChegada(agora.AddMinutes(6))).Should().Throw<RegraVioladaException>().WithMessage(RegrasDoAvisoDoPaciente.FraseJaAvisou);
        aviso.ChegadaAvisadaEm.Should().Be(agora.AddMinutes(5), "o segundo toque não troca a hora do primeiro");
        FluentActions.Invoking(() => aviso.AvisarAtraso(20, agora.AddMinutes(7))).Should().Throw<RegraVioladaException>("quem avisou que chegou não avisa atraso");
    }

    private static EsperaParaAVez Espera(Guid id, string chegou, string inicio, int duracao = 30, NivelDePrioridade nivel = NivelDePrioridade.Comum, bool semHorario = false) =>
        new(id, new DateTimeOffset(As(chegou), TimeSpan.FromHours(-3)), TimeOnly.Parse(inicio, System.Globalization.CultureInfo.InvariantCulture), duracao, semHorario, nivel);

    [Fact]
    public void A_vez_conta_quem_esta_antes_e_soma_as_duracoes_arredondando_de_5_em_5()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        // Às 09:42, todos já na vez (horários 09:00, 09:10 e 09:30); a ordem é a de chegada. Em curso faltam 7 min.
        EsperaParaAVez[] fila = [Espera(a, "08:50", "09:00", 20), Espera(b, "08:55", "09:10", 15), Espera(c, "09:20", "09:30")];
        RegrasDoAvisoDoPaciente.Vez(a, fila, 7, null, As("09:42")).Should().Be(new VezEstimada(0, 10), "7 min do atendimento em curso, para cima de 5 em 5");
        RegrasDoAvisoDoPaciente.Vez(b, fila, 7, null, As("09:42")).Should().Be(new VezEstimada(1, 30), "7 + 20 = 27, para cima: 30");
        RegrasDoAvisoDoPaciente.Vez(c, fila, 7, null, As("09:42")).Should().Be(new VezEstimada(2, 45), "7 + 20 + 15 = 42, para cima: 45");
        RegrasDoAvisoDoPaciente.Vez(Guid.NewGuid(), fila, 7, null, As("09:42")).Should().BeNull("quem não está na espera não tem vez");
    }

    [Fact]
    public void A_espera_nunca_e_menor_que_o_tempo_ate_o_proprio_horario_nem_que_o_atraso_previsto()
    {
        var eu = Guid.NewGuid();
        EsperaParaAVez[] sozinho = [Espera(eu, "09:05", "10:00")];
        RegrasDoAvisoDoPaciente.Vez(eu, sozinho, 0, null, As("09:10")).Should().Be(new VezEstimada(0, 50), "chegou adiantado: faltam 50 min para o horário");
        RegrasDoAvisoDoPaciente.Vez(eu, sozinho, 0, 40, As("09:10")).Should().Be(new VezEstimada(0, 90), "o profissional avisou 40 min de atraso: 50 + 40");
        RegrasDoAvisoDoPaciente.Vez(eu, sozinho, 0, 40, As("10:10")).Should().Be(new VezEstimada(0, 30), "10 min depois do horário, restam 30 do atraso previsto");
        RegrasDoAvisoDoPaciente.Vez(eu, sozinho, 0, null, As("10:10")).Should().Be(new VezEstimada(0, 0));
    }

    [Fact]
    public void A_ordem_e_a_mesma_da_recepcao_prioridade_legal_passa_na_frente_de_quem_ja_esta_na_vez()
    {
        var (comum, idosa) = (Guid.NewGuid(), Guid.NewGuid());
        EsperaParaAVez[] fila = [Espera(comum, "08:40", "09:00"), Espera(idosa, "08:55", "09:00", 30, NivelDePrioridade.Idosa80)];
        RegrasDoAvisoDoPaciente.Vez(comum, fila, 0, null, As("09:05"))!.PessoasAntes.Should().Be(1, "a pessoa de 80+ é atendida antes (RegrasDaFila.OrdemSugerida)");
        RegrasDoAvisoDoPaciente.Vez(idosa, fila, 0, null, As("09:05"))!.PessoasAntes.Should().Be(0);
    }

    [Theory]
    [InlineData(2, 25, "2 pessoas antes de você · cerca de 25 min")]
    [InlineData(1, 10, "1 pessoa antes de você · cerca de 10 min")]
    [InlineData(0, 5, "Você é a próxima pessoa · cerca de 5 min")]
    [InlineData(0, 0, "Você é a próxima pessoa · em instantes")]
    public void A_frase_da_vez(int antes, int minutos, string esperado) =>
        RegrasDoAvisoDoPaciente.FraseDaVez(new VezEstimada(antes, minutos)).Should().Be(esperado);

    [Fact]
    public void O_selo_do_atraso_na_recepcao() => RegrasDoAvisoDoPaciente.SeloDoAtraso(20).Should().Be("Avisou atraso de 20 min");
}
