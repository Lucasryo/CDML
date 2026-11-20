using CDML.Web.Design;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>Dinheiro e data em pt-BR fixo, como a tela desenha e como lê o que a pessoa digitou.</summary>
public class FormatoTests
{
    [Theory]
    [InlineData(1234.56, false, "", "1.234", ",56", SentidoDoValor.Neutro)]
    [InlineData(1234.56, true, "+", "1.234", ",56", SentidoDoValor.Entrada)]
    [InlineData(-15881.2, false, "−", "15.881", ",20", SentidoDoValor.Saida)]
    [InlineData(0, true, "", "0", ",00", SentidoDoValor.Zero)]
    [InlineData(0.005, false, "", "0", ",01", SentidoDoValor.Neutro)]
    public void Dinheiro_separa_sinal_inteiro_e_centavos_e_o_sinal_vem_sempre_escrito(double valor, bool comSinal, string sinal, string inteiro, string centavos, SentidoDoValor sentido)
    {
        Formato.Partes((decimal)valor, comSinal).Should().Be(new PartesDoDinheiro(sinal, inteiro, centavos, sentido));
    }

    [Fact]
    public void Dinheiro_em_texto_usa_espaco_que_nao_quebra_e_menos_tipografico()
    {
        Formato.Dinheiro(487.92m).Should().Be("R$ 487,92");
        Formato.Dinheiro(-1850m).Should().Be("−R$ 1.850,00");
    }

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1234,56", 1234.56)]
    [InlineData("1234.56", 1234.56)]
    [InlineData("R$ 10", 10)]
    [InlineData("  500 ", 500)]
    public void Le_o_dinheiro_digitado_nos_jeitos_comuns(string texto, double esperado)
    {
        Formato.LerDinheiro(texto).Should().Be((decimal)esperado);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    public void Dinheiro_ilegivel_vira_nulo_e_nunca_zero(string texto)
    {
        Formato.LerDinheiro(texto).Should().BeNull();
    }

    [Fact]
    public void Le_datas_e_recusa_o_que_nao_e_data()
    {
        Formato.LerData("12/11/2026").Should().Be(new DateOnly(2026, 11, 12));
        Formato.LerData("12112026").Should().Be(new DateOnly(2026, 11, 12));
        Formato.LerData("31/02/2026").Should().BeNull();
        Formato.LerData("amanhã").Should().BeNull();
    }

    [Theory]
    [InlineData(0, "hoje")]
    [InlineData(1, "amanhã")]
    [InlineData(-1, "ontem")]
    [InlineData(-6, "há 6 dias")]
    [InlineData(3, "em 3 dias")]
    [InlineData(8, "20 nov")]
    public void Data_relativa_das_listas(int dias, string esperado)
    {
        var hoje = new DateOnly(2026, 11, 12);
        Formato.DataRelativa(hoje.AddDays(dias), hoje).Should().Be(esperado);
    }

    [Fact]
    public void Dia_e_mes_por_extenso_comecam_com_maiuscula()
    {
        Formato.DiaPorExtenso(new DateOnly(2026, 11, 12)).Should().Be("Quinta-feira, 12/11/2026.");
        Formato.Mes(2026, 11).Should().Be("Novembro de 2026");
    }

    [Fact]
    public void Instante_gravado_em_UTC_aparece_no_horario_de_Brasilia()
    {
        var utc = new DateTimeOffset(2026, 11, 13, 2, 30, 0, TimeSpan.Zero);   // 23h30 de 12/11 em Brasília
        Formato.DataHora(utc).Should().Be("12/11/2026 às 23:30");
        Formato.Hora(utc).Should().Be("23:30");
        Formato.DataHora(new DateTimeOffset(2026, 11, 12, 23, 30, 0, TimeSpan.FromHours(-3))).Should().Be("12/11/2026 às 23:30");
    }

    [Theory]
    [InlineData(0, "0 parcelas")]
    [InlineData(1, "1 parcela")]
    [InlineData(2, "2 parcelas")]
    [InlineData(1000, "1000 parcelas")]
    public void Quantidade_concorda_com_a_palavra(int quantidade, string esperado) =>
        Formato.Quantos(quantidade, "parcela", "parcelas").Should().Be(esperado);

    /// <summary>Achado do robô (defeitos.md D1): o Blazor manda a hora do campo de hora com segundos.</summary>
    [Theory]
    [InlineData("14:30", 14, 30)]
    [InlineData("14:30:00", 14, 30)]
    [InlineData(" 08:05 ", 8, 5)]
    public void Hora_do_campo_de_hora_vale_com_e_sem_segundos(string texto, int h, int m) =>
        CDML.Web.Design.Formato.LerHora(texto).Should().Be(new TimeOnly(h, m));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("25:00")]
    [InlineData("1430")]
    public void Hora_ilegivel_fica_nula(string? texto) => CDML.Web.Design.Formato.LerHora(texto).Should().BeNull();

    [Theory]
    [InlineData(0, "0 min")]
    [InlineData(45, "45 min")]
    [InlineData(60, "1 h")]
    [InlineData(281, "4 h 41 min")]
    public void Espera_longa_vira_horas_e_minutos(int minutos, string esperado) =>
        CDML.Web.Design.Formato.Minutos(minutos).Should().Be(esperado, "\"281 min\" no Meu dia é texto de máquina (UX do consultório, 20/11)");
}
