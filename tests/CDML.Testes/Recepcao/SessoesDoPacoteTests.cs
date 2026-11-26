using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>As datas das sessões do pacote (dono, 26/11/2026): o ritmo sugerido, o feriado e o conflito trocados, e a validade.</summary>
public class SessoesDoPacoteTests
{
    private static readonly DayOfWeek[] SegundaASexta = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    [Theory]
    [InlineData(DayOfWeek.Tuesday, DayOfWeek.Thursday)]   // terça e quinta (o desenho do dono)
    [InlineData(DayOfWeek.Thursday, DayOfWeek.Monday)]    // quinta → segunda (4 dias; sexta fica perto demais)
    [InlineData(DayOfWeek.Monday, DayOfWeek.Wednesday)]
    public void Ritmo_sugerido_e_o_dia_de_hoje_e_outro_da_grade_a_dois_a_quatro_dias(DayOfWeek hoje, DayOfWeek segundo) =>
        RegrasDasSessoesDoPacote.RitmoSugerido(hoje, SegundaASexta).Should().Equal(hoje, segundo);

    [Fact]
    public void Ritmo_sem_outro_dia_na_grade_e_uma_vez_por_semana() =>
        RegrasDasSessoesDoPacote.RitmoSugerido(DayOfWeek.Wednesday, [DayOfWeek.Wednesday, DayOfWeek.Thursday]).Should().Equal(DayOfWeek.Wednesday);

    [Fact]
    public void Feriado_e_horario_ocupado_vao_para_o_proximo_dia_que_cabe_sem_cair_no_dia_de_outra_sessao_e_nada_depois_da_validade()
    {
        var feriado = new DateOnly(2026, 12, 25);   // sexta
        var ocupado = new DateOnly(2026, 12, 14);   // segunda
        (string?, bool) Conferir(DateOnly d) =>
            d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? ("A clínica não abre.", false)
            : d == feriado ? ("É feriado.", true)
            : d == ocupado ? ("Já há um paciente às 08:20.", false)
            : (null, false);

        var s = RegrasDasSessoesDoPacote.Sugerir(new DateOnly(2026, 12, 11), [DayOfWeek.Monday, DayOfWeek.Friday], new TimeOnly(8, 20), 7, new DateOnly(2026, 12, 30), Conferir);
        s.Select(x => (x.Numero, x.Data, x.Situacao, x.Original)).Should().Equal(
            (1, new DateOnly(2026, 12, 11), SituacaoDaSessaoSugerida.NoRitmo, (DateOnly?)null),
            (2, new DateOnly(2026, 12, 15), SituacaoDaSessaoSugerida.TrocadaPorConflito, ocupado),   // segunda ocupada → terça
            (3, new DateOnly(2026, 12, 18), SituacaoDaSessaoSugerida.NoRitmo, null),
            (4, new DateOnly(2026, 12, 21), SituacaoDaSessaoSugerida.NoRitmo, null),
            (5, new DateOnly(2026, 12, 29), SituacaoDaSessaoSugerida.TrocadaPorFeriado, feriado),    // sexta 25 → pula o fim de semana e a segunda 28 (outra sessão)
            (6, new DateOnly(2026, 12, 28), SituacaoDaSessaoSugerida.NoRitmo, null),
            (7, new DateOnly(2027, 1, 1), SituacaoDaSessaoSugerida.SemVaga, null));                  // depois da validade
        s[^1].Motivo.Should().Be("Depois da validade do pacote (30/12/2026).");
        s.Count(x => x.Marcavel).Should().Be(6);
    }
}
