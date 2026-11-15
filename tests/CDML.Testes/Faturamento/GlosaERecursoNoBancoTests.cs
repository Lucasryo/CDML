using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

/// <summary>
/// A glosa abate o recebível do convênio no mesmo salvamento do retorno, e o recurso em passos devolve o recuperado
/// (docs/decisoes/glosa-e-recurso.md), sobre o motor e o Postgres de verdade. Hoje: 12/11/2026. Dados inventados.
/// </summary>
public class GlosaERecursoNoBancoTests
{
    private const string Consulta = "10101012";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Fictício Recurso", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Fictícia Recurso");
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "999971", await a.CategoriaAsync("1.03"),
            PrazoDeEnvioEmDias: 60, PrazoDePagamentoEmDias: 30, PrazoDeRecursoEmDias: 30))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoQuemSoFatura();
        return new Cenario(a, convenio, paciente);
    }

    /// <summary>Uma consulta de R$ 150,00 baixada no dia dado (o recebível do convênio nasce ou cresce no mesmo salvamento).</summary>
    private static async Task<Guid> BaixadaAsync(Cenario c, string portal, DateOnly atendimento, DateOnly baixa)
    {
        var a = c.A;
        var id = (await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, c.Convenio, c.Paciente, "Paciente Fictícia Recurso", "0001234500",
            new DateOnly(2027, 6, 30), atendimento, Medica, null, null, [(Consulta, null, 1)], null, TipoDeConsulta.Primeira))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(id)).Sucesso.Should().BeTrue();
        var r = await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(baixa, [new BaixaDeGuia(id, portal)]));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return id;
    }

    private static async Task<Titulo> TituloAsync(AmbienteComBanco a, Guid guiaId)
    {
        var tituloId = (await a.Banco().Set<Guia>().SingleAsync(g => g.Id == guiaId)).TituloId;
        return await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == tituloId);
    }

    private static async Task<decimal> AReceberDoConvenioAsync(AmbienteComBanco a) =>
        (await a.Servico<ILeiturasDoPainel>().AReceberPorOrigemAsync()).Fatias.Where(f => f.Origem == OrigemDoRecebivel.Convenio).Sum(f => f.Valor);

    [FatoComBanco]
    public async Task Glosa_abate_o_recebivel_no_mesmo_salvamento_e_as_telas_leem_o_valor_abatido()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = new DateOnly(2026, 11, 12);
        var primeira = await BaixadaAsync(c, "R-1", new DateOnly(2026, 11, 3), dia);
        await BaixadaAsync(c, "R-2", new DateOnly(2026, 11, 4), dia);
        (await TituloAsync(a, primeira)).ValorTotal.Should().Be(300m);
        (await AReceberDoConvenioAsync(a)).Should().Be(300m);

        // Recusa não grava nada: nem a guia, nem o título.
        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(primeira, 100m)).Campo.Should().Be("motivoDaGlosa");
        (await TituloAsync(a, primeira)).ValorTotal.Should().Be(300m);

        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(primeira, 100m, "Cobrança em duplicidade", dia)).Sucesso.Should().BeTrue();
        var titulo = await TituloAsync(a, primeira);
        titulo.ValorTotal.Should().Be(250m, "a glosa abate o recebível na hora");
        var ajuste = await a.Banco().Set<AjusteDeValorDoTitulo>().SingleAsync();
        ajuste.Should().Match<AjusteDeValorDoTitulo>(x => x.TituloId == titulo.Id && x.Valor == -50m && x.Origem == "glosa" && x.ReferenciaId == primeira
            && x.Competencia == new DateOnly(2026, 11, 1) && x.FeitoPorNome == "Diego Faturamento" && x.Motivo == "Glosa da guia 1: Cobrança em duplicidade");
        (await a.Banco().Set<Guia>().SingleAsync(g => g.Id == primeira)).ValorAbatidoDoTitulo.Should().Be(50m);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.EntidadeId == titulo.Id && r.Acao == "titulo.abatido").SingleAsync();
        trilha.Resumo.Should().Contain("Glosa da guia 1 abatida do recebível").And.Contain("50,00");
        trilha.UsuarioNome.Should().Be("Diego Faturamento");

        // As três leituras do a receber: Contas a receber (por origem), o Painel do faturamento e o Início.
        (await AReceberDoConvenioAsync(a)).Should().Be(250m);
        var painel = await new PainelDoFaturamentoSobreOMotor(a.Servico<IConsultasDoFaturamento>(), a.Servico<ILeiturasDoPainel>()).LerAsync(AbaDoPainel.Mes);
        painel.AReceberDeConvenio.Should().Be(250m);
        var inicio = await new PainelVivoSobreOMotor(a.Servico<ILeiturasDoPainel>(), a.Servico<IConsultasDoFaturamento>()).PorConvenioAsync();
        inicio.Total.Should().Be(250m);

        // A perda não abate de novo.
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeGuias>().DarComoPerdaAsync(primeira, "Sem documento para recorrer")).Sucesso.Should().BeTrue();
        (await TituloAsync(a, primeira)).ValorTotal.Should().Be(250m);
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Titulo_ja_recebido_abate_so_o_saldo_e_recurso_acatado_devolve_so_o_que_foi_abatido()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = new DateOnly(2026, 11, 12);
        var guia = await BaixadaAsync(c, "R-1", new DateOnly(2026, 11, 3), dia);
        var titulo = await TituloAsync(a, guia);
        a.Usuario.EntrarComoGestor();
        var conta = await a.ContaAsync("Banco Fictício");
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(titulo.Parcelas[0].Id, conta, dia, 120m))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoQuemSoFatura();

        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(guia, 100m, "Cobrança em duplicidade", dia)).Sucesso.Should().BeTrue();
        titulo = await TituloAsync(a, guia);
        (titulo.ValorTotal, titulo.Parcelas[0].ValorBaixado).Should().Be((120m, 120m), "o já recebido não se abate: só os 30 em aberto saíram");
        (await a.Banco().Set<Guia>().SingleAsync(g => g.Id == guia)).ValorAbatidoDoTitulo.Should().Be(30m);
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "titulo.abatido")).Resumo.Should().Contain("20,00 da glosa não foram abatidos");

        var servico = a.Servico<IServicoDeGuias>();
        (await servico.PrepararRecursoAsync(guia, "O atendimento foi um só")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().RegistrarEnvioDoRecursoAsync(guia, dia, "PROT-77")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().RegistrarRespostaDoRecursoAsync(guia, new RespostaDoRecurso(dia, ResultadoDoRecurso.Acatado, null))).Sucesso.Should().BeTrue();

        (await TituloAsync(a, guia)).ValorTotal.Should().Be(150m, "volta só o que a glosa tirou (30)");
        var g = await a.Banco().Set<Guia>().SingleAsync(x => x.Id == guia);
        (g.Situacao, g.ValorPago, g.ValorRecuperado, g.ValorDevolvidoAoTitulo).Should().Be((SituacaoDaGuia.Paga, 150m, 50m, 30m));
        (await a.Banco().Set<AjusteDeValorDoTitulo>().OrderBy(x => x.FeitoEm).ThenBy(x => x.Valor).Select(x => x.Valor).ToListAsync()).Should().BeEquivalentTo([-30m, 30m]);
    }

    [FatoComBanco]
    public async Task Competencia_fechada_nao_muda_o_ajuste_conta_no_mes_aberto_e_titulo_cancelado_nao_e_abatido()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var outubro = await BaixadaAsync(c, "R-1", new DateOnly(2026, 10, 10), new DateOnly(2026, 10, 20));
        var titulo = await TituloAsync(a, outubro);
        titulo.Competencia.Should().Be(new DateOnly(2026, 10, 1));
        var relatorios = a.Servico<IRelatoriosDoFinanceiro>();
        var receitaDeOutubro = (await relatorios.ResultadoDoMesAsync(2026, 10)).Receitas;
        var receitaDeNovembro = (await a.Servico<IRelatoriosDoFinanceiro>().ResultadoDoMesAsync(2026, 11)).Receitas;
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 10)).Sucesso.Should().BeTrue();

        // Retorno com data no mês fechado e o título também fechado: não há mês aberto para o ajuste. Nada é gravado.
        var fechado = await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(outubro, 100m, "Valor diferente da tabela", new DateOnly(2026, 10, 30));
        fechado.Motivo.Should().Be(MotivoDaFalha.PeriodoFechado);
        (await a.Banco().Set<Guia>().SingleAsync(g => g.Id == outubro)).Situacao.Should().Be(SituacaoDaGuia.Baixada);

        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(outubro, 100m, "Valor diferente da tabela", new DateOnly(2026, 11, 5))).Sucesso.Should().BeTrue();
        (await TituloAsync(a, outubro)).ValorTotal.Should().Be(100m, "o a receber é o real, mesmo com a competência fechada");
        (await a.Banco().Set<AjusteDeValorDoTitulo>().SingleAsync()).Competencia.Should().Be(new DateOnly(2026, 11, 1), "outubro está fechado: o ajuste conta no mês do retorno");
        (await a.Servico<IRelatoriosDoFinanceiro>().ResultadoDoMesAsync(2026, 10)).Receitas.Should().Be(receitaDeOutubro, "mês fechado não muda de resultado");
        (await a.Servico<IRelatoriosDoFinanceiro>().ResultadoDoMesAsync(2026, 11)).Receitas.Should().Be(receitaDeNovembro - 50m);

        // Título cancelado no financeiro: a glosa é registrada, mas não há o que abater; a trilha da guia diz isso.
        var novembro = await BaixadaAsync(c, "R-2", new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 12));
        var doMes = await TituloAsync(a, novembro);
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(doMes.Id, "Lançado em duplicidade (teste)")).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoQuemSoFatura();
        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(novembro, 120m, "Cobrança em duplicidade", new DateOnly(2026, 11, 12))).Sucesso.Should().BeTrue();
        (await TituloAsync(a, novembro)).ValorTotal.Should().Be(150m);
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync()).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "guia.glosa.sem-abatimento")).Resumo.Should().Contain("cancelado no financeiro");
    }

    [FatoComBanco]
    public async Task Recurso_em_parte_e_negado_pela_tela_com_trilha_abas_e_recuperado_no_ano()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = new DateOnly(2026, 11, 12);
        var emParte = await BaixadaAsync(c, "R-1", new DateOnly(2026, 11, 2), dia);
        var negada = await BaixadaAsync(c, "R-2", new DateOnly(2026, 11, 3), dia);
        var esperando = await BaixadaAsync(c, "R-3", new DateOnly(2026, 11, 4), dia);
        foreach (var g in new[] { emParte, negada, esperando })
        {
            (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(g, 100m, "Cobrança em duplicidade", dia)).Sucesso.Should().BeTrue();
        }

        (await TituloAsync(a, emParte)).ValorTotal.Should().Be(300m);
        GlosasSobreOMotor Tela() => new(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>());

        // Recusas junto do campo, sem gravar.
        (await Tela().PrepararRecursoAsync(emParte, " ")).Erro("Justificativa").Should().StartWith("Escreva a justificativa");
        (await Tela().RegistrarEnvioAsync(emParte, dia, "P")).Should().Match<ResultadoDaAcao>(r => !r.Ok && r.Erros.Count == 0 && r.Mensagem.StartsWith("Prepare o recurso", StringComparison.Ordinal));
        foreach (var g in new[] { emParte, negada, esperando })
        {
            (await Tela().PrepararRecursoAsync(g, "O atendimento foi um só")).Ok.Should().BeTrue();
            (await Tela().RegistrarEnvioAsync(g, null, "PROT")).Erro("Data").Should().NotBeNull();
            (await Tela().RegistrarEnvioAsync(g, dia, "PROT-" + g.ToString("N")[..6])).Ok.Should().BeTrue();
        }

        (await Tela().RegistrarRespostaAsync(emParte, dia, ResultadoDoRecurso.AcatadoEmParte, 60m)).Erro("Valor").Should().Contain("menos que a glosa");
        (await Tela().RegistrarRespostaAsync(emParte, dia, null, null)).Erro("Resultado").Should().NotBeNull();
        (await Tela().RegistrarRespostaAsync(emParte, dia, ResultadoDoRecurso.AcatadoEmParte, 20m)).Ok.Should().BeTrue();
        (await Tela().RegistrarRespostaAsync(emParte, dia, ResultadoDoRecurso.Negado, null)).Mensagem.Should().Be("A resposta deste recurso já foi registrada.", "o segundo clique é recusado");
        (await Tela().RegistrarRespostaAsync(negada, dia, ResultadoDoRecurso.Negado, null)).Ok.Should().BeTrue();

        (await TituloAsync(a, emParte)).ValorTotal.Should().Be(320m, "em parte: os 20 recuperados voltam; negado: nada volta");
        var guia = await a.Banco().Set<Guia>().SingleAsync(g => g.Id == emParte);
        (guia.Situacao, guia.GlosaEmAberto, guia.ValorPago).Should().Be((SituacaoDaGuia.EmRecurso, 30m, 120m));
        (await a.Banco().Set<RecursoDeGlosa>().CountAsync()).Should().Be(3);

        // A perda segura o recurso enviado sem resposta; a gestora decide as respondidas.
        a.Usuario.EntrarComoGestor();
        (await Tela().DarComoPerdaAsync(esperando, "Desistir")).Mensagem.Should().Contain("registre a resposta antes de dar a glosa como perda");
        (await Tela().DarComoPerdaAsync(negada, "Recurso negado pelo convênio")).Ok.Should().BeTrue();
        (await TituloAsync(a, emParte)).ValorTotal.Should().Be(320m, "a perda não mexe no a receber");

        var fila = await Tela().ListarAsync();
        (fila.ParaAgir, fila.AguardandoConvenio, fila.Respondidas, fila.Itens.Count).Should().Be((0, 1, 2, 3));
        fila.Resumo.Should().Match<ResumoDasGlosas>(r => r.RecuperadoNoAno == 20m && r.RespondidoNoAno == 100m && r.PercentualRecuperado == 20
            && r.EmRecurso == 30m + 50m && r.GuiasEmRecurso == 2 && r.PerdasNoAno == 50m && r.PedemAcao == 0);
        fila.Itens.Single(l => l.GuiaId == emParte).Should().Match<LinhaDeGlosa>(l => l.Respondida && l.EmRecurso && !l.ParaAgir && l.ValorRecuperado == 20m && l.GlosaEmAberto == 30m
            && l.ValorAbatidoDoTitulo == 50m && l.Recurso!.Resultado == ResultadoDoRecurso.AcatadoEmParte && l.PrazoDoRecurso == null);
        fila.Itens.Single(l => l.GuiaId == esperando).Should().Match<LinhaDeGlosa>(l => l.AguardandoConvenio && !l.PedeAcao && l.Recurso!.Protocolo!.StartsWith("PROT-"));

        var historico = (await Tela().DetalheAsync(emParte))!.Historico.Select(h => h.Frase).ToList();
        historico.Should().ContainInOrder(
            "Guia 1 glosada em R$ 50,00 (paga R$ 100,00); vai para recurso",
            "Recurso da glosa da guia 1 preparado: R$ 50,00 em disputa",
            "Recurso da guia 1 acatado em parte: R$ 20,00 recuperados; R$ 30,00 continuam em recurso até a decisão da gestora");
        historico.Should().Contain(f => f.StartsWith("Recurso da guia 1 registrado como enviado ao convênio em 12/11/2026, protocolo PROT-", StringComparison.Ordinal));
    }
}
