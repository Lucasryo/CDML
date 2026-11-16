using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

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
        tabela[0].Should().Match<LinhaDaTabela>(t => t.IncluidoPor == "Renata Gestora" && t.IncluidoEm != null && t.EncerradoPor == "Renata Gestora" && t.EncerradoEm != null,
            "o histórico da tela mostra quem incluiu e quem encerrou, e quando");
        tabela[1].EncerradoPor.Should().BeNull();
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
        a.Usuario.EntrarComoQuemSoFatura();

        DadosDaGuia Guia(TipoDeGuia tipo, DateOnly quando, string codigo) => new(tipo, convenio, paciente, "Paciente Fictícia do Painel", "0009998800", new DateOnly(2027, 6, 30), quando, Medica,
            null, null, [(codigo, (string?)null, 1)], null, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null, null);

        var guias = a.Servico<IServicoDeGuias>();
        var baixada = (await guias.CriarAsync(Guia(TipoDeGuia.Consulta, new DateOnly(2026, 11, 3), "10101012"))).Valor;
        var pronta = (await a.Servico<IServicoDeGuias>().CriarAsync(Guia(TipoDeGuia.Consulta, new DateOnly(2026, 11, 4), "10101012"))).Valor;
        var comPendencia = (await a.Servico<IServicoDeGuias>().CriarAsync(Guia(TipoDeGuia.SpSadt, new DateOnly(2026, 11, 2), "40304361"))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(baixada)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(pronta)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(a.Relogio.Hoje, [new BaixaDeGuia(baixada, "P-9001")]))).Sucesso.Should().BeTrue();

        var deOutubro = (await a.Servico<IServicoDeGuias>().CriarAsync(Guia(TipoDeGuia.Consulta, new DateOnly(2026, 10, 20), "10101012"))).Valor;

        var p = await Painel(a).LerAsync(AbaDoPainel.Mes);

        (p.Inicio, p.Fim).Should().Be((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), "as datas da aba vêm de ILeiturasDoPainel.IntervaloDe");
        p.Da(SituacaoDaGuia.Pronta).Should().Match<TotalPorSituacaoDaGuia>(t => t.Quantidade == 1 && t.Valor == 150m);
        p.Da(SituacaoDaGuia.Baixada)!.Quantidade.Should().Be(1);
        p.Da(SituacaoDaGuia.Rascunho).Should().Match<TotalPorSituacaoDaGuia>(t => t.Quantidade == 1 && t.Valor == 80m, "o rascunho já tem valor; o de outubro fica fora do mês");
        p.PorConvenio.Should().ContainSingle().Which.Should().Match<GuiasDoConvenio>(g => g.Nome == "Convênio Gama Exemplo" && g.Guias == 3);
        p.BaixadasNoPeriodo.Should().Be(new QuantasGuias(1, 150m), "baixada hoje, pela data da baixa");
        var hoje = p.Hoje.Should().ContainSingle().Subject;
        hoje.GuiaId.Should().Be(comPendencia);
        hoje.Valor.Should().Be(80m);
        var detalhe = (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(comPendencia))!;
        hoje.Pendencias.Should().Be(detalhe.Pendencias.Count, "a contagem vem da lista (LinhaDaGuia.QuantidadeDePendencias), com as regras da conferência");
        hoje.PrimeiraPendencia.Should().Contain("exige autorização para 40304361", "a pendência é o texto do serviço");
        p.ComPendencia.Should().Match<ChipDoFaturamento>(c => c.Guias == 1 && c.Valor == 80m, "contado no servidor com FiltroDeGuias.SoComPendencia");
        p.PrazoVencido.Guias.Should().Be(3, "os rascunhos de 20/10 e 02/11 e a pronta de 04/11 passaram do prazo de 5 dias; a baixada não conta");
        p.NenhumaGuia.Should().BeFalse();

        var trinta = await Painel(a).LerAsync(AbaDoPainel.Trinta);
        (trinta.Inicio, trinta.Fim).Should().Be((new DateOnly(2026, 10, 14), new DateOnly(2026, 11, 12)), "30 dias no faturamento olham para trás, terminando hoje");
        trinta.Da(SituacaoDaGuia.Rascunho)!.Quantidade.Should().Be(2, "o rascunho de outubro entra nos 30 dias");
        trinta.PorConvenio.Single().Guias.Should().Be(4);

        var doDia = await Painel(a).LerAsync(AbaDoPainel.Hoje);
        doDia.SemGuiaNoPeriodo.Should().BeTrue("nenhum atendimento hoje");
        doDia.NenhumaGuia.Should().BeFalse("há guias em outros períodos: não é o estado vazio");
        doDia.BaixadasNoPeriodo.Guias.Should().Be(1);
        doDia.ComPendencia.Guias.Should().Be(1, "o que pede ação não depende da aba");
        deOutubro.Should().NotBeEmpty();

        var contasAReceber = (await a.Servico<ILeiturasDoPainel>().AReceberPorOrigemAsync()).Fatias.Where(f => f.Origem == OrigemDoRecebivel.Convenio).Sum(f => f.Valor);
        p.AReceberDeConvenio.Should().Be(contasAReceber).And.Be(150m, "a guia baixada virou o recebível do convênio");
        p.ConveniosComAReceber.Should().Be(1);

        // O Início ("A receber por convênio") junta as duas leituras: o valor do financeiro, as guias baixadas e o prazo do faturamento.
        var cadastro = (await a.Servico<IConsultasDoFaturamento>().ListarConveniosAsync()).Single();
        var inicio = await new PainelVivoSobreOMotor(a.Servico<ILeiturasDoPainel>(), a.Servico<IConsultasDoFaturamento>()).PorConvenioAsync();
        var linha = inicio.Convenios.Should().ContainSingle().Subject;
        linha.Should().Match<ConvenioAReceber>(c => c.ConvenioId == cadastro.ContraparteId && c.Nome == cadastro.Nome && c.AReceber == 150m && c.Titulos == 1,
            "o a receber do convênio é o mesmo de Contas a receber");
        linha.Guias.Should().Be(p.Da(SituacaoDaGuia.Baixada)!.Quantidade).And.Be(1, "só a guia baixada que ainda espera o pagamento conta; rascunho e pronta não viraram recebível");
        linha.CombinadoEmDias.Should().Be(cadastro.PrazoDePagamentoEmDias, "o combinado é o prazo de pagamento do cadastro do convênio");
        (inicio.Total, inicio.Guias).Should().Be((150m, 1));
    }

    [FatoComBanco]
    public async Task Profissionais_pela_tela_recusas_do_servico_voltam_no_campo_do_formulario()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var tela = new ProfissionaisSobreOMotor(a.Servico<IServicoDeCadastrosDoFaturamento>());
        DadosDoProfissional Dados(string conselho = "CRM", string numero = "000777", string uf = "SP", string cbo = "225125") =>
            new("Dra. Exemplo do Cadastro", conselho, numero, uf, cbo, "Clínica geral");

        (await tela.SalvarAsync(null, Dados(conselho: "XYZ"))).Erro("Conselho").Should().Contain("Conselho fora da tabela do TISS");
        (await tela.SalvarAsync(null, Dados(cbo: "2251"))).Erro("Cbo").Should().Be("O CBO tem 6 números.");
        (await tela.SalvarAsync(null, Dados(uf: "XX"))).Erro("UfDoConselho").Should().Contain("UF do conselho inválida");
        var criado = await tela.SalvarAsync(null, Dados());
        criado.Ok.Should().BeTrue(criado.Mensagem);
        (await tela.SalvarAsync(null, Dados() with { Nome = "Outro Nome Exemplo" })).Erro("NumeroNoConselho").Should().Contain("Já existe profissional com CRM 000777/SP");

        var item = (await tela.ListarAsync(false)).Should().ContainSingle().Subject;
        (await tela.SalvarAsync(item.ProfissionalId, Dados() with { Especialidade = "Geriatria" })).Erro("Especialidade").Should()
            .Contain("não está no cadastro de especialidades", "a especialidade se escolhe do cadastro; a recusa vai para o campo");
        (await tela.SalvarAsync(item.ProfissionalId, Dados() with { Especialidade = "Pediatria" })).Ok.Should().BeTrue();
        (await tela.DefinirAtivoAsync(item.ProfissionalId, false)).Ok.Should().BeTrue();
        (await tela.ListarAsync(false)).Should().BeEmpty();
        (await tela.ListarAsync(true)).Should().ContainSingle(p => !p.Ativo && p.Especialidade == "Pediatria");
    }

    [FatoComBanco]
    public async Task Carteirinhas_pela_tela_uma_ativa_por_convenio_e_a_vencida_marcada()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var paciente = await a.ContraparteAsync("Paciente Fictício das Carteirinhas");
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        var contraparte = await a.ContraparteAsync("Convênio Delta Exemplo", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "444555", await a.CategoriaAsync("1.03")))).Valor;
        var tela = new CarteirinhasSobreOMotor(a.Servico<IServicoDeCadastrosDoFaturamento>(), a.Servico<IConsultasDoFaturamento>());

        var cadastros = new CadastrosSobreOMotor(a.Servico<IServicoDeCadastrosFinanceiros>(), a.Servico<IServicoDeContrapartes>(), a.Relogio, new ServiceCollection().BuildServiceProvider());
        var fichas = await cadastros.ContrapartesAsync(string.Empty);
        fichas.Single(c => c.Id == paciente).Paciente.Should().BeTrue("a ficha do paciente mostra as carteirinhas");
        fichas.Single(c => c.Id == fornecedor).Paciente.Should().BeFalse();

        (await tela.ConveniosAsync()).Should().ContainSingle(c => c.Id == convenio && c.Rotulo == "Convênio Delta Exemplo");
        (await tela.IncluirAsync(new DadosDaCarteirinha(paciente, convenio, " ", null))).Erro("Numero").Should().Be("Informe o número da carteirinha.");
        (await tela.IncluirAsync(new DadosDaCarteirinha(fornecedor, convenio, "0001", null))).Erro("PacienteId").Should().Contain("não está cadastrado como paciente");

        (await tela.IncluirAsync(new DadosDaCarteirinha(paciente, convenio, "0009911111", new DateOnly(2026, 10, 31)))).Mensagem.Should().Be("Carteirinha incluída.");
        (await tela.IncluirAsync(new DadosDaCarteirinha(paciente, convenio, "0009911111", null))).Erro("Numero").Should().Contain("já está no cadastro");
        var segunda = await tela.IncluirAsync(new DadosDaCarteirinha(paciente, convenio, "0009922222", new DateOnly(2027, 10, 31)));
        segunda.Mensagem.Should().Be("Carteirinha incluída. A anterior deste convênio foi desativada.");

        var lista = await tela.ListarAsync(paciente);
        lista.Select(c => (c.Numero, c.Ativa, c.Vencida)).Should().BeEquivalentTo([("0009922222", true, false), ("0009911111", false, true)]);

        var antiga = lista.Single(c => c.Numero == "0009911111").CarteirinhaId;
        (await tela.DefinirAtivaAsync(paciente, antiga, true)).Mensagem.Should().Be("Carteirinha reativada. A outra deste convênio foi desativada.");
        (await tela.ListarAsync(paciente)).Single(c => c.Ativa).Numero.Should().Be("0009911111");

        (await tela.AlterarAsync(antiga, "0009911111", new DateOnly(2027, 12, 31))).Ok.Should().BeTrue();
        (await tela.ListarAsync(paciente)).Single(c => c.CarteirinhaId == antiga).Vencida.Should().BeFalse();
    }
}
