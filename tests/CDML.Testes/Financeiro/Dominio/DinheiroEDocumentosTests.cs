using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

public class DinheiroTests
{
    [Fact]
    public void Dividir_poe_a_sobra_de_centavos_na_primeira_parcela_e_a_soma_bate()
    {
        var partes = Dinheiro.Dividir(100m, 3);

        partes.Should().Equal(33.34m, 33.33m, 33.33m);
        partes.Sum().Should().Be(100m);
    }

    [Fact]
    public void Dividir_3500_em_3_como_no_mockup_aprovado()
    {
        Dinheiro.Dividir(3500m, 3).Should().Equal(1166.68m, 1166.66m, 1166.66m);
    }

    [Theory]
    [InlineData(0.005, 0.01)]
    [InlineData(2.675, 2.68)]
    [InlineData(-0.005, -0.01)]
    [InlineData(10.004, 10.00)]
    public void Arredondamento_comercial_meio_centavo_vai_para_longe_do_zero(decimal valor, decimal esperado)
    {
        Dinheiro.Arredondar(valor).Should().Be(esperado);
    }

    [Fact]
    public void Ratear_por_centro_de_custo_soma_o_total_e_recusa_quando_nao_da_100()
    {
        Dinheiro.Ratear(100m, [33.33m, 33.33m, 33.34m]).Sum().Should().Be(100m);
        Dinheiro.Ratear(10m, [50m, 50m]).Should().Equal(5m, 5m);
        var acao = () => Dinheiro.Ratear(100m, [50m, 40m]);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*100%*");
    }

    [Fact]
    public void Rateio_do_titulo_recusa_soma_diferente_de_100_e_centro_repetido()
    {
        var centro = Guid.NewGuid();
        var soma = () => RateioDoTitulo.Validar([new ParteDoRateio(centro, 60m), new ParteDoRateio(Guid.NewGuid(), 30m)]);
        soma.Should().Throw<RegraVioladaException>().WithMessage("*soma 90%*");
        var repetido = () => RateioDoTitulo.Validar([new ParteDoRateio(centro, 50m), new ParteDoRateio(centro, 50m)]);
        repetido.Should().Throw<RegraVioladaException>().WithMessage("*duas vezes*");
    }

    [Theory]
    [InlineData(1287.50, "mil duzentos e oitenta e sete reais e cinquenta centavos")]
    [InlineData(1, "um real")]
    [InlineData(0.01, "um centavo")]
    [InlineData(100, "cem reais")]
    [InlineData(101, "cento e um reais")]
    [InlineData(1100, "mil e cem reais")]
    [InlineData(2000000, "dois milhões de reais")]
    [InlineData(2500000, "dois milhões e quinhentos mil reais")]
    public void Valor_por_extenso_para_o_recibo(decimal valor, string esperado)
    {
        Extenso.Reais(valor).Should().Be(esperado);
    }
}

public class DocumentoFiscalTests
{
    [Fact]
    public void Cnpj_alfanumerico_do_exemplo_da_Receita_e_valido()
    {
        DocumentoFiscal.CompletarCnpj("12ABC34501DE").Should().Be("12ABC34501DE35");
        var doc = DocumentoFiscal.Ler("12.abc.345/01de-35");
        doc.Tipo.Should().Be(TipoDeDocumento.Cnpj);
        doc.Numero.Should().Be("12ABC34501DE35");
        doc.Formatado.Should().Be("12.ABC.345/01DE-35");
    }

    [Fact]
    public void Cnpj_so_de_numeros_continua_valido_pela_mesma_conta()
    {
        var cnpj = DocumentoFiscal.CompletarCnpj("112223330001");
        DocumentoFiscal.CnpjValido(cnpj).Should().BeTrue();
        DocumentoFiscal.Ler(cnpj).Formatado.Should().MatchRegex(@"^\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}$");
    }

    [Fact]
    public void Cnpj_com_digito_errado_ou_letra_no_digito_e_recusado_com_frase()
    {
        DocumentoFiscal.CnpjValido("12ABC34501DE36").Should().BeFalse();
        DocumentoFiscal.CnpjValido("12ABC34501DE3A").Should().BeFalse();
        DocumentoFiscal.CnpjValido("00000000000000").Should().BeFalse();
        var acao = () => DocumentoFiscal.Ler("12ABC34501DE36");
        acao.Should().Throw<RegraVioladaException>().WithMessage("CNPJ inválido*").Which.Campo.Should().Be("documento");
    }

