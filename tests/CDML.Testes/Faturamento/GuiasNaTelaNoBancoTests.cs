using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>A ligação da tela Guias (GuiasSobreOMotor) sobre o motor e o Postgres de verdade. Hoje: 12/11/2026.</summary>
public class GuiasNaTelaNoBancoTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private static GuiasSobreOMotor Tela(AmbienteComBanco a) => new(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>(), a.Servico<IConsultasDoFinanceiro>(),
        a.Servico<IServicoDeContrapartes>(), a.Servico<IServicoDeCadastrosDoFaturamento>(), a.Servico<IRelogio>());

    [FatoComBanco]
    public async Task Lista_dica_do_numero_baixa_com_mensagem_do_recebivel_e_ultima_guia_do_paciente()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Fictício Teste", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Fictícia Tela");
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "999981", await a.CategoriaAsync("1.03"),
            PrazoDeEnvioEmDias: 10, ExigeAutorizacao: ExigenciaDeAutorizacao.SoNosProcedimentos, ProcedimentosQueExigemAutorizacao: [Exame]))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Consulta, "Consulta em consultório", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Exame, "Hemograma", 11.37m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoQuemSoFatura();

        DadosDaGuia Dados(TipoDeGuia tipo, DateOnly dia, string codigo) => new(tipo, convenio, paciente, "Paciente Fictícia Tela", "0001234500", new DateOnly(2027, 6, 30), dia, Medica,
            null, null, [(codigo, null, 1)], null, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null);
        var tela = Tela(a);
        var g1 = (await tela.CriarAsync(Dados(TipoDeGuia.Consulta, new DateOnly(2026, 11, 2), Consulta))).Id!.Value;
        var g2 = (await Tela(a).CriarAsync(Dados(TipoDeGuia.Consulta, new DateOnly(2026, 11, 9), Consulta))).Id!.Value;
        var g3 = (await Tela(a).CriarAsync(Dados(TipoDeGuia.SpSadt, new DateOnly(2026, 11, 10), Exame))).Id!.Value;
        (await Tela(a).MarcarProntaAsync(g1)).Ok.Should().BeTrue();
        (await Tela(a).MarcarProntaAsync(g2)).Ok.Should().BeTrue();
        var semSenha = await Tela(a).MarcarProntaAsync(g3);
        semSenha.Ok.Should().BeFalse();
        semSenha.Mensagem.Should().StartWith("Falta resolver: o convênio exige autorização para 40304361");

        var lista = await Tela(a).ListarAsync(new FiltroDeGuias());
        lista.Itens.Select(i => i.Acao).Should().Equal(AcaoDaGuia.Baixar, AcaoDaGuia.Baixar, AcaoDaGuia.Resolver);
        lista.Itens[0].Should().Match<GuiaNaLista>(i => i.Prazo == TomDoPrazo.Perto && i.TextoDoPrazo == "vence hoje", "prazo 12/11: vence hoje, ainda não venceu; perto do prazo, o selo diz quantos dias faltam");
        lista.Itens[2].Pendencias.Should().HaveCount(2);
        lista.Itens[2].Linha.Valor.Should().Be(11.37m, "o rascunho vale o preço da tabela, mesmo antes de o motor gravar o preço");
        (await Tela(a).TotaisAsync(new FiltroDeGuias())).Single(x => x.Situacao == SituacaoDaGuia.Rascunho).Valor.Should().Be(11.37m);
        lista.ValorDoFiltro.Should().Be(120m + 120m + 11.37m);
        lista.TotalNaClinica.Should().Be(3);
        (await Tela(a).RascunhosComPendenciaAsync(new FiltroDeGuias())).Should().Be(1);
        var soComPendencia = await Tela(a).ListarAsync(new FiltroDeGuias(SoComPendencia: true));
        soComPendencia.Itens.Should().ContainSingle(i => i.Id == g3);
        soComPendencia.Should().Match<ListaDeGuiasNaTela>(l => l.Total == 1 && l.ValorDoFiltro == 11.37m && l.TotalNaClinica == 3);
        (await Tela(a).ListarAsync(new FiltroDeGuias(Tipo: TipoDeGuia.SpSadt))).Itens.Should().ContainSingle(i => i.Id == g3);

        var dicas = await Tela(a).ConferirNumerosAsync([new(g1, ""), new(g2, new string('9', 21)), new(g1, "P-1"), new(g2, "P-1")]);
        dicas.Should().Equal($"Informe o número que o portal da operadora gerou para a guia {lista.Itens[0].Linha.Numero}.",
            "O número do portal passa de 20 caracteres (limite do TISS): confira.", null, "Repetido na linha 3");

        var baixa = await Tela(a).BaixarAsync(new DateOnly(2026, 11, 12), [new(g1, " P-1 ")]);
        baixa.Ok.Should().BeTrue(baixa.Mensagem);
        baixa.Mensagem.Should().Be($"Guia {lista.Itens[0].Linha.Numero} registrada · + {Formato.Dinheiro(120m)} no recebível de Convênio Fictício Teste · mês 11/2026");
        (await Tela(a).ConferirNumerosAsync([new(g2, "P-1")])).Should().Equal($"Este número do portal já está na guia {lista.Itens[0].Linha.Numero} do mesmo convênio: confira o número.");
        var recusa = await Tela(a).BaixarAsync(new DateOnly(2026, 11, 12), [new(g2, "P-1")]);
        recusa.Ok.Should().BeFalse();
        recusa.Mensagem.Should().StartWith("Falha ao registrar. Nenhuma guia foi registrada.");

        var depois = await Tela(a).ListarAsync(new FiltroDeGuias(SituacaoDaGuia.Baixada));
        depois.Itens.Single().Should().Match<GuiaNaLista>(i => i.Acao == AcaoDaGuia.RegistrarPagamento && i.VenceEm == new DateOnly(2026, 12, 14));
        (await Tela(a).CorrigirNumeroAsync(g1, "P-2", "")).Erro("Motivo").Should().NotBeNull();
        (await Tela(a).CorrigirNumeroAsync(g1, "P-2", "digitado errado")).Ok.Should().BeTrue();
        (await Tela(a).RegistrarPagamentoAsync(g1, 120m, new DateOnly(2026, 11, 12))).Ok.Should().BeTrue();

        // A nova guia vem do cadastro: sem carteirinha, nada; com a carteirinha e o profissional cadastrados, os dois.
        (await Tela(a).PreencherAsync(paciente, null, null))!.Should().Match<PreenchimentoDaGuia>(p => p.ConvenioId == null && p.Carteirinha == null && p.Profissional == null);
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(new DadosDaCarteirinha(paciente, convenio, "0001234599", new DateOnly(2027, 12, 31)))).Sucesso.Should().BeTrue();
        var profissional = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Cadastro", "CRM", "654321", "RJ", "225125"))).Valor;
        (await Tela(a).ProfissionaisAsync()).Should().ContainSingle(p => p.ProfissionalId == profissional);
        var preenchida = await Tela(a).PreencherAsync(paciente, null, profissional);
        preenchida!.Should().Match<PreenchimentoDaGuia>(p => p.ConvenioId == convenio && p.Carteirinha == "0001234599" && p.ValidadeDaCarteirinha == new DateOnly(2027, 12, 31));
        preenchida!.Profissional!.Cbo.Should().Be("225125");
        (await Tela(a).ProcedimentosAsync(convenio)).Select(p => p.CodigoTuss).Should().BeEquivalentTo(Consulta, Exame);
        (await Tela(a).PacientesAsync("Fictícia Tela")).Should().ContainSingle(p => p.Id == paciente);
        (await Tela(a).CancelarAsync(g3, "aberta por engano")).Ok.Should().BeTrue();
    }
}
