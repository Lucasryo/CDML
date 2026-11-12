using CDML.Aplicacao.Portas;
using CDML.Integracoes.Calendario;
using FluentAssertions;

namespace CDML.Testes.Integracoes;

public class CalendarioBancarioTests
{
    private static readonly CalendarioBancario Calendario = new(new SemFeriadosLocais());

    private static DateOnly D(int a, int m, int d) => new(a, m, d);

    [Theory]
    [InlineData(2019, 4, 21)]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2038, 4, 25)]
    public void Pascoa_calculada_sem_internet(int ano, int mes, int dia)
    {
        CalendarioBancario.Pascoa(ano).Should().Be(D(ano, mes, dia));
    }

    [Fact]
    public void Feriados_nacionais_e_bancarios_de_2026()
    {
        var datas = Calendario.FeriadosDoAno(2026).Select(f => f.Data).ToList();

        datas.Should().Equal(
            D(2026, 1, 1), D(2026, 2, 16), D(2026, 2, 17), D(2026, 4, 3), D(2026, 4, 21), D(2026, 5, 1),
            D(2026, 6, 4), D(2026, 9, 7), D(2026, 10, 12), D(2026, 11, 2), D(2026, 11, 15), D(2026, 11, 20),
            D(2026, 12, 25));
        Calendario.FeriadosDoAno(2026).Should().OnlyContain(f => f.Nacional);
    }

    [Fact]
    public void Consciencia_Negra_e_feriado_nacional_so_a_partir_de_2024()
    {
        Calendario.EhDiaUtil(D(2023, 11, 20)).Should().BeTrue("antes da Lei 14.759/2023 era feriado só em alguns lugares");
        Calendario.EhDiaUtil(D(2024, 11, 20)).Should().BeFalse();
        Calendario.ProximoDiaUtil(D(2026, 11, 20)).Should().Be(D(2026, 11, 23), "20/11/2026 é sexta-feira");
    }

    [Fact]
    public void Carnaval_segunda_e_terca_sem_expediente_e_quarta_de_cinzas_e_dia_util()
    {
        Calendario.EhDiaUtil(D(2026, 2, 16)).Should().BeFalse();
        Calendario.EhDiaUtil(D(2026, 2, 17)).Should().BeFalse();
        Calendario.EhDiaUtil(D(2026, 2, 18)).Should().BeTrue("na Quarta-feira de Cinzas os bancos abrem às 12h");
        Calendario.ProximoDiaUtil(D(2026, 2, 14)).Should().Be(D(2026, 2, 18));
        Calendario.SomarDiasUteis(D(2026, 2, 13), 1).Should().Be(D(2026, 2, 18));
        Calendario.SomarDiasUteis(D(2027, 2, 5), 2).Should().Be(D(2027, 2, 11), "Carnaval de 2027 é 8 e 9/2");
    }

    [Fact]
    public void Virada_de_ano_pula_o_primeiro_do_ano_e_o_fim_de_semana_e_31_12_e_util()
    {
        Calendario.EhDiaUtil(D(2026, 12, 24)).Should().BeTrue("24/12 tem só horário especial (Res. CMN 4.880, art. 2º)");
        Calendario.EhDiaUtil(D(2026, 12, 31)).Should().BeTrue("o último dia útil do ano vale para compensação (art. 3º)");
        Calendario.SomarDiasUteis(D(2026, 12, 31), 1).Should().Be(D(2027, 1, 4));
        Calendario.ProximoDiaUtil(D(2027, 1, 1)).Should().Be(D(2027, 1, 4));
        Calendario.SomarDiasUteis(D(2025, 12, 24), 3).Should().Be(D(2025, 12, 30), "25 e o fim de semana não contam");
        Calendario.SomarDiasUteis(D(2025, 12, 31), 1).Should().Be(D(2026, 1, 2));
        Calendario.SomarDiasUteis(D(2026, 1, 2), -1).Should().Be(D(2025, 12, 31));
    }

    [Fact]
    public void Feriado_emendado_so_tira_o_proprio_feriado_a_ponte_e_dia_util_bancario()
    {
        // Tiradentes 2026 cai numa terça; a segunda de "ponte" é dia útil para os bancos.
        Calendario.SomarDiasUteis(D(2026, 4, 17), 1).Should().Be(D(2026, 4, 20));
        Calendario.SomarDiasUteis(D(2026, 4, 17), 2).Should().Be(D(2026, 4, 22));
        // Sexta-feira Santa (3/4) emenda com o fim de semana.
        Calendario.ProximoDiaUtil(D(2026, 4, 3)).Should().Be(D(2026, 4, 6));
        // Corpus Christi (quinta, 4/6): a sexta seguinte é útil.
        Calendario.SomarDiasUteis(D(2026, 6, 3), 1).Should().Be(D(2026, 6, 5));
    }

    [Fact]
    public void Somar_zero_devolve_o_proximo_dia_util_e_dia_util_devolve_a_propria_data()
    {
        Calendario.SomarDiasUteis(D(2026, 11, 14), 0).Should().Be(D(2026, 11, 16));
        Calendario.ProximoDiaUtil(D(2026, 11, 12)).Should().Be(D(2026, 11, 12));
        Calendario.SomarDiasUteis(D(2026, 11, 14), 1).Should().Be(D(2026, 11, 16), "sábado + 1 é segunda");
    }

    [Fact]
    public void Feriado_local_cadastrado_entra_no_calendario_marcado_como_nao_nacional()
    {
        var calendario = new CalendarioBancario(new FeriadosLocaisFalsos(new Feriado(D(2026, 1, 20), "Padroeiro da cidade fictícia", true)));

        calendario.EhDiaUtil(D(2026, 1, 20)).Should().BeFalse();
        calendario.SomarDiasUteis(D(2026, 1, 19), 1).Should().Be(D(2026, 1, 21));
        calendario.FeriadosDoAno(2026).Single(f => f.Data == D(2026, 1, 20)).Nacional.Should().BeFalse();
        Calendario.EhDiaUtil(D(2026, 1, 20)).Should().BeTrue();
    }

    [Fact]
    public void Feriado_local_que_coincide_com_nacional_nao_duplica()
    {
        var calendario = new CalendarioBancario(new FeriadosLocaisFalsos(new Feriado(D(2026, 11, 20), "Repetido", false)));

        calendario.FeriadosDoAno(2026).Count(f => f.Data == D(2026, 11, 20)).Should().Be(1);
    }

    private sealed class FeriadosLocaisFalsos(params Feriado[] feriados) : IFeriadosLocais
    {
        public IReadOnlyList<Feriado> DoAno(int ano) => feriados.Where(f => f.Data.Year == ano).ToList();
    }
}
