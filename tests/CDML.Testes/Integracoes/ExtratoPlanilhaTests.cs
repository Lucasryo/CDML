using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Integracoes.Extrato;
using FluentAssertions;

namespace CDML.Testes.Integracoes;

/// <summary>Planilhas fictícias em Exemplos/: CSV com ; , e tab, Windows-1252 e UTF-8, e XLSX com datas e números de verdade.</summary>
public class ExtratoPlanilhaTests
{
    private readonly ImportadorDeExtrato _importador = new();

    private PreviaDeExtrato Ler(string arquivo, MapeamentoDePlanilha? mapeamento)
    {
        using var stream = Exemplos.Abrir(arquivo);
        return _importador.Ler(stream, arquivo, FormatoDeExtrato.Planilha, mapeamento);
    }

    private SugestaoDeMapeamento Sugerir(string arquivo)
    {
        using var stream = Exemplos.Abrir(arquivo);
        return _importador.Sugerir(stream, arquivo);
    }

    private static DateOnly D(int a, int m, int d) => new(a, m, d);

    private static readonly MapeamentoDePlanilha MapaPontoEVirgula =
        new("Data", "Histórico", "Valor (R$)", null, null, "Documento", "dd/MM/yyyy", 3);

    [Fact]
    public void Csv_com_ponto_e_virgula_virgula_decimal_1252_titulos_e_aspas()
    {
        var previa = Ler("extrato-ponto-e-virgula-1252.csv", MapaPontoEVirgula);

        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 5), 350.00m, "Pix recebido - Maria Exemplo", null, "123456", null),
            new LinhaDeExtrato(D(2026, 10, 6), -1089.90m, "Pagamento; boleto de energia", null, "654321", null),
            new LinhaDeExtrato(D(2026, 10, 10), 1234.56m, "Crédito convênio fictício", null, null, null));
        previa.Recusadas.Should().ContainSingle().Which.Should().Match<LinhaRecusada>(r => r.NumeroDaLinha == 4 && r.Motivo.Contains("saldo"));
        previa.Inicio.Should().Be(D(2026, 10, 5));
        previa.Fim.Should().Be(D(2026, 10, 10));
    }

    [Fact]
    public void Csv_com_virgula_aspas_bom_utf8_e_entrada_e_saida_separadas()
    {
        var previa = Ler("extrato-virgula-aspas-utf8.csv", new MapeamentoDePlanilha("Data", "Descrição", null, "Crédito", "Débito", null, "yyyy-MM-dd", 1));

        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 2), 1500.00m, "Recebimento particular — consulta", null, null, null),
            new LinhaDeExtrato(D(2026, 10, 3), -250.00m, "Compra de luvas", null, null, null),
            new LinhaDeExtrato(D(2026, 10, 4), 12.50m, "Estorno \"tarifa\"", null, null, null));
        previa.Recusadas.Should().BeEmpty();
    }

    [Fact]
    public void Tab_sem_cabecalho_por_letra_ano_com_dois_digitos_e_credito_debito_no_valor()
    {
        var previa = Ler("extrato-tab-sem-cabecalho.txt", new MapeamentoDePlanilha("A", "B", "C", null, null, null, "dd/mm/aa", 0));

        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 2), 150.00m, "TED recebida", null, null, null),
            new LinhaDeExtrato(D(2026, 10, 3), -8.00m, "Tarifa avulsa", null, null, null));
    }

    [Fact]
    public void Colunas_tambem_podem_ser_apontadas_pelo_numero()
    {
        Ler("extrato-tab-sem-cabecalho.txt", new MapeamentoDePlanilha("1", "2", "3", null, null, null, "dd/MM/yy", 0))
            .Linhas.Should().HaveCount(2);
    }

    [Fact]
    public void Linhas_ruins_sao_recusadas_uma_a_uma_e_linha_vazia_e_pulada()
    {
        var previa = Ler("extrato-linhas-ruins.csv", new MapeamentoDePlanilha("Data", "Descrição", null, "Entrada", "Saída", null, "dd/MM/yyyy", 1));

        previa.Linhas.Select(l => (l.Descricao, l.Valor)).Should().Equal(("Boa", 100.00m), ("Boa saída", -40.00m));
        previa.Recusadas.Select(r => (r.NumeroDaLinha, r.Motivo)).Should().SatisfyRespectively(
            r => r.Should().Match<(int N, string M)>(x => x.N == 3 && x.M.Contains("\"32/10/2026\" não está no formato dd/MM/yyyy")),
            r => r.Should().Match<(int N, string M)>(x => x.N == 5 && x.M.Contains("\"dez reais\" não é um número")),
            r => r.Should().Match<(int N, string M)>(x => x.N == 6 && x.M.Contains("entrada e na saída")),
            r => r.Should().Match<(int N, string M)>(x => x.N == 7 && x.M.Contains("sem valor")),
            r => r.Should().Match<(int N, string M)>(x => x.N == 9 && x.M.Contains("sem data")));
        previa.Recusadas[0].Conteudo.Should().Be("32/10/2026 | Data impossível | 10,00 |");
    }

    [Fact]
    public void Xlsx_com_datas_e_numeros_de_verdade_titulos_linha_de_saldo_e_ruido_de_ponto_flutuante()
    {
        var previa = Ler("extrato.xlsx", new MapeamentoDePlanilha("Data Lançamento", "Descrição", "Valor", null, null, "Nº Documento", "dd/MM/yyyy", 3));

        previa.Linhas.Should().Equal(
            new LinhaDeExtrato(D(2026, 10, 2), 350.00m, "Pix recebido - cliente exemplo", null, "A100", null),
            new LinhaDeExtrato(D(2026, 10, 3), -89.90m, "Fornecedor fictício", null, "A101", null),
            new LinhaDeExtrato(D(2026, 10, 7), 0.30m, "Arredondamento", null, "A102", null));
        previa.Recusadas.Select(r => r.NumeroDaLinha).Should().Equal(6, 9);
        previa.Recusadas[1].Motivo.Should().Contain("mais de duas casas");
    }

    [Fact]
    public void Sem_mapeamento_a_planilha_e_recusada_com_o_que_fazer()
    {
        Ler("extrato.xlsx", null).Recusadas.Single().Motivo.Should().Contain("qual coluna é a data");
    }

    [Fact]
    public void Coluna_que_nao_existe_e_recusada_mostrando_as_colunas_que_existem()
    {
        var previa = Ler("extrato-ponto-e-virgula-1252.csv", MapaPontoEVirgula with { ColunaValor = "Montante" });

        previa.Linhas.Should().BeEmpty();
        previa.Recusadas.Single().Motivo.Should().Contain("\"Montante\"").And.Contain("Colunas encontradas: Data, Histórico, Documento, Valor (R$), Saldo (R$)");
    }

    [Fact]
    public void Mapeamento_sem_valor_nem_entrada_e_saida_e_recusado()
    {
        Ler("extrato-ponto-e-virgula-1252.csv", MapaPontoEVirgula with { ColunaValor = null, ColunaEntrada = "Valor (R$)" })
            .Recusadas.Single().Motivo.Should().Contain("entrada e a saída");
    }

    [Fact]
    public void Excel_corrompido_e_recusado_sem_excecao()
    {
        using var stream = new MemoryStream([0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x01]);

        var previa = _importador.Ler(stream, "quebrado.xlsx", FormatoDeExtrato.Planilha, MapaPontoEVirgula);

        previa.Recusadas.Single().Motivo.Should().Contain("Não consegui abrir esta planilha");
    }

    [Fact]
    public void Ods_diz_como_resolver()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("qualquer coisa"));

        _importador.Ler(stream, "extrato.ods", FormatoDeExtrato.Planilha, MapaPontoEVirgula)
            .Recusadas.Single().Motivo.Should().Contain(".xlsx ou .csv");
    }

    // ---------------------------------------------------------------- sugestão

    [Fact]
    public void Sugere_o_mapeamento_do_csv_com_titulos_e_ele_le_igual_ao_mapeamento_manual()
    {
        var sugestao = Sugerir("extrato-ponto-e-virgula-1252.csv");

        sugestao.Should().Match<SugestaoDeMapeamento>(s =>
            s.ColunaData == "Data" && s.ColunaDescricao == "Histórico" && s.ColunaValor == "Valor (R$)" &&
            s.ColunaDocumento == "Documento" && s.FormatoDaData == "dd/MM/yyyy" && s.LinhasDeCabecalho == 3 && s.Separador == ";");
        sugestao.Colunas.Should().Equal("Data", "Histórico", "Documento", "Valor (R$)", "Saldo (R$)");
        sugestao.Amostra.Should().HaveCount(4);
        sugestao.Completa.Should().BeTrue();
        sugestao.Pendencias.Should().ContainSingle().Which.Should().Contain("dia/mês", "as datas do exemplo têm dia até 12 e servem nos dois formatos");

        Ler("extrato-ponto-e-virgula-1252.csv", sugestao.ParaMapeamento()).Should().BeEquivalentTo(Ler("extrato-ponto-e-virgula-1252.csv", MapaPontoEVirgula));
    }

    [Fact]
    public void Sugere_entrada_e_saida_separadas_e_data_iso()
    {
        var sugestao = Sugerir("extrato-virgula-aspas-utf8.csv");

        sugestao.ParaMapeamento().Should().Be(new MapeamentoDePlanilha("Data", "Descrição", null, "Crédito", "Débito", null, "yyyy-MM-dd", 1));
        sugestao.Separador.Should().Be(",");
        sugestao.Pendencias.Should().BeEmpty();
    }

    [Fact]
    public void Sem_cabecalho_sugere_pelo_conteudo_e_avisa()
    {
        var sugestao = Sugerir("extrato-tab-sem-cabecalho.txt");

        sugestao.ParaMapeamento().Should().Be(new MapeamentoDePlanilha("A", "B", "C", null, null, null, "dd/MM/yy", 0));
        sugestao.Separador.Should().Be("tab");
        sugestao.Pendencias.Should().Contain(p => p.Contains("não tem cabeçalho"));
    }

    [Fact]
    public void Sugere_o_mapeamento_do_xlsx()
    {
        var sugestao = Sugerir("extrato.xlsx");

        sugestao.ParaMapeamento().Should().Be(new MapeamentoDePlanilha("Data Lançamento", "Descrição", "Valor", null, null, "Nº Documento", "dd/MM/yyyy", 3));
        sugestao.Separador.Should().BeNull();
    }

    [Fact]
    public void Sem_cabecalho_e_com_duas_colunas_de_numeros_nao_chuta_o_valor()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("01/10/2026;Compra;-10,00;990,00\n02/10/2026;Venda;20,00;1.010,00\n"));

        var sugestao = _importador.Sugerir(stream, "x.csv");

        sugestao.ColunaData.Should().Be("A");
        sugestao.ColunaValor.Should().BeNull();
        sugestao.Completa.Should().BeFalse();
        sugestao.ParaMapeamento().Should().BeNull();
        sugestao.Pendencias.Should().Contain(p => p.Contains("mais de uma coluna de números"));
    }

    [Fact]
    public void Sugestao_de_arquivo_vazio_diz_o_motivo()
    {
        using var stream = new MemoryStream();

        _importador.Sugerir(stream, "vazio.csv").Pendencias.Should().ContainSingle().Which.Should().Contain("vazio");
    }

    [Fact]
    public void Datas_em_mes_dia_sao_reconhecidas_quando_nao_ha_duvida()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Date,Description,Amount\n10/25/2026,Coffee,-3.50\n10/26/2026,Refund,3.50\n"));

        var sugestao = _importador.Sugerir(stream, "x.csv");

        sugestao.FormatoDaData.Should().Be("MM/dd/yyyy");
        sugestao.ColunaValor.Should().Be("Amount");
    }

    // ---------------------------------------------------------------- leitura de valor

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("-1.234,56", -1234.56)]
    [InlineData("150,00-", -150)]
    [InlineData("(150,00)", -150)]
    [InlineData("R$ 1.500,00", 1500)]
    [InlineData("R$ -10,50", -10.5)]
    [InlineData("150,00 D", -150)]
    [InlineData("150,00 C", 150)]
    [InlineData("1.500", 1500)]
    [InlineData("1,500", 1500)]
    [InlineData("12,5", 12.5)]
    [InlineData("12.5", 12.5)]
    [InlineData("1.234.567,89", 1234567.89)]
    [InlineData("− 20,00", -20)]
    [InlineData("+7,00", 7)]
    [InlineData("0,99", 0.99)]
    public void Valores_como_os_bancos_escrevem(string texto, double esperado)
    {
        Leitura.Valor(texto).Should().Be((decimal)esperado);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.23.4")]
    [InlineData("12,34,5")]
    [InlineData("1-2")]
    public void Texto_que_nao_e_valor_devolve_nulo(string texto)
    {
        Leitura.Valor(texto).Should().BeNull();
    }

    [Fact]
    public void No_ofx_ponto_sozinho_e_sempre_decimal()
    {
        Leitura.Valor("1.500", pontoEhDecimal: true).Should().Be(1.5m);
    }

    [Theory]
    [InlineData("dd/mm/aaaa", "dd/MM/yyyy")]
    [InlineData("dd/MM/yyyy", "dd/MM/yyyy")]
    [InlineData("DD/MM/AAAA", "dd/MM/yyyy")]
    [InlineData("aaaa-mm-dd", "yyyy-MM-dd")]
    [InlineData("dd/mm/aa", "dd/MM/yy")]
    public void Formato_de_data_aceita_o_jeito_portugues_de_escrever(string formato, string esperado)
    {
        LeitorDeExtratoEmPlanilha.FormatoDotNet(formato).Should().Be(esperado);
    }
}
