using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// As ligações de Convênios e preços e do Painel do faturamento sobre o núcleo DE VERDADE, num PostgreSQL de verdade
/// (CDML_TESTES_POSTGRES): o que a tela manda chega ao serviço, e o que o painel mostra bate com Contas a receber.
/// </summary>
public sealed class FaturamentoSobreOMotorTests
{
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private static ConveniosSobreOMotor Convenios(AmbienteComBanco a) =>
        new(a.Servico<IServicoDeConvenios>(), a.Servico<IConsultasDoFaturamento>(), a.Servico<IServicoDeContrapartes>(), a.Servico<IServicoDeCadastrosFinanceiros>());

    private static PainelDoFaturamentoSobreOMotor Painel(AmbienteComBanco a) => new(a.Servico<IConsultasDoFaturamento>(), a.Servico<ILeiturasDoPainel>());

    [FatoComBanco]
    public async Task Convenio_criado_pela_tela_recebe_preco_retroativo_e_encerrar_e_definitivo()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Beta Exemplo", TipoDeContraparte.Convenio);
        var tela = Convenios(a);

        (await tela.CadastrosSemFaturamentoAsync()).Should().ContainSingle(c => c.Id == contraparte);
        var categoria = (await tela.CategoriasDeReceitaAsync())[0].Id;
        var errado = await tela.SalvarAsync(null, new DadosDoConvenioDeFaturamento(contraparte, "12", categoria));
        errado.Erro("RegistroAns").Should().Contain("6 números", "o erro do serviço volta no campo do formulário");

        (await tela.SalvarAsync(null, new DadosDoConvenioDeFaturamento(contraparte, "654321", categoria, PrazoDeEnvioEmDias: 45))).Ok.Should().BeTrue();
        var convenio = (await tela.ListarAsync()).Should().ContainSingle().Subject;
        convenio.PrazoDeEnvioEmDias.Should().Be(45);
        (await tela.CadastrosSemFaturamentoAsync()).Should().BeEmpty();

        (await tela.NovoPrecoAsync(new NovoPreco(convenio.ConvenioId, "10101012", "Consulta em consultório", 100m, new DateOnly(2026, 1, 1)))).Ok.Should().BeTrue();
        var retroativo = await tela.NovoPrecoAsync(new NovoPreco(convenio.ConvenioId, "10101012", "Consulta em consultório", 120m, new DateOnly(2026, 10, 1)));
        retroativo.Ok.Should().BeTrue(retroativo.Mensagem);
        var tabela = (await tela.ObterAsync(convenio.ConvenioId))!.Tabela.Where(t => t.CodigoTuss == "10101012").OrderBy(t => t.VigenteDe).ToList();
        tabela.Select(t => (t.Valor, t.VigenteAte)).Should().Equal((100m, (DateOnly?)new DateOnly(2026, 9, 30)), (120m, (DateOnly?)null));
        (await tela.NovoPrecoAsync(new NovoPreco(convenio.ConvenioId, "10101012", "Consulta em consultório", 130m, new DateOnly(2026, 9, 1)))).Erro("VigenteDe")
            .Should().Contain("Já existe preço para este procedimento desde 01/10/2026");

        (await tela.EncerrarAsync(convenio.ConvenioId, a.Relogio.Hoje)).Ok.Should().BeTrue();
        var reativar = await tela.ReativarAsync(convenio.ConvenioId);
        reativar.Ok.Should().BeFalse();
        reativar.Erro("Situacao").Should().Contain("Convênio encerrado não volta");
    }

    [FatoComBanco]
    public async Task Painel_mostra_o_ciclo_os_rascunhos_com_pendencia_e_o_a_receber_igual_ao_de_contas_a_receber()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Gama Exemplo", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Fictícia do Painel");
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "222333", await a.CategoriaAsync("1.03"),
            PrazoDeEnvioEmDias: 5, ExigeAutorizacao: ExigenciaDeAutorizacao.SoNosProcedimentos, ProcedimentosQueExigemAutorizacao: ["40304361"]))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, "10101012", "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, "40304361", "Exame fictício", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoFaturamento();

        DadosDaGuia Guia(TipoDeGuia tipo, DateOnly quando, string codigo) => new(tipo, convenio, paciente, "Paciente Fictícia do Painel", "0009998800", new DateOnly(2027, 6, 30), quando, Medica,
            null, null, [(codigo, (string?)null, 1)], null, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null, null);

        var guias = a.Servico<IServicoDeGuias>();
        var baixada = (await guias.CriarAsync(Guia(TipoDeGuia.Consulta, new DateOnly(2026, 11, 3), "10101012"))).Valor;
        var pronta = (await a.Servico<IServicoDeGuias>().CriarAsync(Guia(TipoDeGuia.Consulta, new DateOnly(2026, 11, 4), "10101012"))).Valor;
        var comPendencia = (await a.Servico<IServicoDeGuias>().CriarAsync(Guia(TipoDeGuia.SpSadt, new DateOnly(2026, 11, 2), "40304361"))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(baixada)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(pronta)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(a.Relogio.Hoje, [new BaixaDeGuia(baixada, "P-9001")]))).Sucesso.Should().BeTrue();

        var p = await Painel(a).LerAsync();

        p.Da(SituacaoDaGuia.Pronta).Should().Match<TotalPorSituacaoDaGuia>(t => t.Quantidade == 1 && t.Valor == 150m);
        p.Da(SituacaoDaGuia.Baixada)!.Quantidade.Should().Be(1);
        p.Da(SituacaoDaGuia.Rascunho)!.Quantidade.Should().Be(1);
        p.PorConvenio.Should().ContainSingle().Which.Should().Match<GuiasDoConvenio>(g => g.Nome == "Convênio Gama Exemplo" && g.Guias == 3);
        var hoje = p.Hoje.Should().ContainSingle().Subject;
        hoje.GuiaId.Should().Be(comPendencia);
        hoje.PrimeiraPendencia.Should().Contain("exige autorização para 40304361", "a pendência é o texto do serviço");
        p.ComPendencia.Guias.Should().Be(1);
        p.PrazoVencido.Guias.Should().Be(2, "o rascunho de 02/11 e a pronta de 04/11 passaram do prazo de 5 dias; a baixada não conta");

        var contasAReceber = (await a.Servico<ILeiturasDoPainel>().AReceberPorOrigemAsync()).Fatias.Where(f => f.Origem == OrigemDoRecebivel.Convenio).Sum(f => f.Valor);
        p.AReceberDeConvenio.Should().Be(contasAReceber).And.Be(150m, "a guia baixada virou o recebível do convênio");
        p.ConveniosComAReceber.Should().Be(1);
    }
}
