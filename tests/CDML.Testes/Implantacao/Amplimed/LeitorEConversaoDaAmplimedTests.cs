using CDML.Aplicacao.Implantacao.Amplimed;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Implantacao.Amplimed;

/// <summary>
/// O leitor do dump da Amplimed e as regras de conversão, sem banco (importação, dono, 23/11/2026). Só dados fictícios: o dump
/// real nunca passa por aqui.
/// </summary>
public class LeitorEConversaoDaAmplimedTests
{
    private const string Dump = """
        CREATE TABLE `pessoas` (
          `id` int NOT NULL AUTO_INCREMENT,
          `nome` varchar(100) DEFAULT NULL,
          `obs` text,
          `valor` decimal(7,2) DEFAULT NULL,
          PRIMARY KEY (`id`),
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

        LOCK TABLES `pessoas` WRITE;
        INSERT INTO `pessoas` VALUES
        (1,'Ana D\'Ávila','linha um\nlinha dois; com ponto e vírgula',10.50),(2,'O''Neil Fictício',NULL,NULL),
        (3,'Vírgula, parêntese ) e barra \\ ok','tab\taqui',-3);
        INSERT INTO `pessoas` VALUES (4,_binary 'bin',' ',0);
        UNLOCK TABLES;
        INSERT INTO `outra` (`b`,`a`) VALUES ('B1','A1');
        """;

    [Fact]
    public void Leitor_le_aspas_escapes_ponto_e_virgula_dentro_do_texto_e_null()
    {
        var tabelas = LeitorDoDump.Ler(Dump).ToDictionary(t => t.Nome);
        var p = tabelas["pessoas"];
        p.Colunas.Should().Equal("id", "nome", "obs", "valor");
        p.Linhas.Should().HaveCount(4);
        p.Linhas[0]["nome"].Should().Be("Ana D'Ávila");
        p.Linhas[0]["obs"].Should().Be("linha um\nlinha dois; com ponto e vírgula");
        p.Linhas[0]["valor"].Should().Be("10.50");
        p.Linhas[1]["nome"].Should().Be("O'Neil Fictício");
        p.Linhas[1]["obs"].Should().BeNull();
        p.Linhas[1]["valor"].Should().BeNull();
        p.Linhas[2]["nome"].Should().Be("Vírgula, parêntese ) e barra \\ ok");
        p.Linhas[2]["obs"].Should().Be("tab\taqui");
        p.Linhas[2].Inteiro("valor").Should().Be(-3);
        p.Linhas[3]["nome"].Should().Be("bin");
        p.Linhas[3].Texto("obs").Should().BeNull("texto só de espaço é vazio");
        p.Linhas[3]["nao-existe"].Should().BeNull();
    }

    [Fact]
    public void Leitor_usa_a_lista_de_colunas_do_insert_quando_ela_vem()
    {
        var outra = LeitorDoDump.Ler(Dump).Single(t => t.Nome == "outra");
        outra.Linhas.Single()["a"].Should().Be("A1");
        outra.Linhas.Single()["b"].Should().Be("B1");
    }

    [Fact]
    public void Leitor_le_a_pasta_do_dump_ficticio_inteira()
    {
        var tabelas = LeitorDoDump.LerPasta(DumpFicticio.Pasta);
        tabelas["pacientes"].Linhas.Should().HaveCount(7);
        tabelas["consulta"].Linhas.Should().HaveCount(3);
        tabelas["consulta"].Linhas[0]["queixa"].Should().Contain("dor; piora").And.Contain("'não melhora'").And.Contain("\"cansaço\"");
        tabelas["eventos"].Linhas.Should().HaveCount(11);
    }

    [Fact]
    public void Html_vira_texto_limpo_sem_script_com_paragrafos_e_listas()
    {
        var t = TextoDoHtml.Limpar("<p>Dor de cabeça&nbsp;há 2 dias &amp; febre.</p><p>Segundo <b>parágrafo</b><br>com quebra</p>" +
            "<ul><li>item um</li><li>item dois</li></ul><ol><li>primeiro</li><li>segundo</li></ol><script>alert('x')</script><style>p{}</style>" +
            "<img src=x onerror=alert(1)><a href=\"javascript:alert(1)\">link</a>");
        t.Should().Be("Dor de cabeça há 2 dias & febre.\n\nSegundo parágrafo\ncom quebra\n\n• item um\n• item dois\n\n1. primeiro\n2. segundo\n\nlink");
        t.Should().NotContain("alert").And.NotContain("<").And.NotContain("javascript");
        TextoDoHtml.Limpar("<br>").Should().BeNull();
        TextoDoHtml.Limpar("<p></p>  ").Should().BeNull();
        TextoDoHtml.Limpar("texto puro\ncom linha").Should().Be("texto puro\ncom linha");
    }

