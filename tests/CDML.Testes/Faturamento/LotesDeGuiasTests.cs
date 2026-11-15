using System.Text;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Integracoes.Tiss;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

/// <summary>As regras do lote de guias, sem banco: o domínio (LoteDeGuias) e a tradução da guia para o TISS (MontagemDoLote). Dados fictícios.</summary>
public class LotesDeGuiasTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Pessoa = new(Guid.NewGuid(), "Pessoa Fictícia Faturamento");
    private static readonly Guid ConvenioId = Guid.NewGuid();
    private static readonly ProfissionalDaGuia Medica = new("Dra. Fictícia Exemplo", "CRM", "000001", "RJ", "225125");
    private static readonly ClinicaParaTiss Clinica = new("Clínica Fictícia Ltda", "12.ABC.345/01DE-35", "9999999");

    internal static Guia Baixada(long numero, TipoDeGuia tipo = TipoDeGuia.Consulta, DateOnly? atendimento = null, Guid? convenio = null, string? observacao = null, int itens = 1)
    {
        var dia = atendimento ?? new DateOnly(2026, 11, 5);
        var lista = Enumerable.Range(0, itens).Select(i => (i == 0 ? "10101012" : "40304361", (string?)null, 1)).ToList();
        var g = Guia.Criar(numero, new DadosDaGuia(tipo, convenio ?? ConvenioId, Guid.NewGuid(), "Paciente Fictício", "0000000000011", null, dia, Medica, null, null, lista, observacao,
            tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null), Pessoa, Agora);
        g.AplicarPrecos(c => (c == "10101012" ? 150m : 12.5m, "Procedimento fictício", "22"));
        g.MarcarPronta([]);
        g.Baixar($"P{numero}", dia.AddDays(1), Pessoa);
        return g;
    }

    private static ArquivoDoLote Arquivo() => new("4.03.00", "lote-tiss-1.xml", new string('a', 32), [1, 2, 3]);

    [Fact]
    public void Lote_leva_guias_baixadas_de_um_convenio_competencia_e_tipo_e_soma_o_valor_baixado()
    {
        var lote = LoteDeGuias.Gerar(ConvenioId, 1, 1, new DateOnly(2026, 11, 20), TipoDeGuia.Consulta, [Baixada(12), Baixada(10)], Arquivo(), Pessoa, Agora);
        lote.Situacao.Should().Be(SituacaoDoLote.Gerado);
        lote.Competencia.Should().Be(new DateOnly(2026, 11, 1));
        lote.Guias.Select(g => g.NumeroDaGuia).Should().Equal(10L, 12L);
        (lote.Quantidade, lote.ValorTotal).Should().Be((2, 300m));
        lote.GeradoPorNome.Should().Be(Pessoa.Nome);

        var pronta = Guia.Criar(20, new DadosDaGuia(TipoDeGuia.Consulta, ConvenioId, Guid.NewGuid(), "Paciente", "1", null, new DateOnly(2026, 11, 5), Medica, null, null, [("10101012", null, 1)], null,
            TipoDeConsulta.Primeira), Pessoa, Agora);
        var naoBaixada = () => LoteDeGuias.Gerar(ConvenioId, 2, 2, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta, [pronta], Arquivo(), Pessoa, Agora);
        naoBaixada.Should().Throw<RegraVioladaException>().WithMessage("*não está baixada*");
        var misturado = () => LoteDeGuias.Gerar(ConvenioId, 2, 2, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta, [Baixada(1), Baixada(2, TipoDeGuia.SpSadt)], Arquivo(), Pessoa, Agora);
        misturado.Should().Throw<RegraVioladaException>().WithMessage("*um convênio, uma competência e um tipo*");
        var outroMes = () => LoteDeGuias.Gerar(ConvenioId, 2, 2, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta, [Baixada(1), Baixada(2, atendimento: new DateOnly(2026, 10, 30))], Arquivo(), Pessoa, Agora);
        outroMes.Should().Throw<RegraVioladaException>();
        var demais = () => LoteDeGuias.Gerar(ConvenioId, 2, 2, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta, Enumerable.Range(1, 101).Select(n => Baixada(n)).ToList(), Arquivo(), Pessoa, Agora);
        demais.Should().Throw<RegraVioladaException>().WithMessage("*até 100 guias*");
        var semArquivo = () => LoteDeGuias.Gerar(ConvenioId, 2, 2, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta, [Baixada(1)], Arquivo() with { Conteudo = [] }, Pessoa, Agora);
        semArquivo.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Entrega_pede_dia_e_protocolo_e_depois_dela_o_lote_nao_se_cancela()
    {
        var hoje = new DateOnly(2026, 11, 12);
        var lote = LoteDeGuias.Gerar(ConvenioId, 1, 1, hoje, TipoDeGuia.Consulta, [Baixada(1)], Arquivo(), Pessoa, Agora);
        ((Action)(() => lote.RegistrarEntrega(null, "X", hoje, Pessoa, Agora))).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("data");
        ((Action)(() => lote.RegistrarEntrega(hoje.AddDays(1), "X", hoje, Pessoa, Agora))).Should().Throw<RegraVioladaException>().WithMessage("*futuro*");
        ((Action)(() => lote.RegistrarEntrega(hoje.AddDays(-1), "X", hoje, Pessoa, Agora))).Should().Throw<RegraVioladaException>().WithMessage("*antes disso*");
        ((Action)(() => lote.RegistrarEntrega(hoje, "  ", hoje, Pessoa, Agora))).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("protocolo");
        lote.Situacao.Should().Be(SituacaoDoLote.Gerado, "nada foi gravado nas recusas");

        lote.RegistrarEntrega(hoje, " PRT-1 ", hoje, Pessoa, Agora);
        (lote.Situacao, lote.EntregueEm, lote.Protocolo).Should().Be((SituacaoDoLote.Entregue, hoje, "PRT-1"));
        ((Action)(() => lote.Cancelar("errado", Pessoa, Agora))).Should().Throw<RegraVioladaException>().WithMessage("*já foi entregue*");
        ((Action)(() => lote.RegistrarEntrega(hoje, "PRT-2", hoje, Pessoa, Agora))).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Cancelar_pede_motivo_e_libera_as_guias()
    {
        var lote = LoteDeGuias.Gerar(ConvenioId, 1, 1, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta, [Baixada(1), Baixada(2)], Arquivo(), Pessoa, Agora);
        ((Action)(() => lote.Cancelar(" ", Pessoa, Agora))).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        lote.Cancelar("Carteirinha errada", Pessoa, Agora);
        lote.Situacao.Should().Be(SituacaoDoLote.Cancelado);
        lote.Guias.Should().OnlyContain(g => g.CanceladaEm == Agora);
        ((Action)(() => lote.Cancelar("de novo", Pessoa, Agora))).Should().Throw<RegraVioladaException>().WithMessage("*cancelado*");
        ((Action)(() => lote.RegistrarEntrega(new DateOnly(2026, 11, 12), "P", new DateOnly(2026, 11, 12), Pessoa, Agora))).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Sem_CNES_ou_sem_nome_a_clinica_nao_gera_e_sem_codigo_nem_CNPJ_o_convenio_nao_gera()
    {
        MontagemDoLote.ImpedimentoDaClinica(Clinica).Should().BeNull();
        MontagemDoLote.ImpedimentoDaClinica(Clinica with { Cnes = null }).Should().Be(MontagemDoLote.FraseSemCnes).And.Contain("Integrações › Dados da clínica");
        MontagemDoLote.ImpedimentoDaClinica(Clinica with { Nome = " " }).Should().Be(MontagemDoLote.FraseSemNome);

        var convenio = ConvenioDeFaturamento.Criar(Guid.NewGuid(), "999999", 30, 30, ExigenciaDeAutorizacao.Nunca, null, Guid.NewGuid(), Agora);
        MontagemDoLote.Identificacao(Clinica, convenio).Should().Be(new IdentificacaoTiss(TipoDeIdentificacaoTiss.Cnpj, "12ABC34501DE35"));
        MontagemDoLote.Impedimento(Clinica with { Cnpj = null }, convenio, "Convênio Fictício").Should().Contain("Convênio Fictício").And.Contain("código da clínica na operadora");
        convenio.DefinirTiss(null, null, "CLIN-01");
        MontagemDoLote.Identificacao(Clinica with { Cnpj = null }, convenio).Should().Be(new IdentificacaoTiss(TipoDeIdentificacaoTiss.CodigoNaOperadora, "CLIN-01"), "o código da operadora vale sobre o CNPJ");
    }

    [Fact]
    public void Acima_de_100_guias_o_grupo_vira_mais_de_um_lote_pela_ordem_do_numero()
    {
        var partes = MontagemDoLote.Partir(Enumerable.Range(1, 250).Reverse().Select(n => Baixada(n)));
        partes.Select(p => p.Count).Should().Equal(100, 100, 50);
        partes[0][0].Numero.Should().Be(1);
        partes[2][^1].Numero.Should().Be(250);
        (MontagemDoLote.QuantosLotes(0), MontagemDoLote.QuantosLotes(100), MontagemDoLote.QuantosLotes(101)).Should().Be((0, 1, 2));
    }

    [Fact]
    public void A_guia_vira_o_lote_TISS_que_passa_no_XSD_e_a_falha_diz_qual_guia()
    {
        var prestador = new PrestadorTiss(MontagemDoLote.Identificacao(Clinica, ConvenioDeFaturamento.Criar(Guid.NewGuid(), "999999", 30, 30, ExigenciaDeAutorizacao.Nunca, null, Guid.NewGuid(), Agora))!,
            Clinica.Nome!, Clinica.Cnes!);
        var operadora = new OperadoraTiss("999999", "Operadora Fictícia");
        var gerador = new GeradorDeLoteTiss();

        var sadt = new[] { Baixada(7, TipoDeGuia.SpSadt, itens: 2), Baixada(3, TipoDeGuia.SpSadt) };
        var (lote, falhas) = MontagemDoLote.ParaTiss(4, 9, Agora, prestador, operadora, TipoDeGuia.SpSadt, sadt);
        falhas.Should().BeEmpty();
        lote!.NumeroLote.Should().Be("4");
        lote.GuiasSpSadt.Select(g => g.NumeroGuiaPrestador).Should().Equal("3", "7");
        lote.GuiasSpSadt[1].Procedimentos.Select(p => (p.Sequencial, p.Procedimento.Codigo, p.ValorTotal)).Should().Equal((1, "10101012", 150m), (2, "40304361", 12.5m));
        lote.GuiasSpSadt[0].TipoAtendimento.Should().Be("23");
        lote.GuiasSpSadt[0].RegimeAtendimento.Should().Be("01");
        lote.GuiasSpSadt[0].ProfissionalSolicitante.Should().Be(new ProfissionalTiss("Dra. Fictícia Exemplo", "06", "000001", "33", "225125"), "conselho e UF vão pelo código TISS");
        var r = gerador.Gerar(lote);
        r.Falhas.Should().BeEmpty(string.Join("\n", r.Falhas.Select(f => f.Frase)));

        var (consulta, _) = MontagemDoLote.ParaTiss(1, 1, Agora, prestador, operadora, TipoDeGuia.Consulta, [Baixada(5)]);
        consulta!.GuiasDeConsulta.Single().NumeroGuiaOperadora.Should().Be("P5", "o número do portal é o numeroGuiaOperadora");
        gerador.Gerar(consulta).Valido.Should().BeTrue();

        var (_, duasNaConsulta) = MontagemDoLote.ParaTiss(1, 1, Agora, prestador, operadora, TipoDeGuia.Consulta, [Baixada(8, itens: 2)]);
        duasNaConsulta.Should().ContainSingle().Which.Should().StartWith("Guia 8:").And.Contain("um procedimento só");

        var comSimbolo = new[] { Baixada(11), Baixada(12, observacao: "Retorno ≠ primeira consulta") };
        var (paraTiss, _) = MontagemDoLote.ParaTiss(1, 1, Agora, prestador, operadora, TipoDeGuia.Consulta, comSimbolo);
        var recusa = gerador.Gerar(paraTiss!);
        recusa.Valido.Should().BeFalse();
        MontagemDoLote.Frases(recusa.Falhas, comSimbolo).Should().ContainSingle().Which.Should().StartWith("Guia 12:").And.Contain("observacao");

        MontagemDoLote.Frases([new FalhaTiss(3, 1, "CBOS", "Guia 2 do arquivo: CBO do profissional com \"x\": o código não está na tabela do padrão TISS.")], comSimbolo)
            .Should().Equal("Guia 12: CBO do profissional com \"x\": o código não está na tabela do padrão TISS.");
    }
}

/// <summary>Lotes no PostgreSQL: geração tudo-ou-nada com a trilha, número por convênio, guia num lote só, duplo clique, entrega e cancelamento.</summary>
public class LotesNoBancoTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Fictício Lote", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Fictício Lote");
        var criado = await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "999999", await a.CategoriaAsync("1.03"),
            PrazoDeEnvioEmDias: 30, PrazoDePagamentoEmDias: 30, ExigeAutorizacao: ExigenciaDeAutorizacao.Nunca));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(criado.Valor, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(criado.Valor, Exame, "Exame fictício", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        return new Cenario(a, criado.Valor, paciente);
    }

    private static async Task<Guid> BaixadaAsync(Cenario c, TipoDeGuia tipo, int dia, string portal, string? observacao = null)
    {
        var guias = c.A.Servico<IServicoDeGuias>();
        var dados = new DadosDaGuia(tipo, c.Convenio, c.Paciente, "Paciente Fictício Lote", "0001234500", new DateOnly(2027, 6, 30), new DateOnly(2026, 11, dia), Medica, null, null,
            [(tipo == TipoDeGuia.Consulta ? Consulta : Exame, null, 1)], observacao, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null);
        var id = (await guias.CriarAsync(dados)).Valor;
        (await c.A.Servico<IServicoDeGuias>().MarcarProntaAsync(id)).Sucesso.Should().BeTrue();
        var baixa = await c.A.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(id, portal)]));
        baixa.Sucesso.Should().BeTrue(baixa.Mensagem);
        return id;
    }

    private static Task<Resultado> ClinicaAsync(AmbienteComBanco a, string? cnes) =>
        a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, "12.ABC.345/01DE-35", null,
            RazaoSocial: "Clínica Fictícia de Exemplo Ltda", Cnes: cnes));

    [FatoComBanco]
    public async Task Sem_CNES_nada_se_gera_e_com_ele_cada_tipo_vira_um_lote_numerado_com_arquivo_valido_e_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var g1 = await BaixadaAsync(c, TipoDeGuia.Consulta, 5, "P-1");
        var g2 = await BaixadaAsync(c, TipoDeGuia.Consulta, 6, "P-2");
        var g3 = await BaixadaAsync(c, TipoDeGuia.SpSadt, 6, "P-3");
        var titulosAntes = await a.Banco().Set<Titulo>().Select(t => new { t.Id, t.ValorTotal }).ToListAsync();

        var painel = await a.Servico<IServicoDeLotes>().LerAsync();
        painel.ImpedimentoDaClinica.Should().Be(MontagemDoLote.FraseSemCnes);
        painel.Resumo.Should().Be(new ResumoDosLotes(3, 380m, 0, 0, 0, 0m));
        painel.SemLote.Select(g => (g.Tipo, g.Guias, g.Valor, g.Lotes)).Should().Equal((TipoDeGuia.Consulta, 2, 300m, 1), (TipoDeGuia.SpSadt, 1, 80m, 1));
        var semCnes = await a.Servico<IServicoDeLotes>().GerarAsync([]);
        (semCnes.Sucesso, semCnes.Campo).Should().Be((false, "cnes"));

        (await ClinicaAsync(a, "123")).Campo.Should().Be("cnes", "o CNES tem 7 números");
        (await ClinicaAsync(a, "9999999")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeLotes>().LerAsync()).ImpedimentoDaClinica.Should().BeNull();

        var r = await a.Servico<IServicoDeLotes>().GerarAsync([]);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Lotes.Select(l => (l.Numero, l.Tipo, l.Guias, l.Valor, l.Situacao)).Should().Equal(
            (1L, TipoDeGuia.Consulta, 2, 300m, SituacaoDoLote.Gerado), (2L, TipoDeGuia.SpSadt, 1, 80m, SituacaoDoLote.Gerado));

        var lotes = await a.Banco().Set<LoteDeGuias>().OrderBy(l => l.Numero).ToListAsync();
        lotes.Select(l => l.Sequencial).Should().Equal(1L, 2L);
        lotes[0].Guias.Select(g => g.GuiaId).Should().BeEquivalentTo([g1, g2]);
        lotes[1].Guias.Single().GuiaId.Should().Be(g3);
        var gerador = new GeradorDeLoteTiss();
        foreach (var l in lotes)
        {
            gerador.Validar(new MemoryStream(l.Arquivo)).Should().BeEmpty("o arquivo guardado é o que passou no XSD");
            Encoding.Latin1.GetString(l.Arquivo).Should().Contain($"<ans:hash>{l.Hash}</ans:hash>").And.Contain("<ans:CNES>9999999</ans:CNES>").And.Contain("<ans:CNPJ>12ABC34501DE35</ans:CNPJ>");
        }

        var arquivo = await a.Servico<IServicoDeLotes>().ArquivoAsync(lotes[0].Id);
        arquivo!.Conteudo.Should().Equal(lotes[0].Arquivo);
        (arquivo.NomeDoArquivo, arquivo.TipoDeConteudo).Should().Be(("lote-tiss-1.xml", "application/xml"));
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(t => t.Acao == "lote.gerado").Select(t => t.Resumo).ToListAsync();
        trilha.Should().HaveCount(2).And.Contain(t => t.Contains("Lote 1 de Convênio Fictício Lote", StringComparison.Ordinal) && t.Contains("Ainda não entregue", StringComparison.Ordinal));
        (await a.Banco().Set<Titulo>().Select(t => new { t.Id, t.ValorTotal }).ToListAsync()).Should().BeEquivalentTo(titulosAntes, "o lote não mexe no recebível");

        var depois = await a.Servico<IServicoDeLotes>().LerAsync();
        depois.SemLote.Should().BeEmpty();
        depois.Resumo.Should().Be(new ResumoDosLotes(0, 0m, 2, 0, 2, 380m));
        var detalhe = await a.Servico<IServicoDeLotes>().DetalharAsync(lotes[0].Id);
        detalhe!.Guias.Select(g => (g.NumeroNoPortal, g.Valor)).Should().Equal(("P-1", 150m), ("P-2", 150m));
        var deNovo = await a.Servico<IServicoDeLotes>().GerarAsync([]);
        (deNovo.Sucesso, deNovo.Mensagem).Should().Match<(bool, string?)>(x => !x.Item1 && x.Item2!.Contains("Não há guia baixada sem lote"));
    }

    [FatoComBanco]
    public async Task Falha_no_padrao_TISS_nao_grava_nenhum_lote_e_diz_qual_guia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await ClinicaAsync(a, "9999999")).Sucesso.Should().BeTrue();
        await BaixadaAsync(c, TipoDeGuia.SpSadt, 5, "P-1");
        var ruim = await BaixadaAsync(c, TipoDeGuia.Consulta, 6, "P-2", observacao: "Retorno ≠ primeira consulta");
        var numero = await a.Banco().Set<Guia>().Where(g => g.Id == ruim).Select(g => g.Numero).SingleAsync();

        var r = await a.Servico<IServicoDeLotes>().GerarAsync([]);
        r.Sucesso.Should().BeFalse();
        var linhas = r.Mensagem!.Split('\n');
        linhas[0].Should().StartWith("Nenhum lote foi gerado");
        linhas.Skip(1).Should().ContainSingle().Which.Should().Contain($"Guia {numero}:").And.Contain("observacao");
        (await a.Banco().Set<LoteDeGuias>().CountAsync()).Should().Be(0, "tudo ou nada: a SP/SADT boa também não foi gravada");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(t => t.Acao == "lote.gerado")).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Duplo_clique_gera_um_lote_so_cancelar_libera_as_guias_e_o_numero_nao_volta_e_entrega_fecha_o_lote()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await ClinicaAsync(a, "9999999")).Sucesso.Should().BeTrue();
        await BaixadaAsync(c, TipoDeGuia.Consulta, 5, "P-1");
        var pedido = new PedidoDeLote(c.Convenio, new DateOnly(2026, 11, 1), TipoDeGuia.Consulta);

        var juntos = await Task.WhenAll(a.Servico<IServicoDeLotes>().GerarAsync([pedido]), a.Servico<IServicoDeLotes>().GerarAsync([pedido]));
        juntos.Count(x => x.Sucesso).Should().Be(1, "duplo clique não lança duas vezes");
        (await a.Banco().Set<LoteDeGuias>().CountAsync()).Should().Be(1);
        var lote = await a.Banco().Set<LoteDeGuias>().SingleAsync();

        a.Usuario.Entrar("Pessoa Só Vê", [PermissoesDoFaturamento.Ver]);
        (await a.Servico<IServicoDeLotes>().CancelarAsync(lote.Id, "x")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoQuemSoFatura();

        (await a.Servico<IServicoDeLotes>().CancelarAsync(lote.Id, " ")).Campo.Should().Be("motivo");
        (await a.Servico<IServicoDeLotes>().CancelarAsync(lote.Id, "Carteirinha errada")).Sucesso.Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(t => t.Acao == "lote.cancelado")).Motivo.Should().Be("Carteirinha errada");
        var livre = await a.Servico<IServicoDeLotes>().LerAsync();
        livre.Resumo.BaixadasSemLote.Should().Be(1, "lote cancelado libera a guia");
        livre.Lotes.Single().Situacao.Should().Be(SituacaoDoLote.Cancelado);

        var novo = await a.Servico<IServicoDeLotes>().GerarAsync([pedido]);
        novo.Valor!.Lotes.Single().Numero.Should().Be(2, "número de lote cancelado não volta");
        var id = novo.Valor.Lotes.Single().LoteId;

        (await a.Servico<IServicoDeLotes>().RegistrarEntregaAsync(id, new DateOnly(2026, 11, 13), "PRT-1")).Campo.Should().Be("data");
        (await a.Servico<IServicoDeLotes>().RegistrarEntregaAsync(id, new DateOnly(2026, 11, 12), null)).Campo.Should().Be("protocolo");
        (await a.Servico<IServicoDeLotes>().RegistrarEntregaAsync(id, new DateOnly(2026, 11, 12), "PRT-1")).Sucesso.Should().BeTrue();
        var entregue = await a.Servico<IServicoDeLotes>().LerAsync();
        entregue.Lotes.First(l => l.LoteId == id).Should().Match<LoteNaLista>(l => l.Situacao == SituacaoDoLote.Entregue && l.Protocolo == "PRT-1" && l.EntregaRegistradaPor == "Diego Faturamento");
        entregue.Resumo.Should().Be(new ResumoDosLotes(0, 0m, 1, 1, 0, 0m));
        (await a.Servico<IServicoDeLotes>().CancelarAsync(id, "tarde demais")).Mensagem.Should().Contain("já foi entregue");
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(t => t.Acao == "lote.entregue")).Resumo.Should().Contain("protocolo PRT-1");
    }
}
