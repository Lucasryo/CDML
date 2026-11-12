using System.Globalization;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

public class LeitorDeBoletoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    /// <summary>Monta um boleto bancário fictício válido (código de barras e linha digitável).</summary>
    public static string BoletoBancario(string banco, DateOnly? vencimento, decimal valor, string campoLivre = "1234567890123456789012345")
    {
        var fator = vencimento is { } v ? LeitorDeBoleto.FatorDa(v).ToString("0000", CultureInfo.InvariantCulture) : "0000";
        var valorTexto = ((long)(valor * 100)).ToString("0000000000", CultureInfo.InvariantCulture);
        var semDv = banco + "9" + fator + valorTexto + campoLivre;
        var dv = LeitorDeBoleto.Modulo11Bancario(semDv);
        var codigo = banco + "9" + dv + fator + valorTexto + campoLivre;
        return LeitorDeBoleto.LinhaDoCodigoBancario(codigo);
    }

    /// <summary>Monta uma conta de consumo fictícia (48 dígitos).</summary>
    public static string ContaDeConsumo(char segmento, char identificador, decimal valor)
    {
        var valorTexto = ((long)(valor * 100)).ToString("00000000000", CultureInfo.InvariantCulture);
        var resto = "00010000000020261130123456789".PadRight(29, '0')[..29];
        var semDv = "8" + segmento + identificador + valorTexto + resto;
        var dv = identificador is '6' or '7' ? LeitorDeBoleto.Modulo10(semDv) : LeitorDeBoleto.Modulo11Arrecadacao(semDv);
        var codigo = semDv[..3] + dv + semDv[3..];
        return LeitorDeBoleto.LinhaDoCodigoDeConcessionaria(codigo);
    }

    [Fact]
    public void Le_banco_valor_e_vencimento_do_boleto_no_fator_novo()
    {
        var linha = BoletoBancario("001", new DateOnly(2026, 11, 20), 1234.56m);

        var b = LeitorDeBoleto.Ler(linha, Hoje);

        linha.Should().HaveLength(47);
        b.Tipo.Should().Be(TipoDeBoleto.Bancario);
        b.CodigoDoBanco.Should().Be("001");
        b.NomeDoBanco.Should().Be("Banco do Brasil");
        b.Valor.Should().Be(1234.56m);
        b.Vencimento.Should().Be(new DateOnly(2026, 11, 20));
        b.CodigoDeBarras.Should().HaveLength(44);
    }

    [Fact]
    public void Fator_de_vencimento_reiniciou_em_1000_no_dia_22_de_fevereiro_de_2025()
    {
        LeitorDeBoleto.DataDoFator(9999, new DateOnly(2025, 1, 10)).Should().Be(new DateOnly(2025, 2, 21));
        LeitorDeBoleto.DataDoFator(1000, new DateOnly(2025, 3, 1)).Should().Be(new DateOnly(2025, 2, 22));
        LeitorDeBoleto.DataDoFator(1000, new DateOnly(2000, 6, 1)).Should().Be(new DateOnly(2000, 7, 3), "no ciclo antigo o fator 1000 era 03/07/2000");
        LeitorDeBoleto.FatorDa(new DateOnly(2025, 2, 22)).Should().Be(1000);
        LeitorDeBoleto.FatorDa(new DateOnly(2025, 2, 21)).Should().Be(9999);
        LeitorDeBoleto.DataDoFator(0, Hoje).Should().BeNull();
    }

    [Fact]
    public void Aceita_linha_com_pontos_e_espacos_e_o_codigo_de_barras_de_44()
    {
        var linha = BoletoBancario("341", new DateOnly(2026, 12, 5), 89.9m);
        var mascarada = $"{linha[..5]}.{linha[5..10]} {linha[10..15]}.{linha[15..21]} {linha[21..26]}.{linha[26..32]} {linha[32]} {linha[33..]}";
        LeitorDeBoleto.Ler(mascarada, Hoje).Valor.Should().Be(89.90m);
        var codigo = LeitorDeBoleto.Ler(linha, Hoje).CodigoDeBarras;
        LeitorDeBoleto.Ler(codigo, Hoje).Vencimento.Should().Be(new DateOnly(2026, 12, 5));
    }

    [Fact]
    public void Digito_trocado_num_bloco_e_recusado_dizendo_qual_bloco()
    {
        var linha = BoletoBancario("237", new DateOnly(2026, 11, 30), 500m).ToCharArray();
        linha[12] = linha[12] == '9' ? '0' : (char)(linha[12] + 1);

        var acao = () => LeitorDeBoleto.Ler(new string(linha), Hoje);

        acao.Should().Throw<RegraVioladaException>().WithMessage("O 2º bloco*").Which.Campo.Should().Be("linhaDigitavel");
    }

    [Fact]
    public void Digito_geral_errado_e_recusado()
    {
        var linha = BoletoBancario("104", new DateOnly(2026, 11, 30), 500m).ToCharArray();
        linha[32] = linha[32] == '9' ? '1' : (char)(linha[32] + 1);

        var acao = () => LeitorDeBoleto.Ler(new string(linha), Hoje);

        acao.Should().Throw<RegraVioladaException>().WithMessage("*dígito verificador geral*");
    }

    [Fact]
    public void Tamanho_errado_explica_os_tamanhos_aceitos()
    {
        var acao = () => LeitorDeBoleto.Ler("1234", Hoje);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*47*48*44*");
    }

    [Theory]
    [InlineData('6')]
    [InlineData('8')]
    public void Conta_de_consumo_le_valor_e_segmento_e_nao_inventa_vencimento(char identificador)
    {
        var linha = ContaDeConsumo('3', identificador, 152.46m);

        var b = LeitorDeBoleto.Ler(linha, Hoje);

        linha.Should().HaveLength(48);
        b.Tipo.Should().Be(TipoDeBoleto.Concessionaria);
        b.Valor.Should().Be(152.46m);
        b.Segmento.Should().Be("Energia elétrica e gás");
        b.Vencimento.Should().BeNull();
        b.Observacao.Should().Contain("confira a data");
    }

    [Fact]
    public void Conta_de_consumo_com_bloco_errado_e_recusada()
    {
        var linha = ContaDeConsumo('2', '6', 80m).ToCharArray();
        linha[40] = linha[40] == '9' ? '0' : (char)(linha[40] + 1);

        var acao = () => LeitorDeBoleto.Ler(new string(linha), Hoje);

        acao.Should().Throw<RegraVioladaException>().WithMessage("O 4º bloco*");
    }
}

public class LeitorDeBoletoComExemploOficialTests
{
    [Fact]
    public void Exemplo_publico_da_FEBRABAN_confere_e_fator_de_15_11_2026_e_1631()
    {
        var b = LeitorDeBoleto.Ler("03399.02827 03356.661243 57800.201014 8 20460000027371", new DateOnly(2026, 11, 12));
        b.CodigoDoBanco.Should().Be("033");
        b.Valor.Should().Be(273.71m);
        LeitorDeBoleto.FatorDa(new DateOnly(2026, 11, 15)).Should().Be(1631);
    }
}
