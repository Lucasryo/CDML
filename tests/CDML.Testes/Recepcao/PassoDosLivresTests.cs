using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v98-2 (dono, 30/11/2026): os horários livres andam no passo da DURAÇÃO do tipo, na grade da semana e no guia do Agendar juntos
/// (os dois leem ProcuraDeHorario). Só as durações que dividem a hora viram passo (15, 20, 30 e 60); as outras andam de 30 em 30.
/// Dados fictícios; hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class PassoDosLivresTests
{
    private static readonly Autor Recepcionista = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateTime AgoraNaClinica = Agora.DateTime;
    private static readonly DateOnly Sexta = new(2026, 11, 13);
    private static readonly Guid Profissional = Guid.NewGuid();

    /// <summary>Sexta, 08:00–12:00 com pausa 10:00–10:30; o passo antigo da grade era 30.</summary>
    private static AgendaDoProfissional Grade() => AgendaDoProfissional.Criar(Profissional, 30,
        [new TurnoDaAgenda(DayOfWeek.Friday, new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(10, 0), new TimeOnly(10, 30))],
        null, null, Recepcionista, Agora);

    private static List<string> Horas(IEnumerable<(TimeOnly Inicio, TimeOnly Fim)> h) =>
        h.Select(x => x.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)).ToList();

    [Theory]
    [InlineData(15, 15)]
    [InlineData(20, 20)]
    [InlineData(30, 30)]
    [InlineData(60, 60)]
    [InlineData(45, 30)]
    [InlineData(50, 30)]
    [InlineData(90, 30)]
    [InlineData(10, 30)]
    public void So_a_duracao_que_divide_a_hora_vira_passo(int duracao, int passo) =>
        ProcuraDeHorario.PassoDosLivres(duracao).Should().Be(passo);

    [Fact]
    public void Na_grade_o_livre_de_20_minutos_anda_de_20_em_20_e_recomeca_depois_da_pausa()
    {
        Horas(ProcuraDeHorario.Livres(Grade(), Sexta, 20, [], [], null, AgoraNaClinica))
            .Should().Equal("08:00", "08:20", "08:40", "09:00", "09:20", "09:40", "10:30", "10:50", "11:10", "11:30");
    }

    [Fact]
    public void Na_grade_o_livre_de_15_minutos_anda_de_15_em_15_e_o_de_45_de_30_em_30()
    {
        Horas(ProcuraDeHorario.Livres(Grade(), Sexta, 15, [], [], null, AgoraNaClinica)).Should().HaveCount(14, "08–10 e 10:30–12 de 15 em 15");
        Horas(ProcuraDeHorario.Livres(Grade(), Sexta, 45, [], [], null, AgoraNaClinica))
            .Should().Equal(["08:00", "08:30", "09:00", "10:30", "11:00"], "45 minutos não dividem a hora: de 30 em 30, cabendo inteiro antes da pausa e do fim");
    }

    [Fact]
    public void Sem_grade_o_expediente_tambem_anda_no_passo_da_duracao()
    {
        var de20 = ProcuraDeHorario.LivresSemGrade(Profissional, Sexta, 20, [], [], null, AgoraNaClinica, new TimeOnly(8, 0), new TimeOnly(9, 0));
        Horas(de20).Should().Equal("08:00", "08:20", "08:40");
        var de50 = ProcuraDeHorario.LivresSemGrade(Profissional, Sexta, 50, [], [], null, AgoraNaClinica, new TimeOnly(8, 0), new TimeOnly(10, 0));
        Horas(de50).Should().Equal(["08:00", "08:30", "09:00"], "50 minutos andam de 30 em 30 e cabem inteiros até as 10:00");
    }
}
