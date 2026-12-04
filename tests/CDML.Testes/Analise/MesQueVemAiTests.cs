using CDML.Aplicacao.Analise.Radar;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v111, "O mês que vem aí": as regras sem banco. A faixa vem da pior e da melhor semana do histórico; semana quase vazia não
/// conta; sem histórico não há faixa inventada. Cada frase diz o número e o que ele é. Dados fictícios (hoje: quinta, 12/11/2026).
/// </summary>
public class MesQueVemAiTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static FatosDoMesQueVem Fatos(IReadOnlyList<SemanaDeComparecimento>? semanas = null, decimal convenio = 1500m, decimal aPagar = 7000m, decimal vencido = 300m,
        int horarios = 40, int semPreco = 2) =>
        new(Hoje, horarios, semPreco, horarios == 0 ? 0m : 10000m, horarios == 0 ? 0m : 6000m, convenio,
            semanas ?? [new(18, 2), new(16, 4), new(3, 0), new(0, 0)], 1000m, aPagar, vencido, 500m);

    [Fact]
    public void A_faixa_vem_da_pior_e_da_melhor_semana_e_a_semana_quase_vazia_nao_conta()
    {
        var c = RegrasDoMesQueVem.Comparecimento([new(18, 2), new(16, 4), new(3, 0), new(0, 0)]);
        c.Should().Be(new ComparecimentoHistorico(0.8m, 0.85m, 0.9m, 2));

        // Prova negativa: a semana com 4 horários decididos (abaixo do mínimo de 5) não vira a "melhor semana" de 100%.
        RegrasDoMesQueVem.Comparecimento([new(18, 2), new(4, 0)]).Should().BeNull("só uma semana vale, e o mínimo são duas");
        RegrasDoMesQueVem.Comparecimento([new(18, 2), new(5, 0)])!.Maior.Should().Be(1m, "com 5 decididos a semana passa a contar");
        RegrasDoMesQueVem.Comparecimento([]).Should().BeNull();
    }

    [Fact]
    public void Receita_entradas_e_saldo_saem_em_faixa_e_as_frases_dizem_cada_numero()
    {
        var m = RegrasDoMesQueVem.Montar(Fatos());

        (m.De, m.Ate).Should().Be((new DateOnly(2026, 11, 13), new DateOnly(2026, 12, 12)));
        m.Receita.Should().Be(new FaixaProvavel(8000m, 8500m, 9000m));
        m.Entradas.Should().Be(new FaixaProvavel(5800m, 6100m, 6400m), "só a parte que depende de o paciente vir varia; a conta a receber é certa");
        m.Saidas.Should().Be(7000m);
        m.SaldoNoFim.Should().Be(new FaixaProvavel(-700m, -400m, -100m));
        m.Frases.Should().Equal(
            "Nos próximos 30 dias (de 13/11 a 12/12) há 40 horários marcados, que somam R$ 10.000,00 se todos vierem. 2 estão sem preço e ficaram fora do valor.",
            "Nas últimas 2 semanas com movimento, de cada 100 marcados vieram 85 (a pior semana teve 80, a melhor 90). Por isso a receita provável é R$ 8.500,00, entre R$ 8.000,00 e R$ 9.000,00.",
            "Devem entrar no caixa R$ 6.100,00 (entre R$ 5.800,00 e R$ 6.400,00): a parte do particular ainda não paga e R$ 1.000,00 de contas a receber.",
            "Os R$ 1.500,00 de convênio não entram no caixa destes 30 dias: o convênio paga depois.",
            "Devem sair R$ 7.000,00 em contas a pagar, com as que se repetem todo mês.",
            "Com o saldo de hoje, R$ 500,00, o caixa deve chegar a 12/12 com -R$ 400,00 (entre -R$ 700,00 e -R$ 100,00).",
            "Na pior semana do histórico o caixa fica negativo: confira as contas a pagar do período.",
            "Há R$ 300,00 a receber já vencidos, que não entram na conta: dinheiro atrasado não é dinheiro certo.",
            "Só entra o que já está marcado e lançado: horário que ainda vai ser marcado não conta.");
    }

    [Fact]
    public void Sem_historico_nao_inventa_faixa_e_as_frases_que_nao_cabem_nao_aparecem()
    {
        var m = RegrasDoMesQueVem.Montar(Fatos(semanas: [new(3, 1)], convenio: 0m, aPagar: 1000m, vencido: 0m));

        m.Comparecimento.Should().BeNull();
        m.Receita.Should().Be(new FaixaProvavel(10000m, 10000m, 10000m));
        m.SaldoNoFim.Provavel.Should().Be(500m + 7000m - 1000m);
        m.Frases.Should().Contain("Ainda não há 2 semanas de histórico de faltas: a conta considera que todos vêm, e o valor real tende a ser menor.");
        m.Frases.Should().Contain("Devem entrar no caixa R$ 7.000,00: a parte do particular ainda não paga e R$ 1.000,00 de contas a receber.");
        m.Frases.Should().NotContain(f => f.Contains("convênio", StringComparison.Ordinal) || f.Contains("negativo", StringComparison.Ordinal) || f.Contains("vencidos", StringComparison.Ordinal));
    }

    [Fact]
    public void Sem_horario_marcado_diz_isso_e_nao_fala_de_faltas()
    {
        var m = RegrasDoMesQueVem.Montar(Fatos(horarios: 0, semPreco: 0));

        m.Frases[0].Should().Be("Não há horário marcado nos próximos 30 dias (de 13/11 a 12/12).");
        m.Frases.Should().NotContain(f => f.Contains("de cada 100", StringComparison.Ordinal));
        m.Receita.Should().Be(new FaixaProvavel(0m, 0m, 0m));
    }
}
