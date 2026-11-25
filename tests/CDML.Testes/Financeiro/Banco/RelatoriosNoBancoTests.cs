using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// A central de relatórios num PostgreSQL de verdade (dados fictícios): cada um dos seis relatórios roda sobre o mesmo dia
/// (um atendimento particular pago no balcão, R$ 350,00 em PIX, e uma falta) e cada perfil só abre os seus.
/// </summary>
public class RelatoriosNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Os_seis_relatorios_rodam_no_banco_com_os_mesmos_numeros_do_balcao_e_cada_perfil_ve_os_seus()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Relatório", "CRM", "654333", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Relatório", null, new DateOnly(1979, 2, 3),
            RecepcaoNoBancoTests.Cpf("518237464"), SexoDoPaciente.Feminino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        a.Relogio.Hoje = Hoje.AddDays(-2);
        var pago = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        var falta = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje.AddDays(-1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje;
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(pago, new ConferenciaDaChegada("(11) 90000-0004", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(pago)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null, [new ParteInformada(FormaNoBalcao.Pix, 350m)], true, Guid.NewGuid()))).Sucesso.Should().BeTrue();

        var central = a.Servico<ICentralDeRelatorios>();
        var opcoes = await central.OpcoesAsync();
        opcoes.Disponiveis.Should().BeEquivalentTo(Enum.GetValues<TipoDeRelatorio>(), "a gestora vê os seis");

        var inicio = new DateOnly(2026, 11, 1);
        foreach (var tipo in Enum.GetValues<TipoDeRelatorio>())
        {
            var r = await central.GerarAsync(new PedidoDeRelatorio(tipo, inicio, Hoje));
            r.Tipo.Should().Be(tipo);
            r.Titulo.Should().NotBeNullOrWhiteSpace();
            r.GeradoPor.Should().Be("Renata Gestora");
            (r.Numeros.Count + r.Tabelas.Count).Should().BeGreaterThan(0, $"o relatório {tipo} mostra algo, mesmo que seja zero");
            var csv = FormatoDoRelatorio.Csv(r);
            csv.Should().NotBeNullOrWhiteSpace($"o relatório {tipo} sai em CSV");
        }

        // O particular soma o mesmo dinheiro do balcão.
        var particular = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Particular, inicio, Hoje));
        particular.Numeros.Select(n => n.Valor).OfType<decimal>().Should().Contain(350m);
        particular.Tabelas.Should().Contain(t => t.Titulo == "Pacotes no período");
        particular.Avisos.Should().NotContain(a => a.Contains("chegarem à main", StringComparison.Ordinal), "os pacotes já estão na main");
        // G23: a Produção separa o recebido dos atendimentos do que entrou na clínica, e esse é o mesmo número do Início.
        var producao = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Producao, inicio, Hoje));
        producao.Numeros.Single(n => n.Rotulo == "Recebido dos atendimentos").Valor.Should().Be(350m);
        var painel = await a.Servico<CDML.Aplicacao.Financeiro.IConsultasDoFinanceiro>().ObterPainelAsync();
        producao.Numeros.Single(n => n.Rotulo == "Entrou na clínica").Valor.Should().Be(painel.EntradasNoMes, "uma regra só para a tela e o relatório");
        (await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Producao, inicio, Hoje, prof))).Numeros.Should().NotContain(n => n.Rotulo == "Entrou na clínica",
            "filtrado por profissional, o total da clínica não se aplica");
        var atendimentos = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Atendimentos, inicio, Hoje, prof));
        string.Join("|", atendimentos.Numeros.Select(n => $"{n.Rotulo}={n.Valor}")).Should().Contain("1", "um atendido e uma falta no período");

        // A recepção não abre o financeiro.
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver]);
        (await a.Servico<ICentralDeRelatorios>().OpcoesAsync()).Disponiveis.Should().NotContain(TipoDeRelatorio.Financeiro);
        var financeiro = () => a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Financeiro, inicio, Hoje));
        await financeiro.Should().ThrowAsync<UnauthorizedAccessException>();
    }
    [FatoComBanco]
    public async Task Receita_prevista_da_agenda_separa_o_ja_pago_e_o_pacote_do_a_receber_com_o_preco_do_particular_e_do_convenio()
    {
        // Dono, 25/11/2026 (leitura do Chefe): os horários marcados × o preço; pago ao marcar e pacote contam como já pagos.
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Previsão", "CRM", "654334", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(
            new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Previsão Exemplo", TipoDeContraparte.Convenio), "123457", await a.CategoriaAsync("1.03")))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, "10101012", "Consulta em consultório", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        Guid Paciente(string nome, string cpf) => a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1980, 5, 6),
            RecepcaoNoBancoTests.Cpf(cpf), SexoDoPaciente.Feminino, "(11) 90000-0005", null, null, null, false, false, false, null, null, null, null, null, null)).GetAwaiter().GetResult().Valor;
        var ana = Paciente("Paciente Exemplo Previsão A", "518237465");
        var bia = Paciente("Paciente Exemplo Previsão B", "518237466");
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 10", TipoDeAgendamento.Consulta, null, 10, 1000m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(bia, catalogo))).Sucesso.Should().BeTrue();

        async Task<Guid> Marcar(Guid paciente, DateOnly dia, int hora, Guid? conv = null) =>
            (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, conv))).Valor!.AgendamentoId;
        var sexta = Hoje.AddDays(1);
        var segunda = Hoje.AddDays(4);
        await Marcar(ana, sexta, 9);                     // particular, a receber: 350
        var pagoAoMarcar = await Marcar(ana, sexta, 10); // particular, pago ao marcar: 350
        await Marcar(bia, segunda, 9);                   // pacote: 1000 ÷ 10 = 100, já pago
        await Marcar(ana, segunda, 10, convenio);        // convênio: 120 da tabela do convênio
        var cancelado = await Marcar(ana, segunda, 11);  // cancelado: fora
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente pediu")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pagoAoMarcar, null, 0m, null, [new ParteInformada(FormaNoBalcao.Pix, 350m)], true, Guid.NewGuid())))
            .Sucesso.Should().BeTrue();

        var central = a.Servico<ICentralDeRelatorios>();
        var r = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, Hoje, Hoje.AddDays(6)));
        r.Titulo.Should().Be("Receita prevista da agenda");
        Numero(r, "Receita prevista").Should().Be(920m, "350 + 350 + 100 + 120");
        Numero(r, "Já pago").Should().Be(450m, "350 pago ao marcar + 100 do pacote");
        Numero(r, "A receber").Should().Be(470m);
        var modalidade = r.Tabelas.Single(t => t.Titulo == "Por modalidade");
        modalidade.Linhas.Select(l => (l[0], l[1], l[2])).Should().BeEquivalentTo(new[]
        {
            ((object?)"Particular", (object?)2, (object?)700m), ("Convênio Previsão Exemplo", 1, 120m), ("Pacote", 1, 100m),
        });
        r.Tabelas.Single(t => t.Titulo == "Por especialidade").Linhas.Should().ContainSingle().Which[0].Should().Be("Clínica geral");
        FormatoDoRelatorio.Csv(r).Should().Contain("Receita prevista");

        // O filtro de pagamento vale aqui: só o convênio.
        var soConvenio = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, Hoje, Hoje.AddDays(6), Pagamento: PagamentoDoRelatorio.Convenio));
        Numero(soConvenio, "Receita prevista").Should().Be(120m);
        soConvenio.Filtros.Should().Contain("Convênio");

        // Sem preço: conta no horário, fica fora do valor, com aviso.
        a.Relogio.Hoje = Hoje;
        var semPreco = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(ana, prof, segunda, new TimeOnly(14, 0), TipoDeAgendamento.Exame, null))).Valor!.AgendamentoId;
        semPreco.Should().NotBeEmpty();
        var comAviso = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, Hoje, Hoje.AddDays(6)));
        Numero(comAviso, "Receita prevista").Should().Be(920m);
        comAviso.Avisos.Should().Contain(x => x.StartsWith("1 horário sem preço", StringComparison.Ordinal));
    }

    private static decimal? Numero(RelatorioPronto r, string rotulo) => r.Numeros.Single(n => n.Rotulo == rotulo).Valor as decimal?;
}