    [Fact]
    public void Cpf_invalido_entra_sem_cpf_e_avisa()
    {
        RegrasDaAmplimed.Cpf("900.100.200-55", out var invalido).Should().Be("90010020055");
        invalido.Should().BeFalse();
        RegrasDaAmplimed.Cpf("123.456.789-00", out invalido).Should().BeNull();
        invalido.Should().BeTrue();
        RegrasDaAmplimed.Cpf(null, out invalido).Should().BeNull();
        invalido.Should().BeFalse();
    }

    [Theory]
    [InlineData("55", "21999990001", "(21) 99999-0001")]
    [InlineData("55", "2133330002", "(21) 3333-0002")]
    [InlineData(null, "5521999990001", "(21) 99999-0001")]
    [InlineData("351", "912345678", "+351 912345678")]
    [InlineData("55", "123", null)]
    [InlineData("55", null, null)]
    public void Celular_com_ddi(string? ddi, string? numero, string? esperado) => RegrasDaAmplimed.Telefone(ddi, numero).Should().Be(esperado);

    [Theory]
    [InlineData("Finalizado", true, false, DestinoDoEvento.Atendido)]
    [InlineData("Em atendimento", true, false, DestinoDoEvento.Atendido)]
    [InlineData("Esperando", true, true, DestinoDoEvento.Atendido)]
    [InlineData("Esperando", true, false, DestinoDoEvento.Faltou)]
    [InlineData("Agendado", true, false, DestinoDoEvento.Faltou)]
    [InlineData("Confirmado", true, true, DestinoDoEvento.Atendido)]
    [InlineData("Ncompareceu", true, false, DestinoDoEvento.Faltou)]
    [InlineData("Reagendado", true, true, DestinoDoEvento.Cancelado)]
    [InlineData("Cancelado", false, false, DestinoDoEvento.Cancelado)]
    [InlineData("Agendado", false, false, DestinoDoEvento.Agendado)]
    [InlineData("Confirmado", false, false, DestinoDoEvento.Confirmado)]
    [InlineData("Bloqueado", true, false, DestinoDoEvento.Ignorar)]
    [InlineData("", true, false, DestinoDoEvento.Ignorar)]
    public void Destino_do_evento_segue_a_decisao_do_chefe(string status, bool passado, bool consulta, DestinoDoEvento esperado) =>
        RegrasDaAmplimed.Destino(status, passado, consulta).Should().Be(esperado);

    [Fact]
    public void Sinais_zero_nao_foram_medidos_e_os_medidos_vao_para_o_texto()
    {
        var (estruturados, texto) = RegrasDaAmplimed.Sinais("70.5", "1.70", "24.4", "0", "120", "80", "0", "0");
        estruturados.PressaoSistolica.Should().Be(120);
        estruturados.PressaoDiastolica.Should().Be(80);
        estruturados.Peso.Should().Be(70.5m);
        estruturados.Altura.Should().Be(170);
        estruturados.Temperatura.Should().BeNull();
        estruturados.FrequenciaCardiaca.Should().BeNull();
        texto.Should().Be("Sinais vitais: PA 120/80 mmHg · Peso 70,5 kg · Altura 170 cm · IMC 24,4");
        RegrasDaAmplimed.Sinais("0", "0", "0", "0", "0", "0", "0", "0").Texto.Should().BeNull();
        // Fora da faixa do CDML: não vai para o campo, mas não se perde (fica no texto).
        var (fora, textoFora) = RegrasDaAmplimed.Sinais("0", "0", "0", "0", "900", "80", "0", "0");
        fora.PressaoSistolica.Should().BeNull();
        textoFora.Should().Contain("PA 900/80");
    }

    [Fact]
    public void Evolucao_montada_com_titulos_e_texto_longo_dividido_no_paragrafo()
    {
        var ev = RegrasDaAmplimed.Evolucao("<p>Dor</p>", null, null, "<p>BEG</p>", "Repouso", null, "Sinais vitais: PA 120/80 mmHg", ["J06.9 – IVAS"]);
        ev.Should().Be("Queixa e história\nDor\n\nExame físico\nBEG\n\nConduta\nRepouso\n\nSinais vitais: PA 120/80 mmHg\n\nCID-10: J06.9 – IVAS");
        RegrasDaAmplimed.Evolucao(null, "<br>", null, "", null, null, null, []).Should().BeNull();

        var longo = string.Join("\n\n", Enumerable.Range(1, 40).Select(i => new string('a', 290) + $" parágrafo {i}."));
        var partes = RegrasDaAmplimed.Dividir(longo, 8000, 4000);
        partes[0].Length.Should().BeLessThanOrEqualTo(8000);
        partes.Skip(1).Should().OnlyContain(p => p.Length <= 4000);
        string.Join("\n\n", partes).Should().Be(longo, "dividir não perde nem troca nada");
    }

