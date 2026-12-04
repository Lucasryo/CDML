using CDML.Aplicacao.Recepcao.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "Melhor horário para este paciente": a regra pura, em tabela. Comparecimentos e faltas por dia da semana e turno; com
/// menos de 3 vindas no mesmo dia e turno, não diz nada. Novembro de 2026: dia 3 é terça, dia 6 é sexta.
/// </summary>
public class RegraDoMelhorHorarioTests
{
    private static readonly DateOnly Terca = new(2026, 11, 3);
    private static readonly DateOnly Sexta = new(2026, 11, 6);
    private static readonly TimeOnly Manha = new(9, 0);
    private static readonly TimeOnly Tarde = new(15, 30);

    /// <summary>N semanas seguidas no mesmo dia da semana e hora: as primeiras <paramref name="vindas"/> veio, o resto faltou.</summary>
    private static IEnumerable<HorarioPassado> Vezes(DateOnly dia, TimeOnly hora, int vindas, int faltas) =>
        Enumerable.Range(0, vindas + faltas).Select(i => new HorarioPassado(dia.AddDays(-7 * i), hora, i < vindas));

    public static TheoryData<int, int, int, int, string?> Tabela() => new()
    {
        // terça de manhã (veio, faltou) · sexta à tarde (veio, faltou) · a frase
        { 6, 1, 1, 2, "Costuma vir às terças de manhã (veio 6 de 7 vezes); nas sextas à tarde faltou 2 de 3." },
        { 3, 0, 0, 0, "Costuma vir às terças de manhã (veio 3 de 3 vezes)." },
        { 2, 0, 0, 0, null },                   // 2 vindas: pouco para dizer "costuma"
        { 2, 0, 2, 0, null },                   // 4 vindas no total, mas nenhuma célula com 3
        { 0, 0, 0, 5, null },                   // só faltas: não há melhor horário, e a regra não fala só de falta
        { 3, 3, 0, 0, null },                   // veio tanto quanto faltou: não é "costuma vir"
        { 4, 0, 1, 1, "Costuma vir às terças de manhã (veio 4 de 4 vezes)." },   // 1 falta só não se cita
        { 4, 0, 3, 2, "Costuma vir às terças de manhã (veio 4 de 4 vezes)." },   // faltou menos da metade: não se cita
        { 3, 1, 5, 0, "Costuma vir às sextas à tarde (veio 5 de 5 vezes)." },    // a célula com mais vindas ganha
    };

    [Theory]
    [MemberData(nameof(Tabela))]
    public void A_frase_pelo_historico(int tercaVeio, int tercaFaltou, int sextaVeio, int sextaFaltou, string? frase)
    {
        var historico = Vezes(Terca, Manha, tercaVeio, tercaFaltou).Concat(Vezes(Sexta, Tarde, sextaVeio, sextaFaltou));
        var preferencia = RegraDoMelhorHorario.Calcular(historico);
        (preferencia?.Frase).Should().Be(frase);
        (preferencia is null).Should().Be(frase is null);
    }

    [Fact]
    public void Sem_historico_nao_diz_nada() => RegraDoMelhorHorario.Calcular([]).Should().BeNull();

    [Fact]
    public void Marca_so_o_dia_da_semana_e_o_turno_em_que_ele_mais_vem_e_diz_de_onde_tirou()
    {
        var p = RegraDoMelhorHorario.Calcular(Vezes(Terca, Manha, 6, 1).Concat(Vezes(Sexta, Tarde, 1, 2)))!;
        (p.Melhor.Dia, p.Melhor.Turno, p.Melhor.Vindas, p.Melhor.Vezes).Should().Be((DayOfWeek.Tuesday, TurnoDoDia.Manha, 6, 7));
        (p.Pior!.Dia, p.Pior.Turno, p.Pior.Faltas, p.Pior.Vezes).Should().Be((DayOfWeek.Friday, TurnoDoDia.Tarde, 2, 3));
        (p.Vindas, p.Faltas).Should().Be((7, 3));
        p.PorQue.Should().Be("Pelo histórico deste paciente na clínica: 7 comparecimentos e 3 faltas. É só uma sugestão: todos os horários livres continuam na lista.");

        var proximaTerca = new DateOnly(2026, 11, 17);
        p.Prefere(proximaTerca, new TimeOnly(8, 0)).Should().BeTrue();
        p.Prefere(proximaTerca, new TimeOnly(11, 30)).Should().BeTrue();
        p.Prefere(proximaTerca, new TimeOnly(12, 0)).Should().BeFalse("meio-dia já é tarde, como nos grupos do Agendar");
        p.Prefere(proximaTerca.AddDays(1), new TimeOnly(8, 0)).Should().BeFalse("quarta não é terça");
    }

    [Fact]
    public void No_empate_de_vindas_ganha_quem_faltou_menos_e_depois_a_ordem_da_semana()
    {
        var segunda = new DateOnly(2026, 11, 2);
        RegraDoMelhorHorario.Calcular(Vezes(Sexta, Tarde, 3, 0).Concat(Vezes(Terca, Manha, 3, 1)))!.Melhor.Dia.Should().Be(DayOfWeek.Friday);
        RegraDoMelhorHorario.Calcular(Vezes(Sexta, Tarde, 3, 0).Concat(Vezes(segunda, Tarde, 3, 0)))!.Frase.Should().StartWith("Costuma vir às segundas à tarde");
        var domingo = new DateOnly(2026, 11, 1);
        RegraDoMelhorHorario.Calcular(Vezes(domingo, Manha, 3, 0).Concat(Vezes(Sexta.AddDays(1), Manha, 0, 2)))!.Frase
            .Should().Be("Costuma vir aos domingos de manhã (veio 3 de 3 vezes); nos sábados de manhã faltou 2 de 2.");
    }
}
