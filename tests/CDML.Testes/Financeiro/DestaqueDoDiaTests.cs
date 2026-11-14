using CDML.Aplicacao.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro;

/// <summary>A regra do bloco "O sistema notou": uma frase, por prioridade fixa; sem dado, sem frase.</summary>
public class DestaqueDoDiaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly TotalComQuantidade Nada = new(0m, 0);

    /// <summary>O dinheiro como o motor escreve em todas as frases dele (Dinheiro.Formatar, pt-BR).</summary>
    private static string R(string numero) => CDML.Dominio.Financeiro.Dinheiro.Formatar(decimal.Parse(numero, System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));

    private static string[] Destaques(DestaqueDoDia d) => d.Trechos.Where(t => t.Destaque).Select(t => t.Texto).ToArray();

    [Fact]
    public void Com_valor_vencido_fala_do_total_e_de_ha_quantos_dias_venceu_o_mais_antigo()
    {
        var d = RegraDoDestaqueDoDia.Escolher(new(Hoje, new(6066.44m, 2, new DateOnly(2026, 10, 21)), new(900m, 1), 100m, 5000m))!;

        d.Tipo.Should().Be(DestaqueDoDia.Vencido, "o vencido vem antes do que vence hoje e do previsto");
        d.Texto.Should().Be("Há " + R("6.066,44") + " a receber em atraso, em 2 títulos. O mais antigo venceu há 22 dias, em 21/10.");
        Destaques(d).Should().Equal(R("6.066,44"), "2 títulos", "22 dias");
    }

    [Fact]
    public void Um_titulo_vencido_ha_um_dia_sai_no_singular()
    {
        var d = RegraDoDestaqueDoDia.Escolher(new(Hoje, new(80m, 1, Hoje.AddDays(-1)), Nada, 0m, 0m))!;
        d.Texto.Should().Be("Há " + R("80,00") + " a receber em atraso, em 1 título. Venceu há 1 dia, em 11/11.");
    }

    [Fact]
    public void Vencido_sem_a_data_do_mais_antigo_para_no_total_e_nao_inventa_o_prazo()
    {
        var d = RegraDoDestaqueDoDia.Escolher(new(Hoje, new(300m, 3), Nada, 0m, 0m))!;
        d.Texto.Should().Be("Há " + R("300,00") + " a receber em atraso, em 3 títulos.");

        var comDataDeHoje = RegraDoDestaqueDoDia.Escolher(new(Hoje, new(300m, 3, Hoje), Nada, 0m, 0m))!;
        comDataDeHoje.Texto.Should().NotContain("venceu há", "data que não é passado não vira prazo");
    }

    [Fact]
    public void Sem_vencido_fala_do_que_vence_hoje()
    {
        var varios = RegraDoDestaqueDoDia.Escolher(new(Hoje, Nada, new(4155.05m, 3), 100m, 5000m))!;
        varios.Tipo.Should().Be(DestaqueDoDia.VenceHoje);
        varios.Texto.Should().Be("Vencem hoje " + R("4.155,05") + " a receber, em 3 títulos.");
        Destaques(varios).Should().Equal(R("4.155,05"), "3 títulos");

        RegraDoDestaqueDoDia.Escolher(new(Hoje, Nada, new(50m, 1), 0m, 0m))!.Texto.Should().Be("Vence hoje " + R("50,00") + " a receber, em 1 título.");
    }

    [Fact]
    public void Sem_vencido_e_sem_vencimento_hoje_fala_de_quanto_falta_para_o_previsto_do_mes()
    {
        var d = RegraDoDestaqueDoDia.Escolher(new(Hoje, Nada, Nada, 41907.30m, 78412.55m))!;
        d.Tipo.Should().Be(DestaqueDoDia.FaltaParaOPrevisto);
        d.Texto.Should().Be("Faltam " + R("36.505,25") + " para o recebido de novembro alcançar o previsto de " + R("78.412,55") + ".");
        Destaques(d).Should().Equal(R("36.505,25"), R("78.412,55"));
    }

    [Theory]
    [InlineData(0, 0)]          // nada previsto
    [InlineData(500, 500)]      // recebido igual ao previsto
    [InlineData(900, 500)]      // recebido acima do previsto
    public void Sem_dado_suficiente_nao_ha_frase(decimal recebido, decimal previsto)
    {
        RegraDoDestaqueDoDia.Escolher(new(Hoje, Nada, Nada, recebido, previsto)).Should().BeNull("sem o que dizer, o bloco não aparece: nunca um palpite");
    }

    [Fact]
    public void Valor_sem_quantidade_ou_quantidade_sem_valor_nao_viram_frase()
    {
        RegraDoDestaqueDoDia.Escolher(new(Hoje, new(100m, 0), new(0m, 2), 0m, 0m)).Should().BeNull();
    }

    [Fact]
    public void O_painel_do_motor_entrega_a_frase_pela_mesma_regra()
    {
        var painel = new PainelFinanceiro(Hoje, new(6066.44m, 2, new DateOnly(2026, 10, 21)), Nada, Nada, Nada, 0m, [], null, 100m, 0m, 100m, 5000m, [], [], [], null);
        painel.Destaque!.Texto.Should().Be(RegraDoDestaqueDoDia.Escolher(new(Hoje, painel.AReceberVencido, painel.AReceberHoje, 100m, 5000m))!.Texto);
        (painel with { AReceberVencido = Nada, EntradasPrevistasNoMes = 0m }).Destaque.Should().BeNull();
    }
}
