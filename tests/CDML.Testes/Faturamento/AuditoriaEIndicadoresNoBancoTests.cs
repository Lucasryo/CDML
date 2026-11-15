using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Ligacoes;
using CDML.Web.Previa;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>
/// A auditoria das guias e os indicadores dos convênios sobre o motor e o Postgres de verdade, e a ligação dos Indicadores
/// com as permissões de cada bloco. Hoje: 12/11/2026.
/// </summary>
public class AuditoriaEIndicadoresNoBancoTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed record Cenario(Guid Exige, Guid Livre, Guid Paciente);

    private static async Task<Cenario> MontarAsync(AmbienteComBanco a)
    {
        await a.PlanoInicialAsync();
        var paciente = await a.ContraparteAsync("Paciente Fictícia Auditoria");
        var categoria = await a.CategoriaAsync("1.03");
        var convenios = a.Servico<IServicoDeConvenios>();
        var exige = (await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Fictício Exige", TipoDeContraparte.Convenio), "999981", categoria,
            PrazoDeEnvioEmDias: 60, PrazoDePagamentoEmDias: 30, ExigeAutorizacao: ExigenciaDeAutorizacao.SoNosProcedimentos, ProcedimentosQueExigemAutorizacao: [Exame]))).Valor;
        var livre = (await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Fictício Livre", TipoDeContraparte.Convenio), "999982", categoria,
            PrazoDeEnvioEmDias: 60, PrazoDePagamentoEmDias: 45))).Valor;
        foreach (var convenio in new[] { exige, livre })
        {
            (await convenios.IncluirPrecoAsync(new NovoPreco(convenio, Consulta, "Consulta em consultório", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
            (await convenios.IncluirPrecoAsync(new NovoPreco(convenio, Exame, "Hemograma", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        }

        a.Usuario.EntrarComoQuemSoFatura();
        return new Cenario(exige, livre, paciente);
    }

    private static async Task<Guid> GuiaAsync(AmbienteComBanco a, Cenario c, Guid convenio, string codigo, DateOnly dia)
    {
        var r = await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(codigo == Consulta ? TipoDeGuia.Consulta : TipoDeGuia.SpSadt, convenio, c.Paciente, "Paciente Fictícia Auditoria", "0001234500",
            new DateOnly(2027, 6, 30), dia, Medica, null, null, [(codigo, null, 1)], null, codigo == Consulta ? TipoDeConsulta.Primeira : null, codigo == Consulta ? null : TipoDeAtendimento.Exame, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    [FatoComBanco]
    public async Task Auditoria_confere_rascunhos_e_prontas_agrupa_por_regra_e_convenio_e_nao_grava_nada()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var c = await MontarAsync(a);
        var semSenha1 = await GuiaAsync(a, c, c.Exige, Exame, new DateOnly(2026, 11, 10));
        var semSenha2 = await GuiaAsync(a, c, c.Exige, Exame, new DateOnly(2026, 11, 11));
        var pronta = await GuiaAsync(a, c, c.Livre, Consulta, new DateOnly(2026, 11, 10));
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(pronta)).Sucesso.Should().BeTrue();
        var repetida = await GuiaAsync(a, c, c.Livre, Consulta, new DateOnly(2026, 11, 10));   // mesmo paciente, convênio, data e procedimento
        var baixada = await GuiaAsync(a, c, c.Livre, Consulta, new DateOnly(2026, 11, 9));     // já baixada: fora da auditoria
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(baixada)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(Hoje, [new BaixaDeGuia(baixada, "P-AUD-1")]))).Sucesso.Should().BeTrue();

        var r = await a.Servico<IConsultasDoFaturamento>().AuditarGuiasAsync();
        r.Resumo.Should().Be(new ResumoDaAuditoria(Conferidas: 4, Convenios: 2, SemPendencia: 2, ValorSemPendencia: 240m, JaProntas: 1, ComPendencia: 2, ValorComPendencia: 160m, ComAviso: 2));
        r.Achados.Select(x => (x.Codigo, x.Convenio, x.Efeito)).Should().Equal(
            (CodigosDePendencia.AutorizacaoAusente, "Convênio Fictício Exige", EfeitoDaRegra.Bloqueia),
            (CodigosDePendencia.DataDaAutorizacaoAusente, "Convênio Fictício Exige", EfeitoDaRegra.Bloqueia),
            (CodigosDeAviso.PossivelRepeticao, "Convênio Fictício Livre", EfeitoDaRegra.Atencao));
        r.Achados[0].Should().Match<AchadoDaAuditoria>(x => x.Regra == "Autorização exigida sem senha" && x.ConvenioId == c.Exige && x.Valor == 160m);
        r.Achados[0].Guias.Select(g => g.GuiaId).Should().Equal(semSenha1, semSenha2);
        r.Achados[0].Guias[0].Should().Match<GuiaNaAuditoria>(g => g.Paciente == "Paciente Fictícia Auditoria" && g.Valor == 80m && g.DataDoAtendimento == new DateOnly(2026, 11, 10)
            && g.Frase.StartsWith("o convênio exige autorização para 40304361"));
        r.Achados[2].Guias.Select(g => g.GuiaId).Should().Equal(pronta, repetida);
        r.Achados[2].Guias[0].Frase.Should().StartWith("possível guia repetida");

        // Bate com a porta "Abrir nas guias": as mesmas guias com pendência do convênio.
        var naLista = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(ConvenioId: c.Exige, SoComPendencia: true));
        naLista.Pagina.Itens.Select(g => g.GuiaId).Should().BeEquivalentTo([semSenha1, semSenha2]);
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(pronta))!.Situacao.Should().Be(SituacaoDaGuia.Pronta, "a auditoria só lê");

        (await new AuditoriaSobreOMotor(a.Servico<IConsultasDoFaturamento>()).LerAsync()).Resumo.Conferidas.Should().Be(4);
        a.Usuario.Entrar("Sem Faturamento", [PermissoesDoFinanceiro.Ver]);
        var semVer = async () => await a.Servico<IConsultasDoFaturamento>().AuditarGuiasAsync();
        await semVer.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Indicadores_dos_convenios_medem_glosa_e_prazo_da_baixa_ao_retorno_no_periodo_e_a_ligacao_respeita_as_permissoes()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 9, 29));
        var c = await MontarAsync(a);
        async Task<Guid> BaixadaAsync(Guid convenio, string portal)
        {
            var id = await GuiaAsync(a, c, convenio, Consulta, new DateOnly(2026, 9, 28));
            (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(id)).Sucesso.Should().BeTrue();
            (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 9, 29), [new BaixaDeGuia(id, portal)]))).Sucesso.Should().BeTrue();
            return id;
        }

        var paga = await BaixadaAsync(c.Exige, "P-IND-1");
        var glosada = await BaixadaAsync(c.Exige, "P-IND-2");
        var livre = await BaixadaAsync(c.Livre, "P-IND-3");
        var deOutubro = await BaixadaAsync(c.Livre, "P-IND-4");
        await BaixadaAsync(c.Livre, "P-IND-5");                                  // sem retorno: não entra
        var cancelada = await BaixadaAsync(c.Exige, "P-IND-6");
        a.Relogio.Hoje = Hoje;
        var guias = () => a.Servico<IServicoDeGuias>();
        (await guias().RegistrarRetornoAsync(paga, 120m, null, new DateOnly(2026, 11, 3))).Sucesso.Should().BeTrue();                              // 35 dias
        (await guias().RegistrarRetornoAsync(glosada, 90m, "Valor diferente da tabela", new DateOnly(2026, 11, 10))).Sucesso.Should().BeTrue();    // 42 dias, glosa de 30
        (await guias().RegistrarRetornoAsync(livre, 120m, null, new DateOnly(2026, 11, 1))).Sucesso.Should().BeTrue();                             // 33 dias
        (await guias().RegistrarRetornoAsync(deOutubro, 60m, "Falta o pedido médico", new DateOnly(2026, 10, 20))).Sucesso.Should().BeTrue();      // outubro: glosa de 60

        var novembro = await a.Servico<IConsultasDoFaturamento>().IndicadoresDosConveniosAsync(new DateOnly(2026, 11, 1), Hoje);
        novembro.Convenios.Should().Equal(
            new ConvenioNosIndicadores(c.Exige, "Convênio Fictício Exige", 2, 240m, 30m, 12.5m, 39, 30),     // (35 + 42) ÷ 2 = 38,5 → 39
            new ConvenioNosIndicadores(c.Livre, "Convênio Fictício Livre", 1, 120m, 0m, 0m, 33, 45));
        (novembro.GuiasComRetorno, novembro.Apresentado, novembro.Glosado, novembro.PercentualDeGlosa, novembro.PrazoRealEmDias).Should().Be((3, 360m, 30m, 8.3m, 37));
        var outubro = await a.Servico<IConsultasDoFaturamento>().IndicadoresDosConveniosAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));
        (outubro.GuiasComRetorno, outubro.PercentualDeGlosa, outubro.PrazoRealEmDias).Should().Be((1, 50m, 21));
        var setembro = await a.Servico<IConsultasDoFaturamento>().IndicadoresDosConveniosAsync(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        (setembro.GuiasComRetorno, setembro.PercentualDeGlosa, setembro.PrazoRealEmDias).Should().Be((0, null, null), "sem retorno no período não há dado");
        cancelada.Should().NotBeEmpty();

        // A ligação: quem só vê o faturamento recebe glosa e prazo; quem só vê o financeiro, o que entrou e o particular em atraso.
        var regua = new BancoDaPrevia(a.Servico<IRelogio>()).Regua;
        IndicadoresSobreOMotor Tela() => new(a.Servico<ILeiturasDoPainel>(), new ConsultasDaCobranca(regua.Repositorio, regua.Titulos, regua.Clinica, regua.Email, regua.Calendario, a.Servico<IRelogio>()),
            a.Servico<IConsultasDoFaturamento>(), a.Servico<IUsuarioAtual>(), a.Servico<IRelogio>());
        a.Usuario.Entrar("Só Vê Faturamento", [PermissoesDoFaturamento.Ver]);
        var soFaturamento = await Tela().LerAsync(PeriodoDaAnalise.Mes);
        soFaturamento.Intervalo.Should().Be(IntervaloDaAnalise.De(PeriodoDaAnalise.Mes, Hoje));
        (soFaturamento.Entradas, soFaturamento.Particular).Should().Be((null, null));
        soFaturamento.Convenios!.PercentualDeGlosa.Should().Be(8.3m);
        soFaturamento.GlosaNoAnterior.Should().Be(50m);
        (await Tela().LerAsync(PeriodoDaAnalise.Trimestre)).Should().Match<CDML.Web.Contratos.IndicadoresNaTela>(t => t.Convenios!.GuiasComRetorno == 4 && t.GlosaNoAnterior == null);

        a.Usuario.Entrar("Só Vê Financeiro", [PermissoesDoFinanceiro.Ver]);
        var soFinanceiro = await Tela().LerAsync(PeriodoDaAnalise.Ano);
        (soFinanceiro.Convenios, soFinanceiro.GlosaNoAnterior).Should().Be((null, null));
        soFinanceiro.Entradas.Should().Be(new CDML.Web.Contratos.EntradasDoPeriodo(0m, 0m));
        soFinanceiro.Entradas!.Variacao.Should().BeNull("sem entrada no período anterior não há base para comparar");
        soFinanceiro.Particular.Should().NotBeNull();
    }
}
