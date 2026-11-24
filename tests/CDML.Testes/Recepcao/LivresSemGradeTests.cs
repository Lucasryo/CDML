using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Os horários de quem não tem grade (dono, 24/11/2026: todo horário do dia aparece e se clica; o profissional importado não tem
/// grade): o expediente no passo da duração, sem o que está ocupado, bloqueado ou já passou. Dados fictícios.
/// </summary>
public class LivresSemGradeTests
{
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly Autor Recepcao = new(Guid.NewGuid(), "Recepção Fictícia");
    private static readonly DateOnly Dia = new(2026, 11, 25);
    private static readonly DateTimeOffset Antes = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-3));

    private static Agendamento Marcado(int hora, int minuto, int duracao) =>
        Agendamento.Marcar(Guid.NewGuid(), Profissional, Dia, new TimeOnly(hora, minuto), duracao, TipoDeAgendamento.Consulta, null, true, null, null, Recepcao, Antes);

    [Fact]
    public void Expediente_inteiro_no_passo_sem_o_que_esta_ocupado()
    {
        var ocupado = Marcado(9, 0, 30);
        var livres = ProcuraDeHorario.LivresSemGrade(Profissional, Dia, 30, [ocupado], [], null, Antes.DateTime);
        livres.Should().HaveCount(23, "07:00 a 19:00 de 30 em 30 são 24, menos o das 09:00");
        livres[0].Inicio.Should().Be(new TimeOnly(7, 0));
        livres[^1].Fim.Should().Be(new TimeOnly(19, 0));
        livres.Should().NotContain(l => l.Inicio == new TimeOnly(9, 0));
    }

    [Fact]
    public void Feriado_nao_tem_livre_e_o_que_ja_passou_sai()
    {
        ProcuraDeHorario.LivresSemGrade(Profissional, Dia, 30, [], [], "Feriado fictício", Antes.DateTime).Should().BeEmpty();
        var agora = Dia.ToDateTime(new TimeOnly(18, 10));
        ProcuraDeHorario.LivresSemGrade(Profissional, Dia, 30, [], [], null, agora).Select(l => l.Inicio).Should().Equal(new TimeOnly(18, 30));
    }

    [Fact]
    public void Duracao_e_o_passo_mais_comum_dos_agendamentos_ou_30()
    {
        ProcuraDeHorario.DuracaoSemAgenda([]).Should().Be(30);
        ProcuraDeHorario.DuracaoSemAgenda([Marcado(8, 0, 15), Marcado(8, 15, 15), Marcado(9, 0, 30)]).Should().Be(15);
    }
}
