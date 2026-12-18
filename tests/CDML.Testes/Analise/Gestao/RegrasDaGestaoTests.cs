using CDML.Aplicacao.Analise.Gestao;
using FluentAssertions;

namespace CDML.Testes.Analise.Gestao;

/// <summary>v122, as regras da Gestão sem banco (dados fictícios; hoje: quinta, 12/11/2026).</summary>
public class RegrasDaGestaoTests
{
    [Fact]
    public void O_mes_inteiro_compara_com_o_mes_anterior_e_outro_periodo_com_os_mesmos_dias_logo_antes()
    {
        RegrasDaGestao.Anterior(new(2026, 3, 1), new(2026, 3, 31)).Should().Be((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), "fevereiro inteiro, não 31 dias");
        RegrasDaGestao.Anterior(new(2026, 1, 1), new(2026, 1, 31)).Should().Be((new DateOnly(2025, 12, 1), new DateOnly(2025, 12, 31)));
        RegrasDaGestao.Anterior(new(2026, 11, 12), new(2026, 11, 12)).Should().Be((new DateOnly(2026, 11, 11), new DateOnly(2026, 11, 11)));
        RegrasDaGestao.Anterior(new(2026, 11, 10), new(2026, 11, 16)).Should().Be((new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 9)));
        RegrasDaGestao.Anterior(new(2026, 11, 1), new(2026, 11, 29)).Should().Be((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 29)), "o mês até hoje compara com o mês anterior até o mesmo dia");
        RegrasDaGestao.Anterior(new(2026, 3, 1), new(2026, 3, 30)).Should().Be((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), "sem passar do último dia de fevereiro");
        RegrasDaGestao.Anterior(new(2026, 11, 1), new(2026, 11, 1)).Should().Be((new DateOnly(2026, 10, 31), new DateOnly(2026, 10, 31)), "um dia só compara com a véspera");
    }

    [Fact]
    public void O_repasse_tem_numero_no_dia_no_mes_inteiro_e_no_mes_de_hoje_ate_hoje()
    {
        var hoje = new DateOnly(2026, 11, 12);
        RegrasDaGestao.Repasse(new(2026, 11, 12), new(2026, 11, 12), hoje).Should().Be(RepasseDoPeriodo.Dia);
        RegrasDaGestao.Repasse(new(2026, 11, 1), new(2026, 11, 30), hoje).Should().Be(RepasseDoPeriodo.Mes);
        RegrasDaGestao.Repasse(new(2026, 11, 1), hoje, hoje).Should().Be(RepasseDoPeriodo.Mes, "\"Este mês\" é a competência, a de Repasses › Mês");
        RegrasDaGestao.Repasse(new(2026, 11, 1), new(2026, 11, 10), hoje).Should().Be(RepasseDoPeriodo.SemNumero, "um pedaço do mês que já passou não é a competência");
        RegrasDaGestao.Repasse(new(2026, 10, 1), new(2026, 10, 15), hoje).Should().Be(RepasseDoPeriodo.SemNumero);
        RegrasDaGestao.FraseSemRepasse.Should().NotContain("escolha", "a frase não manda a pessoa trocar o filtro");
        RegrasDaGestao.RepasseEmPrevia(new(2026, 11, 1), hoje).Should().BeTrue("novembro ainda não acabou");
        RegrasDaGestao.RepasseEmPrevia(new(2026, 10, 1), hoje).Should().BeFalse();
        RegrasDaGestao.FicaNaClinica(1000m, 400m).Should().Be(600m);
        RegrasDaGestao.FicaNaClinica(1000m, null).Should().BeNull("sem repasse, não se inventa o que fica");
    }

    [Fact]
    public void O_saldo_projetado_acumula_dia_a_dia_e_o_convenio_fica_fora()
    {
        var dias = RegrasDaGestao.Projetar(1000m,
        [
            new(new(2026, 11, 14), 1, 200m, 0m, 0m, 0m),
            new(new(2026, 11, 13), 2, 350m, 100m, 500m, 900m),
        ]);
        dias.Select(d => d.Dia).Should().Equal(new DateOnly(2026, 11, 13), new DateOnly(2026, 11, 14));
        dias.Select(d => d.Saldo).Should().Equal(950m, 1150m);
        dias[0].Entradas.Should().Be(450m);
        new ProjecaoDeCaixa(new(2026, 11, 12), 30, 1000m, 0m, 0, dias).Should().Match<ProjecaoDeCaixa>(p =>
            p.SaldoNoFim == 1150m && p.MenorSaldo!.Saldo == 950m && p.DeConvenio == 900m && p.ContasAPagar == 500m);
        new ProjecaoDeCaixa(new(2026, 11, 12), 30, 1000m, 0m, 0, []).SaldoNoFim.Should().Be(1000m);
    }

    [Fact]
    public void Ticket_medio_ignora_sessao_de_pacote_e_atendimento_sem_valor()
    {
        RegrasDaGestao.Ticket([(200m, false), (100m, false), (null, false), (0m, false), (900m, true)]).Should().Be(150m);
        RegrasDaGestao.Ticket([(100m, false), (100m, false), (101m, false)]).Should().Be(100.33m, "duas casas, meio para cima");
        RegrasDaGestao.Ticket([(null, false), (300m, true)]).Should().BeNull();
    }

    [Fact]
    public void Percentual_tem_uma_casa_e_sem_todo_fica_sem_numero()
    {
        RegrasDaGestao.Percentual(1, 3).Should().Be(33.3m);
        RegrasDaGestao.Percentual(1, 8).Should().Be(12.5m);
        RegrasDaGestao.Percentual(1, 16).Should().Be(6.3m, "6,25 arredonda para cima");
        RegrasDaGestao.Percentual(0, 0).Should().BeNull();
        new OcupacaoDaAgenda("Segunda", 8, 4, 3, 1, 1).Should().Match<OcupacaoDaAgenda>(o => o.Ocupacao == 50m && o.TaxaDeFaltas == 25m && o.TaxaDeCancelamento == 20m);
    }

    [Fact]
    public void Ranking_mais_feitos_primeiro_e_o_empate_pelo_valor_e_pelo_nome()
    {
        RegrasDaGestao.Ordenar(
        [
            new("USG Transvaginal", 3, 300m, 100m, 0),
            new("Consulta", 5, 1000m, 200m, 0),
            new("Ecocardiograma", 3, 600m, 200m, 0),
            new("Abdome total", 3, 300m, 100m, 0),
        ]).Select(i => i.Atendimento).Should().Equal("Consulta", "Ecocardiograma", "Abdome total", "USG Transvaginal");
    }

    [Fact]
    public void Periodo_invertido_longo_ou_horizonte_fora_da_lista_e_recusado()
    {
        var invertido = () => RegrasDaGestao.ConferirPeriodo(new(2026, 11, 12), new(2026, 11, 11));
        invertido.Should().Throw<ArgumentOutOfRangeException>().WithMessage("O fim vem depois do início*");
        var longo = () => RegrasDaGestao.ConferirPeriodo(new(2025, 1, 1), new(2026, 1, 2));
        longo.Should().Throw<ArgumentOutOfRangeException>();
        RegrasDaGestao.ConferirPeriodo(new(2026, 1, 1), new(2026, 12, 31));
        foreach (var dias in new[] { 0, 31, 120 })
        {
            var horizonte = () => RegrasDaGestao.ConferirHorizonte(dias);
            horizonte.Should().Throw<ArgumentOutOfRangeException>();
        }

        foreach (var dias in RegrasDaGestao.Horizontes) RegrasDaGestao.ConferirHorizonte(dias);
    }

    [Fact]
    public void A_projecao_em_blocos_de_7_dias_soma_cada_bloco_e_leva_o_saldo_do_ultimo_dia()
    {
        var hoje = new DateOnly(2026, 11, 2);
        var dias = RegrasDaGestao.Projetar(1000m, Enumerable.Range(0, 16).Select(i => new RegrasDaGestao.Movimentos(hoje.AddDays(i), 1, 100m, 10m, i == 8 ? 500m : 0m, 0m)));
        var semanas = RegrasDaGestao.Semanas(dias);
        semanas.Should().HaveCount(3, "16 dias: dois blocos de 7 e um de 2");
        semanas[0].Should().Be(new SemanaDaProjecao(hoje, hoje.AddDays(6), 770m, 0m, 1770m));
        semanas[1].Saidas.Should().Be(500m);
        semanas[2].Should().Match<SemanaDaProjecao>(s => s.Inicio == hoje.AddDays(14) && s.Fim == hoje.AddDays(15) && s.Entradas == 220m);
        semanas[^1].Saldo.Should().Be(dias[^1].Saldo).And.Be(1000m + (16 * 110m) - 500m);
        RegrasDaGestao.Semanas([]).Should().BeEmpty();
    }

    [Fact]
    public void Variacao_contra_o_anterior_sem_anterior_fica_sem_numero()
    {
        RegrasDaGestao.Variacao(150m, 100m).Should().Be(50m);
        RegrasDaGestao.Variacao(50m, 100m).Should().Be(-50m);
        RegrasDaGestao.Variacao(-50m, -100m).Should().Be(50m, "a sobra negativa que melhora sobe");
        RegrasDaGestao.Variacao(10m, 3m).Should().Be(233.3m);
        RegrasDaGestao.Variacao(10m, 0m).Should().BeNull();
    }
}
