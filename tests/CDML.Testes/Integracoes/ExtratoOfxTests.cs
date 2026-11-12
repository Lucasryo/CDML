using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Integracoes.Extrato;
using FluentAssertions;

namespace CDML.Testes.Integracoes;

/// <summary>Cada variação de OFX tem um arquivo fictício em Exemplos/ (gerado com dados inventados).</summary>
public class ExtratoOfxTests
{
    private readonly ImportadorDeExtrato _importador = new();

    private PreviaDeExtrato Ler(string arquivo)
    {
        using var stream = Exemplos.Abrir(arquivo);
        return _importador.Ler(stream, arquivo, FormatoDeExtrato.Ofx, null);
    }

    private PreviaDeExtrato LerTexto(string texto)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(texto));
        return _importador.Ler(stream, "teste.ofx", FormatoDeExtrato.Ofx, null);
    }

    private static DateOnly D(int a, int m, int d) => new(a, m, d);

    [Fact]
    public void Sgml_sem_fechamento_em_windows_1252_de_conta_corrente()
    {
        var previa = Ler("ofx1-sgml-1252-conta.ofx");

        previa.Banco.Should().Be("999");
        previa.Agencia.Should().Be("0001-9");
        previa.Conta.Should().Be("00000-1");
        previa.Inicio.Should().Be(D(2026, 10, 1));
        previa.Fim.Should().Be(D(2026, 10, 31));
        previa.SaldoFinal.Should().Be(2494.66m);
        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 5), 350.00m, "Pix recebido - João da Silva Fictício", "20261005001", "100001", null),
            new LinhaDeExtrato(D(2026, 10, 6), -89.90m, "Pagamento de conta de água", "20261006002", "100002", null),
            new LinhaDeExtrato(D(2026, 10, 10), 1234.56m, "Crédito convênio fictício - lote 12", "20261010003", "100003", null));
        previa.Recusadas.Should().ContainSingle().Which.Motivo.Should().Contain("saldo");
        previa.Recusadas[0].NumeroDaLinha.Should().BeGreaterThan(20, "o número é o da linha do <STMTTRN> no arquivo");
        previa.Recusadas[0].Conteudo.Should().Contain("Saldo Anterior");
    }

    [Fact]
    public void Cartao_de_credito_em_sgml_com_tags_fechadas_e_utf8()
    {
        var previa = Ler("ofx1-sgml-fechado-utf8-cartao.ofx");

        previa.Banco.Should().Be("BANCO FICTICIO", "cartão não tem BANKID; vale a instituição do cabeçalho");
        previa.Agencia.Should().BeNull();
        previa.Conta.Should().Be("cartao-ficticio-0001");
        previa.SaldoFinal.Should().Be(-445.50m);
        previa.Linhas.Select(l => l.Valor).Should().Equal(-45.50m, -1200.00m, 800.00m);
        previa.Linhas[1].Descricao.Should().Be("Material médico fictício - Parcela 1/3");
        previa.Recusadas.Should().BeEmpty();
    }

    [Fact]
    public void Ofx2_em_xml_com_milissegundos_fuso_entidade_e_nome_mais_memo()
    {
        var previa = Ler("ofx2-xml-utf8-conta.ofx");

        previa.Conta.Should().Be("11111-2");
        previa.Inicio.Should().Be(D(2026, 10, 1));
        previa.Fim.Should().Be(D(2026, 10, 31));
        previa.SaldoFinal.Should().Be(424.75m);
        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 2), 500.00m, "TED RECEBIDA - Clínica & Laboratório Fictício", "A1B2C3", "778899", null),
            new LinhaDeExtrato(D(2026, 10, 3), -75.25m, "TARIFA", "A1B2C4", null, null));
        previa.Recusadas.Should().BeEmpty();
    }

    [Fact]
    public void Arquivo_que_declara_1252_mas_vem_em_utf8_e_lido_sem_estragar_acentos()
    {
        Ler("ofx1-declara-1252-manda-utf8.ofx").Linhas.Single().Descricao.Should().Be("Depósito em espécie - recepção");
    }

    [Fact]
    public void Latin1_com_linhas_em_branco_antes_so_data_fuso_gmt_e_tags_misturadas()
    {
        var previa = Ler("ofx1-latin1-gmt-misturado.ofx");

        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 8), -30.00m, "Pão e café da recepção", "L1", null, null),
            new LinhaDeExtrato(D(2026, 10, 9), 410.00m, "Transferência de terceiro", "L2", null, null));
        previa.SaldoFinal.Should().Be(380.00m);
        previa.Inicio.Should().Be(D(2026, 10, 8), "sem DTSTART, vale a primeira data dos lançamentos");
    }

    [Fact]
    public void Virgula_decimal_fitid_vazio_e_fitid_repetido()
    {
        var previa = Ler("ofx1-virgula-fitid.ofx");

        previa.Linhas.Select(l => l.Valor).Should().Equal(-1234.56m, 150.00m, 99.90m, 10.10m);
        previa.Linhas.Select(l => l.IdentificadorNoBanco).Should().Equal("R1", null, "R2", "R2#2");
        previa.SaldoFinal.Should().Be(-984.56m);
    }

    [Fact]
    public void O_sinal_do_valor_manda_e_nao_o_tipo_da_transacao()
    {
        // Bancos usam PAYMENT, OTHER, CHECK ou FEE para qualquer coisa: o valor positivo continua entrada.
        Ler("ofx1-sinal-pelo-tipo.ofx").Linhas.Select(l => l.Valor).Should().Equal(500.00m, 120.00m, 12.50m);

        var previa = LerTexto("<OFX><BANKTRANLIST>" +
            "<STMTTRN><TRNTYPE>PAYMENT<DTPOSTED>20261001<TRNAMT>-10.00<FITID>1<MEMO>Pix enviado</STMTTRN>" +
            "<STMTTRN><TRNTYPE>DEBIT<DTPOSTED>20261002<TRNAMT>10.00<FITID>2<MEMO>Estorno da compra</STMTTRN>" +
            "</BANKTRANLIST></OFX>");
        previa.Linhas.Select(l => l.Valor).Should().Equal(-10.00m, 10.00m);
    }

    [Fact]
    public void Stmttrn_sem_fechamento_e_fechado_pelo_proximo()
    {
        var previa = LerTexto("<OFX><BANKTRANLIST>\n" +
            "<STMTTRN>\n<DTPOSTED>20261001\n<TRNAMT>-10.00\n<FITID>1\n" +
            "<STMTTRN>\n<DTPOSTED>20261002\n<TRNAMT>20.00\n<FITID>2\n<MEMO>Segundo\n" +
            "</BANKTRANLIST></OFX>");

        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 1), -10.00m, "Sem descrição no extrato", "1", null, null),
            new LinhaDeExtrato(D(2026, 10, 2), 20.00m, "Segundo", "2", null, null));
    }

    [Fact]
    public void Menor_que_solto_no_texto_nao_vira_tag()
    {
        var previa = LerTexto("<OFX><STMTTRN><DTPOSTED>20261001<TRNAMT>5.00<FITID>1<MEMO>Pagto <5% de taxa & juros 1 < 2</STMTTRN></OFX>");

        previa.Linhas.Single().Descricao.Should().Be("Pagto <5% de taxa & juros 1 < 2");
    }

    [Fact]
    public void Linhas_ruins_sao_recusadas_uma_a_uma_com_motivo_e_as_boas_entram()
    {
        var previa = Ler("ofx1-linhas-ruins.ofx");

        previa.Linhas.Select(l => l.Descricao).Should().Equal("Linha boa 1", "Linha boa 2");
        previa.Recusadas.Select(r => r.Motivo).Should().SatisfyRespectively(
            m => m.Should().Contain("Data \"20261345\" inválida"),
            m => m.Should().Contain("sem valor"),
            m => m.Should().Contain("\"abc\" não é um número"),
            m => m.Should().Contain("Valor zero"));
        previa.Recusadas.Select(r => r.NumeroDaLinha).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Duas_contas_le_a_primeira_e_avisa()
    {
        var previa = Ler("ofx1-duas-contas.ofx");

        previa.Conta.Should().Be("22222-3");
        previa.Linhas.Should().ContainSingle().Which.Descricao.Should().Be("Conta 1");
        previa.Recusadas.Should().ContainSingle().Which.Motivo.Should().Contain("mais de uma conta");
    }

    [Fact]
    public void Mesma_conta_em_dois_blocos_junta_os_lancamentos()
    {
        var bloco = "<STMTTRNRS><STMTRS><BANKACCTFROM><BANKID>999<ACCTID>1-1</BANKACCTFROM><BANKTRANLIST>{0}</BANKTRANLIST></STMTRS></STMTTRNRS>";
        var previa = LerTexto("<OFX><BANKMSGSRSV1>" +
            string.Format(System.Globalization.CultureInfo.InvariantCulture, bloco, "<STMTTRN><DTPOSTED>20260901<TRNAMT>1.00<FITID>a<MEMO>Setembro</STMTTRN>") +
            string.Format(System.Globalization.CultureInfo.InvariantCulture, bloco, "<STMTTRN><DTPOSTED>20261001<TRNAMT>2.00<FITID>b<MEMO>Outubro</STMTTRN>") +
            "</BANKMSGSRSV1></OFX>");

        previa.Linhas.Select(l => l.Descricao).Should().Equal("Setembro", "Outubro");
        previa.Recusadas.Should().BeEmpty();
    }

    [Fact]
    public void Arquivo_cortado_le_o_que_veio_inteiro_e_recusa_o_resto()
    {
        var previa = Ler("ofx1-cortado.ofx");

        previa.Linhas.Should().ContainSingle().Which.Descricao.Should().Be("Inteiro");
        previa.Recusadas.Should().ContainSingle().Which.Motivo.Should().Contain("sem valor");
    }

    [Fact]
    public void Arquivo_que_nao_e_ofx_e_recusado_inteiro_com_o_que_fazer()
    {
        var previa = Ler("nao-e-ofx.ofx");

        previa.Linhas.Should().BeEmpty();
        previa.Recusadas.Should().ContainSingle().Which.Should().Match<LinhaRecusada>(r => r.NumeroDaLinha == 0 && r.Motivo.Contains("exporte o extrato no formato OFX"));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x00, 0x01, 0xFF, 0xFE, 0x3C })]
    public void Arquivo_vazio_ou_binario_nunca_lanca_excecao(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);

        var previa = _importador.Ler(stream, "x.ofx", FormatoDeExtrato.Ofx, null);

        previa.Linhas.Should().BeEmpty();
        previa.Recusadas.Should().ContainSingle();
    }

    [Fact]
    public void Ofx_sem_lancamentos_diz_que_nao_ha_lancamentos()
    {
        var previa = LerTexto("<OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKACCTFROM><ACCTID>1</BANKACCTFROM><BANKTRANLIST><DTSTART>20261001<DTEND>20261031</BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>");

        previa.Linhas.Should().BeEmpty();
        previa.Recusadas.Single().Motivo.Should().Contain("não tem lançamentos");
    }

    [Theory]
    [InlineData("20261005", 2026, 10, 5)]
    [InlineData("20261005120000", 2026, 10, 5)]
    [InlineData("20261005235959.123", 2026, 10, 5)]
    [InlineData("20261005120000[-3:BRT]", 2026, 10, 5)]
    [InlineData("20261005000000[-03:EST]", 2026, 10, 5)]
    [InlineData("20261005030000[0:GMT]", 2026, 10, 5)]
    [InlineData("20261005120000[+5.30:IST]", 2026, 10, 5)]
    [InlineData("20261005120000 [-3]", 2026, 10, 5)]
    public void Datas_do_ofx_valem_o_dia_escrito(string texto, int a, int m, int d)
    {
        var previa = LerTexto($"<OFX><STMTTRN><DTPOSTED>{texto}<TRNAMT>1.00<FITID>x<MEMO>m</STMTTRN></OFX>");

        previa.Linhas.Single().Data.Should().Be(D(a, m, d));
    }

    [Fact]
    public void Muitos_lancamentos_sao_lidos_rapido()
    {
        var corpo = new StringBuilder("<OFX><BANKTRANLIST>");
        for (var i = 0; i < 5000; i++)
        {
            corpo.Append(System.Globalization.CultureInfo.InvariantCulture, $"<STMTTRN><DTPOSTED>20261001<TRNAMT>-{i % 100 + 1}.00<FITID>{i}<MEMO>Lançamento {i}</STMTTRN>\n");
        }

        var relogio = System.Diagnostics.Stopwatch.StartNew();
        var previa = LerTexto(corpo.Append("</BANKTRANLIST></OFX>").ToString());

        previa.Linhas.Should().HaveCount(5000);
        relogio.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }
}
