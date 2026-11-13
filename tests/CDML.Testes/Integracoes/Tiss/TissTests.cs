using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using CDML.Aplicacao.Portas;
using CDML.Integracoes;
using CDML.Integracoes.Tiss;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Integracoes.Tiss;

/// <summary>TISS 4.03.00: lote gerado e validado nos XSD oficiais, hash conferido por outro cálculo, defeitos recusados com a frase, demonstrativos lidos. Dados fictícios.</summary>
public class TissTests
{
    private static readonly GeradorDeLoteTiss Gerador = new();
    private static readonly LeitorDeDemonstrativoTiss Leitor = new();
    private const string V403 = "4.03.00";
    private static readonly DateTimeOffset Quando = new(2026, 11, 13, 9, 30, 0, TimeSpan.FromHours(-3));

    private static readonly PrestadorTiss Clinica = new(new IdentificacaoTiss(TipoDeIdentificacaoTiss.CodigoNaOperadora, "CLIN0001"), "Clínica Fictícia de Exemplo", "9999999");
    private static readonly OperadoraTiss Operadora = new("999999", "Operadora Fictícia");
    private static readonly ProfissionalTiss Medica = new("Médica Fictícia", "06", "000001", "33", "225125");

    private static string Exemplo(string nome, [CallerFilePath] string arquivo = "") => Path.Combine(Path.GetDirectoryName(arquivo)!, "Exemplos", nome);

