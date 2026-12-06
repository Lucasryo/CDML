using CDML.Aplicacao.Recepcao.ComandoDaAgenda;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao.ComandoDaAgenda;

/// <summary>
/// v115, as frases que a revisão do PR #24 achou entendidas errado (sem banco; hoje é quinta, 03/12/2026, 10h; nomes inventados).
/// Prova negativa (feita): sem a hora que puxa o dia colado, sem o corte no Dr./Dra., sem a busca do segundo verbo ou com o ano de
/// quatro em quatro no 29/02, estes testes caem.
/// </summary>
public class InterpretadorDaRevisaoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);
    private static readonly TimeOnly Agora = new(10, 0);

    private static ComandoEntendido Ler(string frase, DateOnly? hoje = null) => InterpretadorDoComandoDaAgenda.Interpretar(frase, hoje ?? Hoje, Agora)!;

    [Theory]
    [InlineData("remarcar Ana para as 10h de segunda", "2026-12-07", "10:00", null, null)]
    [InlineData("remarcar Ana das 14h de amanhã para as 10h de segunda", "2026-12-07", "10:00", "2026-12-04", "14:00")]
    [InlineData("remarcar Ana de amanhã para as 9h de segunda que vem", "2026-12-07", "09:00", "2026-12-04", null)]
    public void No_remarcar_o_dia_colado_na_hora_e_da_mesma_hora(string frase, string novoDia, string novaHora, string? diaAntes, string? horaAntes)
    {
        var c = Ler(frase);
        (c.Dia, c.Hora).Should().Be((DateOnly.Parse(novoDia, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(novaHora, System.Globalization.CultureInfo.InvariantCulture)), frase);
        c.DiaDeAntes.Should().Be(diaAntes is null ? null : DateOnly.Parse(diaAntes, System.Globalization.CultureInfo.InvariantCulture), frase);
        c.HoraDeAntes.Should().Be(horaAntes is null ? null : TimeOnly.Parse(horaAntes, System.Globalization.CultureInfo.InvariantCulture), frase);
        c.Duvidas.Should().NotContain(d => d.Campo == CampoDoComando.Dia, frase);
    }

    [Fact]
    public void Hora_sem_dia_que_hoje_ja_passou_pede_o_dia()
    {
        Ler("marcar ana 9h com dra lia").Duvidas.Should().Contain(d => d.Campo == CampoDoComando.Dia && d.Frase == "Sem o dia, 09:00 de hoje já passou: diga o dia (“amanhã”, “sexta”).");
        Ler("marcar ana 15h com dra lia").Duvidas.Should().NotContain(d => d.Frase.Contains("já passou", StringComparison.Ordinal), "15h ainda não passou");
        Ler("desmarcar ana 9h").Duvidas.Should().BeEmpty("o desmarcar só filtra");
    }

    [Fact]
    public void Duas_acoes_na_frase_fazem_so_a_primeira_e_dizem_isso()
    {
        var c = Ler("marcar Ana amanhã 14h com Dra Lia e desmarcar Bia sexta");
        (c.Intencao, c.Paciente, c.Profissional, c.Dia, c.Hora).Should().Be((IntencaoDoComando.Marcar, "ana", "lia", new DateOnly(2026, 12, 4), new TimeOnly(14, 0)));
        c.Duvidas.Should().ContainSingle(d => d.Campo == CampoDoComando.Acao).Which.Frase
            .Should().Be("Uma ação por vez: aqui sai só o “marcar”. Digite “desmarcar Bia sexta” depois, num comando à parte.");
        Ler("marcar Bia hoje 15h encaixe").Duvidas.Should().NotContain(d => d.Campo == CampoDoComando.Acao, "“encaixe” como palavra do tipo não é outra ação");
    }

    [Fact]
    public void O_dia_da_semana_que_e_hoje_nao_vira_palpite()
    {
        var c = Ler("marcar ana quinta 15h com dra lia");
        c.Dia.Should().BeNull();
        c.Duvidas.Should().Contain(d => d.Campo == CampoDoComando.Dia && d.Frase == "Hoje já é quinta: escreva “hoje” ou “quinta que vem” (10/12).");
        Ler("marcar ana quinta que vem 15h").Dia.Should().Be(new DateOnly(2026, 12, 10));
        Ler("marcar ana nesta quinta 15h").Dia.Should().Be(Hoje, "“nesta” diz que é hoje");
        Ler("marcar ana sexta 15h").Dia.Should().Be(new DateOnly(2026, 12, 4));
    }

    [Fact]
    public void Vinte_e_nove_de_fevereiro_sem_ano_bissexto_a_frente_e_duvida_e_com_o_ano_vale()
    {
        var c = Ler("marcar ana 29/02 9h");
        c.Dia.Should().BeNull("2027 não tem 29/02; não pula para 2028");
        c.Duvidas.Should().Contain(d => d.Frase == "“29/02”: fevereiro de 2027 não tem dia 29. Escreva a data com o ano ou escolha outro dia.");
        Ler("marcar ana 29/02/2028 9h").Dia.Should().Be(new DateOnly(2028, 2, 29));
        Ler("marcar ana 29/02 9h", new DateOnly(2027, 12, 3)).Dia.Should().Be(new DateOnly(2028, 2, 29), "dentro dos próximos doze meses");
    }

    [Theory]
    [InlineData("marcar Ana Souza Dra. Lia amanhã 14h", "ana souza", "lia")]
    [InlineData("marcar Ana amanhã Dra Lia Moraes 14h", "ana", "lia moraes")]
    [InlineData("encaixar Bia doutora Lia hoje 16h", "bia", "lia")]
    public void Dra_no_meio_da_frase_e_do_profissional_e_nao_do_nome(string frase, string paciente, string profissional)
    {
        var c = Ler(frase);
        (c.Paciente, c.Profissional).Should().Be((paciente, profissional), frase);
    }
}
