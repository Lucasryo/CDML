using System.Globalization;
using CDML.Aplicacao.Portas;
using CDML.Integracoes.Pix;
using FluentAssertions;

namespace CDML.Testes.Integracoes;

public class PixTests
{
    private readonly GeradorDePixEstatico _gerador = new();

    /// <summary>Exemplo do Manual do BR Code (BCB, v2.0.1, seção 2.2): 270 caracteres, CRC AD38.</summary>
    private const string ExemploDoManualDoBrCode =
        "00020104141234567890123426580014BR.GOV.BCB.PIX0136123e4567-e12b-12d1-a456-426655440000" +
        "27300012BR.COM.OUTRO011001234567895204000053039865406123.455802BR5917NOME DO RECEBEDOR" +
        "6008BRASILIA61087007490062190515RP12345678-201980390012BR.COM.OUTRO01190123.ABCD.3456.WXYZ6304AD38";

    /// <summary>Exemplo de PIX estático do Manual de Padrões para Iniciação do Pix (BCB), chave aleatória, sem valor.</summary>
    private const string ExemploEstaticoDoManualDoPix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR" +
        "5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    [Fact]
    public void Crc_confere_com_o_exemplo_oficial_do_manual_do_BR_Code()
    {
        ExemploDoManualDoBrCode.Should().HaveLength(270);
        var semCrc = ExemploDoManualDoBrCode[..^4];

        Crc16.Calcular(semCrc).Should().Be("AD38");
        CrcIndependente(semCrc).Should().Be("AD38");
    }

    [Fact]
    public void Gera_exatamente_o_exemplo_estatico_do_manual_do_Pix()
    {
        var payload = GeradorDePixEstatico.MontarPayload(
            new CobrancaPix("123e4567-e12b-12d1-a456-426655440000", "Fulano de Tal", "BRASILIA", null, "", null));

        payload.Should().Be(ExemploEstaticoDoManualDoPix);
    }

    [Theory]
    [InlineData("00020101021226700014br.gov.bcb.pix2548pix.example.com/8b3da2f39a4140d1a91abd93113bd4415204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***630464E4")]
    [InlineData("00020126400014br.gov.bcb.pix0118fulano@example.com5204000053039865802BR5913FULANO DE TAL6009SAO PAULO62070503***63049F63")]
    public void Crc_confere_com_os_demais_exemplos_conferidos_pelo_Radar(string payload)
    {
        Crc16.Calcular(payload[..^4]).Should().Be(payload[^4..]);
        CrcIndependente(payload[..^4]).Should().Be(payload[^4..]);
    }

    [Fact]
    public void Vetor_padrao_do_CRC16_CCITT_FALSE()
    {
        Crc16.Calcular("123456789").Should().Be("29B1");
    }

    [Fact]
    public void Reproduz_os_exemplos_com_email_e_com_valor_e_txid()
    {
        GeradorDePixEstatico.MontarPayload(new CobrancaPix("fulano@example.com", "FULANO DE TAL", "SAO PAULO", null, "", null))
            .Should().Be("00020126400014br.gov.bcb.pix0118fulano@example.com5204000053039865802BR5913FULANO DE TAL6009SAO PAULO62070503***63049F63");
        GeradorDePixEstatico.MontarPayload(new CobrancaPix("00000000-0000-4000-8000-000000000000", "FULANO DE TAL", "SAO PAULO", 10.50m, "PEDIDO123", null))
            .Should().Be("00020126580014br.gov.bcb.pix013600000000-0000-4000-8000-000000000000520400005303986540510.505802BR5913FULANO DE TAL6009SAO PAULO62130509PEDIDO12363041174");
    }

    [Fact]
    public void Payload_com_valor_mensagem_e_identificador_tem_os_campos_certos_e_crc_conferido()
    {
        var pix = _gerador.Gerar(new CobrancaPix(
            "financeiro@clinicaficticia.com.br", "Clínica Fictícia São João", "São José dos Campos", 150.5m, "REC-2026/000123", "Recibo de consulta"));

        var campos = LerTlv(pix.CopiaECola);
        campos["00"].Should().Be("01");
        campos["52"].Should().Be("0000");
        campos["53"].Should().Be("986");
        campos["54"].Should().Be("150.50");
        campos["58"].Should().Be("BR");
        campos["59"].Should().Be("Clinica Ficticia Sao Joao");
        campos["60"].Should().Be("Sao Jose dos Ca", "a cidade tem no máximo 15 caracteres");
        LerTlv(campos["62"])["05"].Should().Be("REC2026000123", "o identificador só tem letras e números");

        var conta = LerTlv(campos["26"]);
        conta["00"].Should().Be("br.gov.bcb.pix");
        conta["01"].Should().Be("financeiro@clinicaficticia.com.br");
        conta["02"].Should().Be("Recibo de consulta");

        pix.CopiaECola[^8..^4].Should().Be("6304");
        CrcIndependente(pix.CopiaECola[..^4]).Should().Be(pix.CopiaECola[^4..]);
    }