    [Fact]
    public void Relatorio_tira_nome_documento_email_e_telefone_do_motivo()
    {
        var m = RegrasDaAmplimed.Redigir("Já existe Ana Fictícia Teste (900.100.200-55, ana@exemplo.invalid, (21) 99999-0001)", ["Ana Fictícia Teste"]);
        m.Should().NotContain("Ana").And.NotContain("900.100").And.NotContain("@").And.NotContain("99999");
    }

    [Fact]
    public void Particular_nao_e_convenio_e_o_nome_do_arquivo_sai_sem_pasta()
    {
        RegrasDaAmplimed.EhParticular("PARTICULAR").Should().BeTrue();
        RegrasDaAmplimed.EhParticular("Particular ").Should().BeTrue();
        RegrasDaAmplimed.EhParticular("Convênio Fictício").Should().BeFalse();
        RegrasDaAmplimed.NomeDoArquivo("https://exemplo.invalid/a/b/doc%201.pdf?x=1").Should().Be("doc 1.pdf");
        RegrasDaAmplimed.NomeDoArquivo("..\\..\\segredo.txt").Should().Be("segredo.txt");
        RegrasDaAmplimed.NomeDoArquivo("..").Should().BeNull();
        RegrasDaAmplimed.NaturezaDoProcedimento("Retorno Fictício").Should().Be(TipoDeAgendamento.Retorno);
        RegrasDaAmplimed.NaturezaDoProcedimento("Consulta Fictícia").Should().Be(TipoDeAgendamento.Consulta);
        RegrasDaAmplimed.NaturezaDoProcedimento("Curativo Fictício").Should().Be(TipoDeAgendamento.Exame);
        ImportadorDaAmplimed.CodigoDoCid("J069").Should().Be("J06.9");
        ImportadorDaAmplimed.CodigoDoCid("xx").Should().BeNull();
    }

    [Fact]
    public void Pedido_sem_item_e_sem_resultado_tem_zero_exames()
    {
        var (_, exames) = ImportadorDaAmplimed.TextoDoPedido([], [], new Dictionary<string, string?>(), "Indicação fictícia", "Observação fictícia");
        exames.Should().Be(0);
    }

    [Theory]
    [InlineData("img-1.jpeg", "image/jpeg")]
    [InlineData("IMG.JPG", "image/jpeg")]
    [InlineData("img-3.bmp", "image/bmp")]
    [InlineData("doc.pdf", "application/pdf")]
    [InlineData("exame.dcm", "application/dicom")]
    [InlineData("sem-extensao", "application/octet-stream")]
    public void Tipo_de_conteudo_pela_extensao_e_bmp_fica_como_veio(string nome, string esperado) =>
        ImportadorDaAmplimed.TipoDeConteudo(nome).Should().Be(esperado);

    [Fact]
    public async Task Ensaio_le_o_arquivo_em_fluxo_e_calcula_o_mesmo_sha_sem_guardar()
    {
        // 24 MB fictícios lidos em pedaços (o ensaio não copia o arquivo para a memória nem grava nada).
        var dados = new byte[24 * 1024 * 1024];
        new Random(7).NextBytes(dados);
        await using var fluxo = new MemoryStream(dados, writable: false);
        var g = await new CDML.Web.Implantacao.ComandosDaImportacao.ArmazenamentoDoEnsaio().GuardarAsync(fluxo, "img.jpeg", "image/jpeg");
        g.Tamanho.Should().Be(dados.Length);
        g.Sha256.Should().Be(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(dados)).ToLowerInvariant());
        g.Chave.Should().StartWith("ensaio-");
    }
}

/// <summary>Onde está o mini-dump FICTÍCIO (os CREATE TABLE do esquema da Amplimed, com linhas inventadas).</summary>
internal static class DumpFicticio
{
    public static string Pasta => Path.Combine(Path.GetDirectoryName(Arquivo())!, "DumpFicticio");

    private static string Arquivo([System.Runtime.CompilerServices.CallerFilePath] string caminho = "") => caminho;
}
