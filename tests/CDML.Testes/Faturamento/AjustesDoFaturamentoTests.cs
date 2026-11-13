using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

public class AjustesDoFaturamentoTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Contraparte, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Teste Convênio");
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123456", await a.CategoriaAsync("1.03")))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Exame, "Exame fictício", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        return new Cenario(a, convenio, contraparte, paciente);
    }

    private static DadosDaGuia Dados(Cenario c, TipoDeGuia tipo, DateOnly atendimento, string codigo, string? carteirinha = "0001234500") =>
        new(tipo, c.Convenio, c.Paciente, "Paciente Teste Convênio", carteirinha, new DateOnly(2027, 6, 30), atendimento, Medica, null, null,
            [(codigo, null, 1)], null, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null);

    private static async Task<Guid> GuiaAsync(Cenario c, DateOnly atendimento, SituacaoDaGuia ate, string? portal = null)
    {
        var id = (await c.A.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.SpSadt, atendimento, Exame))).Valor;
        if (ate is SituacaoDaGuia.Pronta or SituacaoDaGuia.Baixada)
        {
            (await c.A.Servico<IServicoDeGuias>().MarcarProntaAsync(id)).Sucesso.Should().BeTrue();
        }

        if (ate == SituacaoDaGuia.Baixada)
        {
            (await c.A.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(id, portal!)]))).Sucesso.Should().BeTrue();
        }

        return id;
    }

    [FatoComBanco]
    public async Task Preco_retroativo_volta_a_pronta_para_rascunho_atualiza_o_rascunho_e_nunca_mexe_na_baixada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var rascunho = await GuiaAsync(c, new DateOnly(2026, 11, 6), SituacaoDaGuia.Rascunho);
        var pronta = await GuiaAsync(c, new DateOnly(2026, 11, 6), SituacaoDaGuia.Pronta);
        var antesDoPeriodo = await GuiaAsync(c, new DateOnly(2026, 11, 3), SituacaoDaGuia.Pronta);
        var baixada = await GuiaAsync(c, new DateOnly(2026, 11, 6), SituacaoDaGuia.Baixada, "P-1");

        var retroativo = await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(c.Convenio, Exame, "Exame fictício", 95m, new DateOnly(2026, 11, 5)));
        retroativo.Sucesso.Should().BeTrue(retroativo.Mensagem);

        var guias = (await a.Banco().Set<Guia>().ToListAsync()).ToDictionary(g => g.Id);
        guias[pronta].Situacao.Should().Be(SituacaoDaGuia.Rascunho, "o valor do período mudou");
        guias[antesDoPeriodo].Situacao.Should().Be(SituacaoDaGuia.Pronta, "o atendimento é antes da nova vigência");
        guias[baixada].Situacao.Should().Be(SituacaoDaGuia.Baixada);
        guias[baixada].ValorBaixado.Should().Be(80m, "guia baixada nunca muda de valor");
        guias[baixada].Itens.Single().ValorUnitario.Should().Be(80m);
        (await a.Banco().Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().CountAsync(r => r.Acao == "guia.preco.alterado" && r.EntidadeId == pronta)).Should().Be(1);

        var conferida = (await a.Servico<IServicoDeGuias>().ConferirAsync(pronta)).Valor!;
        conferida.Valor.Should().Be(95m);
        conferida.Avisos.Should().ContainSingle(x => x.Codigo == CodigosDeAviso.PrecoAlterado)
            .Which.Texto.Should().Be("o preço de 40304361 mudou na tabela de R$ 80,00 para R$ 95,00: confira o valor e marque como pronta de novo");
        conferida.PodeFicarPronta.Should().BeTrue("o aviso não bloqueia");
        var detalhe = await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(pronta);
        detalhe!.Avisos.Should().Contain(x => x.Codigo == CodigosDeAviso.PrecoAlterado);

        guias[rascunho].Itens.Single().ValorUnitario.Should().Be(95m, "o rascunho já foi precificado na criação e passa ao preço novo na hora");
        var doRascunho = (await a.Servico<IServicoDeGuias>().ConferirAsync(rascunho)).Valor!;
        doRascunho.Valor.Should().Be(95m);
        doRascunho.Avisos.Should().Contain(x => x.Codigo == CodigosDeAviso.PrecoAlterado, "o rascunho tinha R$ 80,00 e passou a R$ 95,00");
        var lista = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Rascunho));
        lista.Pagina.Itens.Single(l => l.GuiaId == rascunho).Valor.Should().Be(95m, "a lista lê o valor gravado, sem conferir");
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(pronta)).Valor!.Valor.Should().Be(95m);
        (await a.Servico<IServicoDeGuias>().ConferirAsync(pronta)).Valor!.Avisos.Should().NotContain(x => x.Codigo == CodigosDeAviso.PrecoAlterado, "depois de marcar pronta, o valor está conferido");
    }

    [FatoComBanco]
    public async Task Encerrar_convenio_e_definitivo_e_pausar_continua_reversivel()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDeConvenios>().PausarAsync(c.Convenio)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().ReativarAsync(c.Convenio)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().EncerrarAsync(c.Convenio)).Sucesso.Should().BeTrue();

        var reativar = await a.Servico<IServicoDeConvenios>().ReativarAsync(c.Convenio);
        reativar.Sucesso.Should().BeFalse();
        reativar.Mensagem.Should().Be("Convênio encerrado não volta: cadastre de novo se a clínica voltar a atender.");
        (await a.Servico<IServicoDeConvenios>().PausarAsync(c.Convenio)).Mensagem.Should().Be("Este convênio está encerrado.");
        (await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync()).Situacao.Should().Be(SituacaoDoConvenio.Encerrado);
    }

    [FatoComBanco]
    public async Task Pendencia_estruturada_e_aviso_de_guia_possivelmente_repetida_que_nao_bloqueia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var semNada = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 5), "99999999", carteirinha: null))).Valor;

        var conferencia = (await a.Servico<IServicoDeGuias>().ConferirAsync(semNada)).Valor!;
        conferencia.Detalhes.Select(d => (d.Codigo, d.Campo, d.Acao)).Should().Equal(
            (CodigosDePendencia.CarteirinhaAusente, "carteirinha", AcoesDePendencia.CompletarCarteirinha),
            (CodigosDePendencia.ItemSemPreco, "itens", AcoesDePendencia.IncluirPreco));
        conferencia.Detalhes[1].Referencia.Should().Be("99999999");
        conferencia.Pendencias.Should().Equal(conferencia.Detalhes.Select(d => d.Texto), "as frases de sempre continuam, na mesma ordem");
        conferencia.Pendencias[0].Should().Be("informe a carteirinha do paciente");
        var detalhe = await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(semNada);
        detalhe!.PendenciasDetalhadas!.Select(d => d.Codigo).Should().Equal(conferencia.Detalhes.Select(d => d.Codigo));
        detalhe.Pendencias.Should().Equal(conferencia.Pendencias);

        var primeira = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 6), Consulta))).Valor;
        var segunda = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 6), Consulta))).Valor;
        var outroDia = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 7), Consulta))).Valor;
        var aviso = (await a.Servico<IServicoDeGuias>().ConferirAsync(segunda)).Valor!.Avisos.Should().ContainSingle(x => x.Codigo == CodigosDeAviso.PossivelRepeticao).Subject;
        aviso.GuiaRelacionadaId.Should().Be(primeira);
        aviso.Texto.Should().Be($"possível guia repetida: a guia {(await a.Banco().Set<Guia>().SingleAsync(g => g.Id == primeira)).Numero} tem o mesmo paciente, convênio, procedimento e data");
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(segunda)).Sucesso.Should().BeTrue("o aviso não bloqueia");
        (await a.Servico<IServicoDeGuias>().ConferirAsync(outroDia)).Valor!.Avisos.Should().BeEmpty();

        (await a.Servico<IServicoDeGuias>().CancelarAsync(primeira, "lançada em duplicidade")).Sucesso.Should().BeTrue();
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(segunda))!.Avisos.Should().BeNullOrEmpty("a pronta não tem conferência pendente, e a repetida foi cancelada");
    }

    [FatoComBanco]
    public async Task Rascunho_ja_nasce_com_o_preco_da_tabela_e_a_leitura_traz_o_valor_sem_conferir()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var guia = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, TipoDeGuia.SpSadt, new DateOnly(2026, 11, 6), Exame))).Valor;

        var lista = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Rascunho));
        lista.Pagina.Itens.Single().Valor.Should().Be(80m);
        lista.ValorDoFiltro.Should().Be(80m);
        (await a.Servico<IConsultasDoFaturamento>().TotaisPorSituacaoAsync(new FiltroDeGuias())).Single(t => t.Situacao == SituacaoDaGuia.Rascunho).Valor.Should().Be(80m);

        (await a.Servico<IServicoDeGuias>().EditarAsync(guia, Dados(c, TipoDeGuia.Consulta, new DateOnly(2026, 11, 6), Consulta))).Sucesso.Should().BeTrue();
        (await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Rascunho))).Pagina.Itens.Single().Valor.Should().Be(150m, "editar precifica de novo");
    }
}
