using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

public class FaturamentoNoBancoTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid ContraparteDoConvenio, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Teste Convênio");
        var criado = await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123456", await a.CategoriaAsync("1.03"),
            PrazoDeEnvioEmDias: 10, PrazoDePagamentoEmDias: 30, ExigeAutorizacao: ExigenciaDeAutorizacao.SoNosProcedimentos, ProcedimentosQueExigemAutorizacao: [Exame]));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        var convenios = a.Servico<IServicoDeConvenios>();
        (await convenios.IncluirPrecoAsync(new NovoPreco(criado.Valor, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(criado.Valor, Exame, "Exame fictício", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(criado.Valor, Exame, "Exame fictício", 90m, new DateOnly(2026, 11, 10)))).Sucesso.Should().BeTrue();
        return new Cenario(a, criado.Valor, contraparte, paciente);
    }

    private static DadosDaGuia Dados(Cenario c, TipoDeGuia tipo, DateOnly atendimento, string? autorizacao, params (string Codigo, int Qtd)[] itens) =>
        new(tipo, c.Convenio, c.Paciente, "Paciente Teste Convênio", "0001234500", new DateOnly(2027, 6, 30), atendimento, Medica, autorizacao,
            autorizacao is null ? null : new DateOnly(2026, 12, 31), itens.Select(i => (i.Codigo, (string?)null, i.Qtd)).ToList(), null,
            tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null,
            autorizacao is null ? null : new DateOnly(2026, 11, 1));

    [FatoComBanco]
    public async Task Convenio_novo_nasce_com_o_cadastro_no_mesmo_salvamento_sem_ir_a_Cadastros()
    {
        // B45: na produção não havia como cadastrar convênio (Cadastros não tem o tipo Convênio).
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var convenios = a.Servico<IServicoDeConvenios>();
        var dados = new DadosDoConvenioDeFaturamento(Guid.Empty, "999985", await a.CategoriaAsync("1.03"), PrazoDeEnvioEmDias: 30, PrazoDePagamentoEmDias: 30,
            ExigeAutorizacao: ExigenciaDeAutorizacao.Nunca);

        var criado = await convenios.CriarComCadastroAsync("Saúde Fictícia Mais", null, dados);
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        await using (var banco = a.Banco())
        {
            var convenio = await banco.Set<ConvenioDeFaturamento>().AsNoTracking().SingleAsync(c => c.Id == criado.Valor);
            var cadastro = await banco.Set<Contraparte>().AsNoTracking().SingleAsync(c => c.Id == convenio.ContraparteId);
            cadastro.Nome.Should().Be("Saúde Fictícia Mais");
            cadastro.Tipo.Should().Be(TipoDeContraparte.Convenio);
            (await banco.Set<RegistroDeAuditoria>().AsNoTracking().Select(r => r.Acao).ToListAsync()).Should().Contain(["contraparte.criada", "convenio.criado"]);
        }

        (await convenios.CriarComCadastroAsync("Saúde Fictícia Mais", null, dados with { RegistroAns = "999984" })).Campo.Should().Be("nome", "o mesmo convênio não se cadastra duas vezes");
        (await convenios.CriarComCadastroAsync("  ", null, dados)).Campo.Should().Be("nome");
        (await convenios.CriarComCadastroAsync("Outro Fictício", null, dados with { RegistroAns = "12" })).Sucesso.Should().BeFalse("o ANS errado não deixa o cadastro pela metade");
        (await a.Banco().Set<Contraparte>().CountAsync(c => c.Nome == "Outro Fictício")).Should().Be(0);

        a.Usuario.Entrar("Joana Recepção", [CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver]);
        (await convenios.CriarComCadastroAsync("Mais Um Fictício", null, dados)).Sucesso.Should().BeFalse("só quem configura o faturamento");
    }

    [FatoComBanco]
    public async Task Ciclo_completo_conferencia_baixa_em_lote_recebivel_por_competencia_e_retorno()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoQuemSoFatura();
        var guias = a.Servico<IServicoDeGuias>();

        var consulta = (await guias.CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)))).Valor;
        var sadt = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.SpSadt, new DateOnly(2026, 11, 6), null, (Exame, 2)))).Valor;
        var tardia = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.SpSadt, new DateOnly(2026, 11, 12), "AUT-2", (Exame, 1)))).Valor;
        var numeros = await a.Banco().Set<Guia>().OrderBy(g => g.Numero).Select(g => g.Numero).ToListAsync();
        numeros.Should().Equal(1L, 2L, 3L);

        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(consulta)).Valor!.Valor.Should().Be(150m);
        var semAutorizacao = await a.Servico<IServicoDeGuias>().MarcarProntaAsync(sadt);
        semAutorizacao.Sucesso.Should().BeFalse();
        semAutorizacao.Mensagem.Should().Contain("exige autorização para 40304361");
        (await a.Servico<IServicoDeGuias>().EditarAsync(sadt, Dados(c, TipoDeGuia.SpSadt, new DateOnly(2026, 11, 6), "AUT-1", (Exame, 2)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(sadt)).Valor!.Valor.Should().Be(160m, "o preço vigente em 06/11 era R$ 80,00");
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(tardia)).Valor!.Valor.Should().Be(90m, "o preço de R$ 90,00 vale desde 10/11");

        var lista = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Pronta));
        lista.Pagina.Total.Should().Be(3);
        (await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Pronta, Tipo: TipoDeGuia.SpSadt))).Pagina.Total.Should().Be(2, "o filtro por tipo deixa só as SP/SADT");
        var linhaConsulta = lista.Pagina.Itens.Single(l => l.GuiaId == consulta);
        linhaConsulta.DiasSemBaixa.Should().Be(7);
        linhaConsulta.PrazoDeEnvio.Should().Be(new DateOnly(2026, 11, 15));
        linhaConsulta.PrazoDeEnvioVencido.Should().BeFalse();
        linhaConsulta.RotuloDaSituacao.Should().Be("Pronta para registrar");

        var lote = await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(consulta, "P-1001"), new BaixaDeGuia(sadt, "P-1002")]));
        lote.Sucesso.Should().BeTrue(lote.Mensagem);
        lote.Valor!.Valor.Should().Be(310m);
        var titulo = await a.Banco().Set<Titulo>().SingleAsync();
        titulo.ContraparteId.Should().Be(c.ContraparteDoConvenio);
        titulo.Origem.Should().Be(OrigemDoTitulo.LoteDeConvenio);
        titulo.Competencia.Should().Be(new DateOnly(2026, 11, 1));
        titulo.ValorTotal.Should().Be(310m);
        titulo.Parcelas[0].Vencimento.Should().Be(new DateOnly(2026, 12, 14), "12/11 + 30 dias = 12/12, sábado");

        var repetido = await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(tardia, "P-1001")]));
        repetido.Motivo.Should().Be(MotivoDaFalha.Conflito);
        repetido.Mensagem.Should().Contain("já está em outra guia do mesmo convênio");
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(tardia, "P-1003")]))).Sucesso.Should().BeTrue();
        var somado = await a.Banco().Set<Titulo>().SingleAsync();
        somado.ValorTotal.Should().Be(400m, "a mesma competência soma no mesmo recebível");
        somado.Parcelas[0].Vencimento.Should().Be(new DateOnly(2026, 12, 14));

        (await a.Servico<IServicoDeGuias>().CorrigirNumeroDoPortalAsync(consulta, "P-1000", "digitado errado")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(consulta, 150m)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(sadt, 100m)).Campo.Should().Be("motivoDaGlosa");
        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(sadt, 100m, "Quantidade acima do autorizado")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().DarComoPerdaAsync(sadt, "Recurso negado")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeGuias>().DarComoPerdaAsync(sadt, "Recurso negado")).Sucesso.Should().BeTrue();

        var detalhe = await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(sadt);
        detalhe!.Situacao.Should().Be(SituacaoDaGuia.Perda);
        detalhe.ValorGlosado.Should().Be(60m);
        detalhe.TituloId.Should().Be(somado.Id);
        detalhe.Historico.Select(h => h.Frase).Should().ContainInOrder(
            "Guia 2 criada: Paciente Teste Convênio, atendimento em 06/11/2026",
            "Guia 2 conferida e pronta para registrar: R$ 160,00",
            "Guia 2 registrada no portal com o número P-1002 em 12/11/2026: R$ 160,00");
        var detalheConsulta = await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(consulta);
        detalheConsulta!.NumeroNoPortal.Should().Be("P-1000");
        detalheConsulta.Historico.Should().Contain(h => h.Motivo == "digitado errado" && h.Frase.Contains("de P-1001 para P-1000", StringComparison.Ordinal));

        var totais = await a.Servico<IConsultasDoFaturamento>().TotaisPorSituacaoAsync(new FiltroDeGuias());
        totais.Single(t => t.Situacao == SituacaoDaGuia.Paga).Should().Be(new TotalPorSituacaoDaGuia(SituacaoDaGuia.Paga, "Paga", 1, 150m));
        totais.Single(t => t.Situacao == SituacaoDaGuia.Baixada).Valor.Should().Be(90m);
        totais.Should().HaveCount(Enum.GetValues<SituacaoDaGuia>().Length);
    }

    [FatoComBanco]
    public async Task Convenio_pausa_encerra_exclui_so_sem_uso_e_sincroniza_o_prazo_no_financeiro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Banco().Set<Contraparte>().SingleAsync(x => x.Id == c.ContraparteDoConvenio)).PrazoDeRecebimentoEmDias.Should().Be(30);
        var outra = await a.ContraparteAsync("Fornecedor Que Não É Convênio", TipoDeContraparte.Fornecedor);
        (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(outra, "654321", await a.CategoriaAsync("1.03")))).Campo.Should().Be("contraparte");
        (await a.Servico<IServicoDeConvenios>().AlterarAsync(c.Convenio, new DadosDoConvenioDeFaturamento(c.ContraparteDoConvenio, "123456", await a.CategoriaAsync("1.03"), 10, 45))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<Contraparte>().SingleAsync(x => x.Id == c.ContraparteDoConvenio)).PrazoDeRecebimentoEmDias.Should().Be(45);

        (await a.Servico<IServicoDeConvenios>().PausarAsync(c.Convenio)).Sucesso.Should().BeTrue();
        var pausado = await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)));
        pausado.Mensagem.Should().Contain("pausado");
        (await a.Servico<IServicoDeConvenios>().ReativarAsync(c.Convenio)).Sucesso.Should().BeTrue();
        var guia = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(guia)).Sucesso.Should().BeTrue();

        var detalhe = await a.Servico<IConsultasDoFaturamento>().ObterConvenioAsync(c.Convenio);
        detalhe!.Convenio.PrecosVigentes.Should().Be(2);
        detalhe.Convenio.GuiasNaoBaixadas.Should().Be(1);
        detalhe.Tabela.Where(t => t.CodigoTuss == Exame).Select(t => (t.Valor, t.VigenteAte)).Should().Equal((90m, (DateOnly?)null), (80m, new DateOnly(2026, 11, 9)));
        var precoConsulta = detalhe.Tabela.Single(t => t.CodigoTuss == Consulta);
        precoConsulta.Usado.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().ExcluirPrecoAsync(precoConsulta.PrecoId)).Mensagem.Should().Contain("já foi usado");
        var exameNovo = detalhe.Tabela.Single(t => t.CodigoTuss == Exame && t.VigenteAte is null);
        (await a.Servico<IServicoDeConvenios>().ExcluirPrecoAsync(exameNovo.PrecoId)).Sucesso.Should().BeTrue();

        (await a.Servico<IServicoDeConvenios>().ExcluirAsync(c.Convenio)).Mensagem.Should().Contain("encerre");
        (await a.Servico<IServicoDeConvenios>().EncerrarAsync(c.Convenio)).Sucesso.Should().BeTrue();
        (await a.Servico<IConsultasDoFaturamento>().ListarConveniosAsync()).Should().BeEmpty();
        (await a.Servico<IConsultasDoFaturamento>().ListarConveniosAsync(incluirEncerrados: true)).Single().Situacao.Should().Be(SituacaoDoConvenio.Encerrado);

        var semUso = await a.ContraparteAsync("Convênio Beta Saúde", TipoDeContraparte.Convenio);
        var beta = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(semUso, "654321", await a.CategoriaAsync("1.03")))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(beta, Consulta, "Consulta", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().ExcluirAsync(beta)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ConvenioDeFaturamento>().CountAsync(x => x.Id == beta)).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Baixa_em_lote_grava_inteira_ou_nada_e_competencia_fechada_vai_para_o_mes_da_baixa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var outubro = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 10, 20), null, (Consulta, 1)))).Valor;
        var rascunho = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(outubro)).Sucesso.Should().BeTrue();

        var misto = await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(outubro, "P-1"), new BaixaDeGuia(rascunho, "P-2")]));
        misto.Sucesso.Should().BeFalse();
        misto.Mensagem.Should().Contain("não está pronta");
        (await a.Banco().Set<Guia>().SingleAsync(g => g.Id == outubro)).Situacao.Should().Be(SituacaoDaGuia.Pronta, "o lote grava inteiro ou não grava");
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(0);

        (await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 10)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(outubro, "P-1")]))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<Titulo>().SingleAsync()).Competencia.Should().Be(new DateOnly(2026, 11, 1), "outubro está fechado: o recebível entra como ajuste no mês da baixa");
    }

    [FatoComBanco]
    public async Task Permissoes_do_faturamento_e_perfis_de_partida()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoQuemSoFatura();
        (await a.Servico<IServicoDeConvenios>().PausarAsync(c.Convenio)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)))).Sucesso.Should().BeTrue("o Financeiro também fatura (um perfil só)");
        a.Usuario.Entrar("Pessoa Que Só Lê", [PermissoesDoFaturamento.Ver]);
        (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), null, (Consulta, 1)))).Mensagem.Should().Be("Você não tem permissão para lançar guias. Peça ao gestor para liberar.");

        var campos = typeof(PermissoesDoFaturamento).GetFields().Select(f => (Codigo: (string)f.GetRawConstantValue()!, Atributo: (PermissaoAttribute)Attribute.GetCustomAttribute(f, typeof(PermissaoAttribute))!)).ToDictionary(x => x.Codigo, x => x.Atributo.PerfisDePartida);
        campos[PermissoesDoFaturamento.Ver].Should().Be(PerfilDePartida.Financeiro);
        campos[PermissoesDoFaturamento.Lancar].Should().Be(PerfilDePartida.Financeiro);
        campos[PermissoesDoFaturamento.Baixar].Should().Be(PerfilDePartida.Financeiro);
        campos[PermissoesDoFaturamento.Configurar].Should().Be(PerfilDePartida.Nenhum);
        campos[PermissoesDoFaturamento.AprovarPerda].Should().Be(PerfilDePartida.Nenhum);
    }

    [FatoComBanco]
    public async Task Tiss_cadastro_do_convenio_e_autorizacao_completada_na_baixa_com_o_que_o_portal_mostrou()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDeConvenios>().AlterarAsync(c.Convenio, new DadosDoConvenioDeFaturamento(c.ContraparteDoConvenio, "123456", await a.CategoriaAsync("1.03"), 10, 30,
            ExigenciaDeAutorizacao.SoNosProcedimentos, [Exame], "4.03.00", 30, "CLI-0001"))).Sucesso.Should().BeTrue();
        var convenio = (await a.Servico<IConsultasDoFaturamento>().ObterConvenioAsync(c.Convenio))!;
        (convenio.Convenio.VersaoTiss, convenio.Convenio.PrazoDeRecursoEmDias, convenio.Convenio.CodigoDaClinicaNaOperadora).Should().Be(("4.03.00", 30, "CLI-0001"));
        convenio.Tabela.Should().OnlyContain(l => l.CodigoTabela == "22");

        var guia = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.SpSadt, new DateOnly(2026, 11, 6), "SENHA-1", (Exame, 1)))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(guia)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12),
            [new BaixaDeGuia(guia, "OPER-77", "SENHA-2", new DateOnly(2026, 11, 2), new DateOnly(2027, 1, 31))]))).Sucesso.Should().BeTrue();

        var d = (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(guia))!;
        d.NumeroNoPortal.Should().Be("OPER-77", "é o numeroGuiaOperadora");
        (d.SenhaDaAutorizacao, d.DataDaAutorizacao, d.ValidadeDaSenha).Should().Be(("SENHA-2", new DateOnly(2026, 11, 2), new DateOnly(2027, 1, 31)));
        (d.TipoDeAtendimento, d.IndicacaoDeAcidente, d.RegimeDeAtendimento, d.CaraterDoAtendimento, d.AtendimentoRecemNato)
            .Should().Be((TipoDeAtendimento.Exame, IndicacaoDeAcidente.NaoAcidente, RegimeDeAtendimento.Ambulatorial, CaraterDoAtendimento.Eletivo, false));
        d.Itens.Single().CodigoTabela.Should().Be("22");
    }
}