    [Fact]
    public void Cpf_valido_invalido_e_repetido()
    {
        var cpf = CpfFicticio("123456789");
        DocumentoFiscal.CpfValido(cpf).Should().BeTrue();
        DocumentoFiscal.Ler(cpf).Formatado.Should().Be($"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}");
        DocumentoFiscal.CpfValido("11111111111").Should().BeFalse();
        DocumentoFiscal.CpfValido(cpf[..10] + ((cpf[10] - '0' + 1) % 10)).Should().BeFalse();
        var tamanho = () => DocumentoFiscal.Ler("123");
        tamanho.Should().Throw<RegraVioladaException>().WithMessage("*11 caracteres (CPF) ou 14 (CNPJ)*");
    }

    /// <summary>Gera um CPF fictício válido a partir de 9 dígitos.</summary>
    public static string CpfFicticio(string nove)
    {
        var d = nove.Select(c => c - '0').ToList();
        for (var tamanho = 9; tamanho <= 10; tamanho++)
        {
            var soma = 0;
            for (var i = 0; i < tamanho; i++)
            {
                soma += d[i] * (tamanho + 1 - i);
            }

            var resto = soma % 11;
            d.Add(resto < 2 ? 0 : 11 - resto);
        }

        return string.Concat(d);
    }
}

public class FaixasDeAtrasoTests
{
    [Fact]
    public void Padrao_do_mockup_comeca_em_1_sem_buraco_nem_sobreposicao()
    {
        var f = FaixasDeAtraso.Padrao;
        f.Faixas.Select(x => x.Nome).Should().Equal("1 a 5 dias", "6 a 15 dias", "16 a 30 dias", "31 a 60 dias", "Acima de 60 dias");
        f.Faixas[0].DeDias.Should().Be(1);
        for (var i = 1; i < f.Faixas.Count; i++)
        {
            f.Faixas[i].DeDias.Should().Be(f.Faixas[i - 1].AteDias!.Value + 1, "cada faixa começa no dia seguinte ao fim da anterior");
        }

        Enumerable.Range(1, 400).Should().OnlyContain(d => f.Faixas.Count(x => x.Contem(d)) == 1);
        f.FaixaDe(5).Nome.Should().Be("1 a 5 dias");
        f.FaixaDe(61).Nome.Should().Be("Acima de 60 dias");
        var hoje = () => f.FaixaDe(0);
        hoje.Should().Throw<RegraVioladaException>().WithMessage("*não está em atraso*");
    }

    [Fact]
    public void Limites_fora_de_ordem_repetidos_ou_vazios_sao_recusados_com_o_campo()
    {
        var decrescente = () => new FaixasDeAtraso([30, 10]);
        decrescente.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("faixasDeAtraso");
        var repetido = () => new FaixasDeAtraso([5, 5]);
        repetido.Should().Throw<RegraVioladaException>();
        var vazia = () => new FaixasDeAtraso([]);
        vazia.Should().Throw<RegraVioladaException>();
        new FaixasDeAtraso([1, 7]).Faixas.Select(x => x.Nome).Should().Equal("1 dia", "2 a 7 dias", "Acima de 7 dias");
    }
}

public class CnpjAlfanumericoVetoresTests
{
    [Theory]
    [InlineData("12ABC34501DE", "35")]
    [InlineData("000000000001", "91")]
    [InlineData("A1B2C3D40001", "93")]
    [InlineData("ZX9K7Q2M0A1B", "52")]
    [InlineData("AA3456780003", "86")]
    public void Digitos_conferem_com_os_vetores_da_pesquisa(string raiz, string dv)
    {
        DocumentoFiscal.CompletarCnpj(raiz).Should().Be(raiz + dv);
        DocumentoFiscal.CnpjValido(raiz + dv).Should().BeTrue();
    }

    [Fact]
    public void Exemplo_com_digito_errado_do_FAQ_e_recusado()
    {
        DocumentoFiscal.CnpjValido("AA345678000329").Should().BeFalse();
    }
}