    /// <summary>Os exemplos do Guia TISS (tools/tiss/exemplos, da branch etapa2/tiss-referencia).</summary>
    private static string ExemploDoGuiaTiss(string nome, [CallerFilePath] string arquivo = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(arquivo)!, "..", "..", "..", "..", "tools", "tiss", "exemplos", nome));

    private static GuiaConsultaTiss Consulta(string numero, decimal valor = 150m, string? observacao = null) =>
        new(numero, new BeneficiarioTiss("0000000000000011"), Medica, new DateOnly(2026, 11, 10), new ProcedimentoTiss("22", "10101012", "Consulta em consultório"), valor, Observacao: observacao);

    private static GuiaSpSadtTiss SpSadt(string numero) => new(numero, new BeneficiarioTiss("0000000000000022"), Medica,
        [
            new ItemSpSadtTiss(1, new DateOnly(2026, 11, 5), new ProcedimentoTiss("22", "40301630", "Exame fictício A"), 1, 85.50m, 85.50m),
            new ItemSpSadtTiss(2, new DateOnly(2026, 11, 5), new ProcedimentoTiss("22", "40302040", "Exame fictício B"), 2, 30.00m, 60.00m),
        ],
        "23", Autorizacao: new AutorizacaoTiss(new DateOnly(2026, 11, 3), "OP1", "SENHA1"), DataSolicitacao: new DateOnly(2026, 11, 1));

    private static LoteDeConsultasTiss Lote(params GuiaConsultaTiss[] consultas) => new("000123", "900001", Quando, Clinica, Operadora, consultas);

    private static LoteDeSpSadtTiss LoteSadt(params GuiaSpSadtTiss[] guias) => new("000123", "900001", Quando, Clinica, Operadora, guias);

    /// <summary>Outro cálculo do hash, independente do gerador: XmlReader lê o texto de cada tag até o epílogo.</summary>
    private static string HashIndependente(byte[] arquivo)
    {
        var texto = new StringBuilder();
        using var leitor = XmlReader.Create(new MemoryStream(arquivo));
        while (leitor.Read())
        {
            if (leitor.NodeType == XmlNodeType.Element && leitor.LocalName == "epilogo") break;
            if (leitor.NodeType == XmlNodeType.Text) texto.Append(leitor.Value);
        }

#pragma warning disable CA5351 // o padrão TISS manda MD5 no epílogo
        return Convert.ToHexString(MD5.HashData(Encoding.Latin1.GetBytes(texto.ToString()))).ToLowerInvariant();
#pragma warning restore CA5351
    }

    [Fact]
    public void Lote_de_consultas_passa_no_XSD_e_o_hash_confere_com_outro_calculo()
    {
        var r = Gerador.Gerar(Lote(Consulta("C0001"), Consulta("C0002", 220.10m, "Retorno – sem custo adicional")), V403);

        r.Falhas.Should().BeEmpty(string.Join("\n", r.Falhas.Select(f => f.Frase)));
        r.Valido.Should().BeTrue();
        r.Versao.Should().Be(V403);
        r.Xml.Should().Contain("<ans:Padrao>4.03.00</ans:Padrao>");
        r.NomeDoArquivo.Should().Be("lote-tiss-000123.xml");
        r.Hash.Should().MatchRegex("^[0-9a-f]{32}$");
        r.Hash.Should().Be(HashIndependente(r.Arquivo));
        Encoding.ASCII.GetString(r.Arquivo, 0, 43).Should().Be("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>");
        r.Xml.Should().Contain("<ans:hash>" + r.Hash + "</ans:hash>").And.Contain("<ans:valorProcedimento>220.10</ans:valorProcedimento>")
            .And.Contain("Retorno - sem custo adicional", "o travessão vira hífen do ISO-8859-1")
            .And.Contain("<ans:dataRegistroTransacao>2026-11-13</ans:dataRegistroTransacao><ans:horaRegistroTransacao>09:30:00</ans:horaRegistroTransacao>");
        r.Xml.Should().NotContain("\n", "sem indentação: espaço entre tags não pode mexer no hash");
        Encoding.Latin1.GetString(r.Arquivo).Should().Contain("Médica Fictícia", "acento gravado em ISO-8859-1");
    }

    [Fact]
    public void Lote_de_SP_SADT_passa_no_XSD_com_itens_e_total_da_guia()
    {
        var r = Gerador.Gerar(LoteSadt(SpSadt("S0001"), SpSadt("S0002")), V403);

        r.Falhas.Should().BeEmpty(string.Join("\n", r.Falhas.Select(f => f.Frase)));
        r.Hash.Should().Be(HashIndependente(r.Arquivo));
        r.Xml.Should().Contain("<ans:valorTotalGeral>145.50</ans:valorTotalGeral>").And.Contain("<ans:nomeContratadoSolicitante>Clínica Fictícia de Exemplo</ans:nomeContratadoSolicitante>");
    }

    [Fact]
    public void O_hash_muda_quando_qualquer_valor_muda()
    {
        Gerador.Gerar(Lote(Consulta("C0001", 150m)), V403).Hash.Should().NotBe(Gerador.Gerar(Lote(Consulta("C0001", 150.01m)), V403).Hash);
    }

    [Fact]
    public void Lote_com_mais_de_100_guias_guia_repetida_ou_vazio_e_recusado_antes_de_gerar()
    {
        var grande = Gerador.Gerar(Lote(Enumerable.Range(1, 101).Select(i => Consulta($"C{i}")).ToArray()), V403);
        grande.Valido.Should().BeFalse();
        grande.Arquivo.Should().BeEmpty();
        grande.Falhas.Single().Frase.Should().Be("O padrão aceita até 100 guias por lote; este tem 101. Divida em mais de um lote.");
        Gerador.Gerar(Lote(Consulta("C1"), Consulta("C1")), V403).Falhas.Single().Frase.Should().Be("A guia C1 aparece mais de uma vez no lote.");
        Gerador.Gerar(Lote(), V403).Falhas.Single().Frase.Should().Be("O lote está sem guias.");
    }

    [Fact]
    public void Um_tipo_de_guia_por_lote_e_garantido_pelo_tipo_do_lote()
    {
        typeof(LoteParaTiss).IsAbstract.Should().BeTrue("não há como montar um lote com consultas e SP/SADT juntas");
        typeof(LoteDeConsultasTiss).GetProperty("Guias")!.PropertyType.Should().Be(typeof(IReadOnlyList<GuiaConsultaTiss>));
        typeof(LoteDeSpSadtTiss).GetProperty("Guias")!.PropertyType.Should().Be(typeof(IReadOnlyList<GuiaSpSadtTiss>));
    }

    [Fact]
    public void A_versao_e_parametro_e_versao_que_o_sistema_nao_tem_volta_como_falha_sem_arquivo()
    {
        Gerador.VersoesSuportadas.Should().Equal(V403);

        var r = Gerador.Gerar(Lote(Consulta("C1")), "4.02.00");

        r.Valido.Should().BeFalse();
        r.Arquivo.Should().BeEmpty();
        r.Falhas.Single().Frase.Should().Be("A versão 4.02.00 do padrão TISS não está disponível no sistema. Versões disponíveis: 4.03.00. Confira a versão no cadastro do convênio.");
        Gerador.Validar(new MemoryStream(Gerador.Gerar(Lote(Consulta("C1")), V403).Arquivo), "3.05.00").Single().Campo.Should().Be("Padrao");
    }

    [Fact]
    public void Caractere_fora_do_ISO_8859_1_e_recusado_porque_mudaria_o_hash()
    {
        var r = Gerador.Gerar(Lote(Consulta("C1", observacao: "Paciente 🙂 orientada")), V403);

        r.Valido.Should().BeFalse();
        r.Falhas.Single().Should().Match<FalhaTiss>(f => f.Campo == "observacao" && f.Frase.Contains("fora do ISO-8859-1", StringComparison.Ordinal));
    }

    [Fact]
    public void Codigo_fora_da_tabela_TISS_no_lote_gerado_volta_com_a_frase_e_a_guia()
    {
        var r = Gerador.Gerar(Lote(Consulta("C1"), Consulta("C2") with { Executante = Medica with { Uf = "XX" } }), V403);

        r.Valido.Should().BeFalse();
        r.Arquivo.Should().NotBeEmpty("o arquivo vem para conferência, mas não deve ser enviado");
        r.Falhas.Should().ContainSingle().Which.Should().Match<FalhaTiss>(f =>
            f.Campo == "UF" && f.Frase == "Guia 2 do arquivo: UF do conselho com \"XX\": o código não está na tabela do padrão TISS." && f.Linha == 1);
    }

    [Fact]
    public void Exemplo_ficticio_de_lote_SP_SADT_passa_na_validacao()
    {
        using var arquivo = File.OpenRead(Exemplo("lote-spsadt.xml"));

        Gerador.Validar(arquivo, V403).Should().BeEmpty();
    }

    [Theory]
    [InlineData("guia-consulta.xml")]
    [InlineData("guia-sp-sadt.xml")]
    [InlineData("lote-consultas.xml")]
    public void Exemplos_validos_do_Guia_TISS_passam_no_XSD_e_no_hash(string arquivo)
    {
        using var xml = File.OpenRead(ExemploDoGuiaTiss(arquivo));

        var falhas = Gerador.Validar(xml, V403);

        falhas.Should().BeEmpty(string.Join("\n", falhas.Select(f => $"{f.Linha}: {f.Frase} | {f.Detalhe}")));
    }

    [Fact]
    public void Exemplo_do_Guia_TISS_com_hash_errado_e_recusado_pelo_hash()
    {
        using var xml = File.OpenRead(ExemploDoGuiaTiss(Path.Combine("invalidos", "hash-errado.xml")));

        Gerador.Validar(xml, V403).Should().ContainSingle().Which.Should().Match<FalhaTiss>(f =>
            f.Campo == "hash" && f.Linha > 0 && f.Frase.StartsWith("O hash do epílogo não confere com o conteúdo", StringComparison.Ordinal));
    }

    [Fact]
    public void Exemplo_do_Guia_TISS_com_consulta_e_SP_SADT_no_mesmo_lote_e_recusado_pelo_XSD()
    {
        using var xml = File.OpenRead(ExemploDoGuiaTiss(Path.Combine("invalidos", "lote-consulta-e-sp-sadt.xml")));

        var falhas = Gerador.Validar(xml, V403);

        falhas.Should().NotBeEmpty();
        falhas[0].Frase.Should().Be("Um lote TISS leva um tipo de guia só: a guiaSP-SADT não pode vir junto com as guias de outro tipo deste lote. Separe em lotes diferentes.");
    }

    [Fact]
    public void XML_com_defeito_e_recusado_linha_a_linha_com_a_frase_certa()
    {
        using var arquivo = File.OpenRead(Exemplo("lote-com-defeito.xml"));
        var linhas = File.ReadAllLines(Exemplo("lote-com-defeito.xml"));
        int LinhaDe(string trecho, int ocorrencia = 1) => linhas.Select((l, i) => (l, i)).Where(x => x.l.Contains(trecho, StringComparison.Ordinal)).ElementAt(ocorrencia - 1).i + 1;

        var falhas = Gerador.Validar(arquivo, V403);

        falhas.Select(f => f.Frase).Should().Equal(
            "Guia 1 do arquivo: Número da carteira está vazio: preencha antes de gerar o lote.",
            "Guia 2 do arquivo: UF do conselho com \"XX\": o código não está na tabela do padrão TISS.",
            "Guia 2 do arquivo: Falta CBO do profissional em profissionalSolicitante.");
        falhas[0].Linha.Should().Be(LinhaDe("<ans:numeroCarteira></ans:numeroCarteira>"));
        falhas[1].Linha.Should().Be(LinhaDe("<ans:UF>XX</ans:UF>"));
        falhas[2].Linha.Should().Be(LinhaDe("</ans:profissionalSolicitante>", 2));
        falhas.Should().OnlyContain(f => f.Detalhe != null, "a mensagem original do validador fica para o suporte");
    }

    [Fact]
    public void Arquivo_mal_formado_ou_que_nao_e_TISS_tem_frase_propria()
    {
        Gerador.Validar(new MemoryStream(Encoding.ASCII.GetBytes("<ans:mensagemTISS><ans:cabecalho>")), V403).Single().Frase.Should().StartWith("O arquivo não é um XML bem formado");
        Gerador.Validar(new MemoryStream(Encoding.ASCII.GetBytes("<nota><item>1</item></nota>")), V403).Single().Frase.Should().StartWith("Este arquivo não é uma mensagem TISS");
    }

    [Fact]
    public void Le_o_demonstrativo_de_analise_de_conta_com_itens_e_glosas()
    {
        using var arquivo = File.OpenRead(Exemplo("demonstrativo-analise.xml"));

        var d = Leitor.Ler(arquivo);

        d.Falhas.Should().BeEmpty(string.Join("\n", d.Falhas.Select(f => f.Frase)));
        d.HashConfere.Should().BeTrue();
        d.Tipo.Should().Be(TipoDeDemonstrativoTiss.AnaliseDeConta);
        (d.Versao, d.RegistroAns, d.NumeroDemonstrativo, d.NomeOperadora, d.DataEmissao).Should().Be(("4.03.00", "999999", "DA-2026-0001", "OPERADORA FICTICIA DE SAUDE", new DateOnly(2026, 12, 10)));
        d.Guias.Should().HaveCount(2);

        var paga = d.Guias[0];
        (paga.NumeroLote, paga.NumeroProtocolo, paga.NumeroGuiaPrestador, paga.NumeroGuiaOperadora, paga.NumeroCarteira).Should().Be(("000123", "PR000777", "G0001", "OPG0001", "0000000000000011"));
        (paga.ValorInformado, paga.ValorLiberado, paga.ValorGlosado).Should().Be((145.50m, 145.50m, 0m));
        paga.Itens.Should().HaveCount(2).And.OnlyContain(i => i.ValorGlosado == 0 && i.Glosas.Count == 0);

        var glosada = d.Guias[1];
        (glosada.ValorInformado, glosada.ValorLiberado, glosada.ValorGlosado, glosada.Situacao).Should().Be((210.00m, 150.00m, 60.00m, "7"));
        glosada.GlosasDaGuia.Should().Equal(new GlosaTiss("1702", null, "Glosa ficticia de exemplo"));
        var item = glosada.Itens.Single();
        (item.Sequencial, item.CodigoTabela, item.CodigoProcedimento, item.Quantidade, item.ValorInformado, item.ValorLiberado, item.ValorGlosado)
            .Should().Be((1, "22", "40901114", 1m, 210.00m, 150.00m, 60.00m));
        item.Glosas.Should().Equal(new GlosaTiss("1702", 40.00m), new GlosaTiss("1705", 20.00m));
    }

    [Fact]
    public void Le_o_demonstrativo_de_pagamento_com_o_liquido_por_data_e_as_guias()
    {
        using var arquivo = File.OpenRead(Exemplo("demonstrativo-pagamento.xml"));

        var d = Leitor.Ler(arquivo);

        d.Falhas.Should().BeEmpty(string.Join("\n", d.Falhas.Select(f => f.Frase)));
        d.Tipo.Should().Be(TipoDeDemonstrativoTiss.Pagamento);
        d.HashConfere.Should().BeTrue();
        d.Pagamentos.Should().Equal(new PagamentoDemonstrado(new DateOnly(2026, 12, 15), "1", "999", "0001", "00000-1", 295.50m, 60.00m, 5.50m, 0m, 290.00m));
        d.Guias.Select(g => (g.NumeroGuiaPrestador, g.ValorLiberado, g.ValorGlosado, g.DataPagamento, g.ValorInformado))
            .Should().Equal(("G0001", 145.50m, 0m, new DateOnly(2026, 12, 15), (decimal?)null), ("G0002", 150.00m, 60.00m, new DateOnly(2026, 12, 15), (decimal?)null));
    }

    [Fact]
    public void Demonstrativo_alterado_depois_de_gerado_e_lido_mas_avisa_que_o_hash_nao_confere()
    {
        var texto = File.ReadAllText(Exemplo("demonstrativo-analise.xml"), Encoding.Latin1).Replace("<ans:valorLiberadoGuia>150.00", "<ans:valorLiberadoGuia>190.00", StringComparison.Ordinal);

        var d = Leitor.Ler(new MemoryStream(Encoding.Latin1.GetBytes(texto)));

        d.HashConfere.Should().BeFalse();
        d.Guias[1].ValorLiberado.Should().Be(190.00m);
        d.Falhas.Should().ContainSingle().Which.Frase.Should().StartWith("O hash do epílogo não confere com o conteúdo");
    }

    [Theory]
    [InlineData("")]
    [InlineData("isto não é xml")]
    [InlineData("<ans:mensagemTISS xmlns:ans=\"http://www.ans.gov.br/padroes/tiss/schemas\"></ans:mensagemTISS>")]
    public void Arquivo_ruim_nunca_lanca_excecao_e_diz_o_motivo(string conteudo)
    {
        var d = Leitor.Ler(new MemoryStream(Encoding.UTF8.GetBytes(conteudo)));

        d.Tipo.Should().Be(TipoDeDemonstrativoTiss.Nenhum);
        d.Falhas.Should().NotBeEmpty();
        d.Guias.Should().BeEmpty();
    }

    [Fact]
    public void Um_lote_gerado_e_lido_de_volta_pelo_validador_sem_falha()
    {
        var r = Gerador.Gerar(LoteSadt(SpSadt("S0001")), V403);

        Gerador.Validar(new MemoryStream(r.Arquivo), V403).Should().BeEmpty();
    }

    [Fact]
    public void Gerador_e_leitor_estao_registrados_em_AddIntegracoes()
    {
        using var provedor = new ServiceCollection().AddLogging().AddIntegracoes(new ConfigurationBuilder().Build()).BuildServiceProvider();

        provedor.GetRequiredService<IGeradorDeLoteTiss>().VersoesSuportadas.Should().Equal("4.03.00");
        provedor.GetRequiredService<ILeitorDeDemonstrativoTiss>().Should().BeOfType<LeitorDeDemonstrativoTiss>();
    }
}