    [Fact]
    public void Nome_e_identificador_longos_sao_cortados_nos_limites()
    {
        var campos = LerTlv(GeradorDePixEstatico.MontarPayload(new CobrancaPix(
            "+5521990000000", "Centro de Diagnóstico Médico Fictício Ltda", "Rio", 10m, new string('A', 40), null)));

        campos["59"].Should().Be("Centro de Diagnostico Med").And.HaveLength(25);
        LerTlv(campos["62"])["05"].Should().HaveLength(25);
    }

    [Fact]
    public void Mensagem_e_cortada_para_o_campo_26_caber_em_99_caracteres()
    {
        var campos = LerTlv(GeradorDePixEstatico.MontarPayload(new CobrancaPix(
            "123e4567-e12b-12d1-a456-426655440000", "Fulano", "Rio", null, "X1", new string('m', 200))));

        campos["26"].Length.Should().BeLessOrEqualTo(99);
        LerTlv(campos["26"])["02"].Should().HaveLength(99 - 18 - 40 - 4);
    }

    [Fact]
    public void Sem_valor_o_campo_54_nao_aparece()
    {
        LerTlv(GeradorDePixEstatico.MontarPayload(new CobrancaPix("11222333000181", "Fulano", "Rio", null, "A", null)))
            .Should().NotContainKey("54");
    }

    [Theory]
    [InlineData("529.982.247-25", TipoDeChavePix.Cpf, "52998224725")]
    [InlineData("11.222.333/0001-81", TipoDeChavePix.Cnpj, "11222333000181")]
    [InlineData("12.ABC.345/01DE-35", TipoDeChavePix.Cnpj, "12ABC34501DE35")]
    [InlineData("Financeiro@ClinicaFicticia.com.br", TipoDeChavePix.Email, "financeiro@clinicaficticia.com.br")]
    [InlineData("+55 (21) 99000-0000", TipoDeChavePix.Telefone, "+5521990000000")]
    [InlineData("(11) 3000-0000", TipoDeChavePix.Telefone, "+551130000000")]
    [InlineData("123E4567-E12B-12D1-A456-426655440000", TipoDeChavePix.Aleatoria, "123e4567-e12b-12d1-a456-426655440000")]
    public void Chaves_validas_sao_reconhecidas_e_normalizadas(string chave, TipoDeChavePix tipo, string valor)
    {
        ValidadorDeChavePix.Ler(chave).Should().Be(new ChavePix(tipo, valor));
    }

    [Theory]
    [InlineData("")]
    [InlineData("529.982.247-26")]
    [InlineData("11.222.333/0001-82")]
    [InlineData("nome@")]
    [InlineData("+1 555 0100")]
    [InlineData("12345")]
    [InlineData("111.111.111-11")]
    public void Chaves_invalidas_tem_motivo_em_portugues(string chave)
    {
        ValidadorDeChavePix.Validar(chave).Should().NotBeNullOrWhiteSpace();
        var acao = () => GeradorDePixEstatico.MontarPayload(new CobrancaPix(chave, "Fulano", "Rio", null, "A", null));
        acao.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10.555)]
    public void Valor_zero_negativo_ou_com_mais_de_duas_casas_e_recusado(double valor)
    {
        var acao = () => GeradorDePixEstatico.MontarPayload(
            new CobrancaPix("11222333000181", "Fulano", "Rio", (decimal)valor, "A", null));

        acao.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Nome_ou_cidade_vazios_sao_recusados()
    {
        var semNome = () => GeradorDePixEstatico.MontarPayload(new CobrancaPix("11222333000181", " ", "Rio", null, "A", null));
        var semCidade = () => GeradorDePixEstatico.MontarPayload(new CobrancaPix("11222333000181", "Fulano", "  ", null, "A", null));

        semNome.Should().Throw<ArgumentException>().WithMessage("*nome*");
        semCidade.Should().Throw<ArgumentException>().WithMessage("*cidade*");
    }

    [Fact]
    public void Qr_code_sai_em_svg_escalavel()
    {
        var pix = _gerador.Gerar(new CobrancaPix("11222333000181", "Fulano", "Rio", 1m, "A", null));

        pix.QrCodeSvg.Should().Contain("<svg").And.Contain("viewBox");
    }

    /// <summary>CRC16-CCITT-FALSE por tabela, escrito de novo aqui para não conferir o código com ele mesmo.</summary>
    private static string CrcIndependente(string texto)
    {
        var tabela = new int[256];
        for (var i = 0; i < 256; i++)
        {
            var v = i << 8;
            for (var j = 0; j < 8; j++)
            {
                v = (v & 0x8000) != 0 ? (v << 1) ^ 0x1021 : v << 1;
            }

            tabela[i] = v & 0xFFFF;
        }

        var crc = 0xFFFF;
        foreach (var c in texto)
        {
            crc = ((crc << 8) ^ tabela[((crc >> 8) ^ (byte)c) & 0xFF]) & 0xFFFF;
        }

        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, string> LerTlv(string texto)
    {
        var campos = new Dictionary<string, string>();
        var i = 0;
        while (i < texto.Length)
        {
            var id = texto.Substring(i, 2);
            var tamanho = int.Parse(texto.AsSpan(i + 2, 2), CultureInfo.InvariantCulture);
            campos[id] = texto.Substring(i + 4, tamanho);
            i += 4 + tamanho;
        }

        return campos;
    }
}
