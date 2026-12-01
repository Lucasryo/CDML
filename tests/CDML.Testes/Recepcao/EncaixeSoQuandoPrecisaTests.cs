using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v98 (pedido da cliente, 30/11/2026): "todos os agendamentos que fogem do horário padrão saem como encaixe". Médico que atende de
/// 15 em 15 ou de hora em hora tem horário digitado (09:15, 10:45). O horário só é encaixe quando precisa: fora do horário da clínica,
/// sem horário configurado ou por cima de outro paciente do mesmo profissional (do início até o início mais a duração).
/// </summary>
public class EncaixeSoQuandoPrecisaTests
{
    private static readonly Autor Recepcionista = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 7, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Dia = new(2026, 11, 12);
    private static readonly Guid Profissional = Guid.NewGuid();

    /// <summary>Segunda a sexta, 08:00–12:00, passo de 30 minutos.</summary>
    private static AgendaDoProfissional Grade() => AgendaDoProfissional.Criar(Profissional, 30,
        Enumerable.Range(1, 5).Select(d => new TurnoDaAgenda((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0), null, null)), null, null, Recepcionista, Agora);

    private static Agendamento Marcado(int hora, int minuto, int duracao = 30) =>
        Agendamento.Marcar(Guid.NewGuid(), Profissional, Dia, new TimeOnly(hora, minuto), duracao, TipoDeAgendamento.Consulta, null, false, null, null, Recepcionista, Agora);

    private static bool Precisa(int hora, int minuto, int duracao, IEnumerable<Agendamento> outros, AgendaDoProfissional? agenda = null, bool semAgenda = false) =>
        RegrasDaAgenda.PrecisaDeEncaixe(new HorarioPedido(Profissional, Dia, new TimeOnly(hora, minuto), duracao, true), semAgenda ? null : agenda ?? Grade(), outros);

    [Fact]
    public void Hora_fora_do_passo_da_grade_sem_conflito_e_horario_normal()
    {
        Precisa(9, 15, 30, []).Should().BeFalse("09:15 vago, dentro do expediente: horário normal, não encaixe");
        Precisa(10, 45, 15, [Marcado(10, 30, 15)]).Should().BeFalse("de 15 em 15: 10:30–10:45 e 10:45–11:00 não se cruzam");
    }

    [Fact]
    public void Hora_por_cima_de_outro_paciente_do_mesmo_profissional_e_encaixe()
    {
        Precisa(9, 15, 30, [Marcado(9, 0)]).Should().BeTrue("09:15 cai dentro do 09:00–09:30");
        Precisa(8, 45, 30, [Marcado(9, 0)]).Should().BeTrue("08:45–09:15 avança sobre o das 09:00");
    }

    [Fact]
    public void Duracao_de_60_nao_colide_com_o_vizinho_que_comeca_no_fim()
    {
        Precisa(8, 0, 60, [Marcado(9, 0, 60)]).Should().BeFalse("08:00–09:00 termina quando o vizinho começa");
        Precisa(8, 30, 60, [Marcado(9, 0, 60)]).Should().BeTrue("08:30–09:30 avança sobre o das 09:00");
    }

    [Fact]
    public void Fora_do_horario_da_clinica_ou_sem_horario_continua_encaixe()
    {
        Precisa(12, 15, 30, []).Should().BeTrue("a clínica fecha às 12:00");
        Precisa(9, 15, 30, [], semAgenda: true).Should().BeTrue("sem horário da clínica configurado, só encaixe");
    }

    [Fact]
    public void Agendamento_cancelado_nao_ocupa()
    {
        var cancelado = Marcado(9, 0);
        cancelado.Cancelar("Paciente desmarcou (fictício)", Recepcionista, Agora);
        Precisa(9, 15, 30, [cancelado]).Should().BeFalse("o cancelado não ocupa o horário");
    }
}
