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
        await CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.DefinirAsync(a, CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.SegASex, 8, 17); // v91: o horário da clínica é a oferta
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
    /// <summary>
    /// O RDO (dono, 26/11/2026) com as definições do Chefe: agendados sem os cancelados, ocupação pela grade, faturado dos
    /// realizados, recebido = entradas do balcão (atendimento e pacote) menos estornos, ticket = recebido ÷ realizados com valor.
    /// Os números batem com a tela "Entradas e saídas" do mesmo dia.
    /// </summary>
    [FatoComBanco]
    public async Task O_rdo_do_dia_e_do_mes_mostra_ocupacao_faturado_recebido_e_ticket_e_bate_com_as_entradas_e_saidas()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo RDO", "CRM", "654335", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        await CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.DefinirAsync(a, CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.SegASex, 8, 17); // v91: o horário da clínica é a oferta
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo RDO", null, new DateOnly(1979, 2, 3),
            RecepcaoNoBancoTests.Cpf("518237467"), SexoDoPaciente.Feminino, "(11) 90000-0007", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        // Marcados na terça: hoje (quinta) 9h atendido e pago, 10h falta, 11h cancelado, 15h atendido e saiu sem pagar.
        a.Relogio.Hoje = Hoje.AddDays(-2);
        async Task<Guid> Marcar(int hora) =>
            (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        var pago = await Marcar(9);
        var falta = await Marcar(10);
        var cancelado = await Marcar(11);
        var semPagar = await Marcar(15);
        a.Relogio.Hoje = Hoje;
        var atendimento = a.Servico<IServicoDoAtendimento>();
        foreach (var id in new[] { pago, semPagar })
        {
            (await atendimento.RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0007", null, null))).Sucesso.Should().BeTrue();
            (await atendimento.MarcarAtendidoAsync(id)).Sucesso.Should().BeTrue();
        }

        (await atendimento.RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente pediu")).Sucesso.Should().BeTrue();

        // O dinheiro: 200 em dinheiro + 150 no PIX do atendimento, um pacote de 900 em dinheiro e uma saída de 30.
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null,
            [new ParteInformada(FormaNoBalcao.Dinheiro, 200m), new ParteInformada(FormaNoBalcao.Pix, 150m)], true, Guid.NewGuid()))).Sucesso.Should().BeTrue();
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3", TipoDeAgendamento.Consulta, null, 3, 900m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)))).Sucesso.Should().BeTrue();
        var es = a.Servico<IServicoDasEntradasESaidas>();
        (await es.LancarSaidaAsync(new SaidaInformada(30m, FormaNoBalcao.Dinheiro, "Material de limpeza", (await es.CategoriasDeSaidaAsync())[0].Id))).Sucesso.Should().BeTrue();

        // E uma conta a receber de outubro, paga hoje pelo Contas a receber (fora do balcão, sem forma): o RDO soma toda entrada (Chefe, 26/11).
        var (_, parcelaAntiga) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta de outubro", null, await a.CategoriaAsync("1.01"),
            new DateOnly(2026, 10, 20), [new ParcelaInformada(120m, Hoje)]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcelaAntiga, banco, Hoje, 120m))).Sucesso.Should().BeTrue();

        var central = a.Servico<ICentralDeRelatorios>();
        var dia = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        dia.Titulo.Should().Be("RDO · Relatório diário de operações");
        object? N(string rotulo) => dia.Numeros.Single(n => n.Rotulo == rotulo).Valor;
        dia.Numeros.Select(n => n.Rotulo).Should().Equal("Atendimentos realizados", "Agendados", "Faltas", "Cancelamentos", "Encaixes", "Ocupação", "Faturado", "Recebido",
            "A receber", "Ticket médio", "Espera média");
        (N("Atendimentos realizados"), N("Agendados"), N("Faltas"), N("Cancelamentos"), N("Encaixes")).Should().Be((2, 3, 1, 1, 0));
        N("Ocupação").Should().Be(16.7m, "3 ocupados de 18 horários ofertados (8h às 17h, de 30 em 30 minutos)");
        (N("Faturado"), N("Recebido"), N("A receber"), N("Ticket médio")).Should().Be((700m, 1370m, 350m, 350m),
            "recebido = 350 do atendimento + 900 do pacote + 120 do Contas a receber; ticket = faturado 700 ÷ 2 realizados com valor (Chefe, 26/11); a saída não abate");

        TabelaDoRelatorio T(RelatorioPronto r, string titulo) => r.Tabelas.Single(t => t.Titulo == titulo);
        IReadOnlyList<object?> L(RelatorioPronto r, string titulo, string item) => T(r, titulo).Linhas.Single(l => (string)l[0]! == item);
        static object? V(object? celula) => celula is CelulaTipada t ? t.Valor : celula;
        dia.Tabelas.Select(t => t.Titulo).Should().Equal("Produção por tipo de atendimento", "Produção por grupo", "Recebimentos por forma", "Frequência e ocupação",
            "Movimento", "Próximos 7 dias", "Segmentação", "Origem do agendamento", "Desconto e estorno", "Produção por profissional", "Recebimentos × antecipações",
            "Saídas do balcão", "A receber do período");

        // Dia e Acumulado (do dia 1º até o dia): o movimento é todo de hoje, então o acumulado só muda na oferta da grade.
        L(dia, "Recebimentos por forma", "Dinheiro").Should().Equal("Dinheiro", 1100m, 1100m, 80.3m);
        L(dia, "Recebimentos por forma", "PIX").Should().Equal("PIX", 150m, 150m, 10.9m);
        L(dia, "Recebimentos por forma", "Outras formas (transferência, boleto, sem forma)").Skip(1).Should().Equal(120m, 120m, 8.8m);
        T(dia, "Recebimentos por forma").Total.Should().Equal("Total recebido", 1370m, 1370m, 100m);
        L(dia, "Produção por grupo", "Consulta").Should().Equal("Consulta", 700m, 700m, 100.0m);
        V(L(dia, "Frequência e ocupação", "Horários ofertados")[1]).Should().Be(18);
        V(L(dia, "Frequência e ocupação", "Ocupação")[1]).Should().Be(16.7m);
        V(L(dia, "Frequência e ocupação", "Receita por horário ofertado")[1]).Should().Be(38.89m, "700 ÷ 18");
        ((int)V(L(dia, "Frequência e ocupação", "Horários ofertados")[2])!).Should().BeGreaterThan(18, "o acumulado soma os dias úteis do mês até hoje");
        V(L(dia, "Movimento", "% cancelamento")[1]).Should().Be(25.0m);
        T(dia, "Próximos 7 dias").Linhas.Should().HaveCount(7);
        L(dia, "Segmentação", "Particular").Should().Equal("Particular", 2, 700m, 2, 700m);
        // Cada realizado é Primeira vez OU Retorno (Chefe, 26/11): a paciente nova veio às 9h (primeira vez) e às 15h (retorno).
        L(dia, "Segmentação", "Primeira vez").Should().Equal("Primeira vez", 1, 350m, 1, 350m);
        L(dia, "Segmentação", "Paciente que já veio").Should().Equal("Paciente que já veio", 1, 350m, 1, 350m);
        foreach (var coluna in new[] { 1, 2, 3, 4 })
        {
            var total = Convert.ToDecimal(T(dia, "Segmentação").Total![coluna], System.Globalization.CultureInfo.InvariantCulture);
            (Convert.ToDecimal(L(dia, "Segmentação", "Paciente que já veio")[coluna], System.Globalization.CultureInfo.InvariantCulture)
                + Convert.ToDecimal(L(dia, "Segmentação", "Primeira vez")[coluna], System.Globalization.CultureInfo.InvariantCulture))
                .Should().Be(total, "Retorno + Primeira vez = Total realizado, no Dia e no Acumulado");
        }

        V(L(dia, "Frequência e ocupação", "Ticket médio")[1]).Should().Be(350m, "o mesmo ticket no bloco de frequência");
        T(dia, "Produção por profissional").Total![4].Should().Be(350m, "e no total da produção por profissional");
        L(dia, "Origem do agendamento", "Recepção").Should().Equal("Recepção", 3, 700m, 3, 700m);
        L(dia, "Recebimentos × antecipações", "Recebido de atendimentos do próprio período").Skip(1).Should().Equal(350m, 350m, 25.5m);
        L(dia, "Recebimentos × antecipações", "Recebido de dias anteriores (atendimentos passados e contas a receber)").Skip(1).Should().Equal(120m, 120m, 8.8m);
        L(dia, "Recebimentos × antecipações", "Antecipado: pacotes vendidos").Skip(1).Should().Equal(900m, 900m, 65.7m);
        T(dia, "Produção por profissional").Linhas.Should().HaveCount(3, "a profissional, a venda de pacote e a entrada sem atendimento");

        // Todas as tabelas de produção leem o MESMO faturado (Chefe, 26/11): o total produzido do Dia e do Acumulado é igual em
        // especialidade, modalidade, profissional e segmentação, e é o Faturado do resumo.
        foreach (var r in new[] { dia })
        {
            var esperado = (decimal)r.Numeros.Single(n => n.Rotulo == "Faturado").Valor!;
            T(r, "Produção por tipo de atendimento").Total![1].Should().Be(esperado);
            T(r, "Produção por grupo").Total![1].Should().Be(esperado);
            T(r, "Produção por profissional").Total![2].Should().Be(esperado, "Dia: produzido");
            T(r, "Segmentação").Total![2].Should().Be(esperado, "Dia (valor)");
            T(r, "Produção por tipo de atendimento").Linhas.Sum(l => (decimal)l[1]!).Should().Be(esperado, "a soma das linhas fecha com o total");
            T(r, "Produção por grupo").Linhas.Where(l => l[1] is not null).Sum(l => (decimal)l[1]!).Should().Be(esperado);
            T(r, "Produção por profissional").Linhas.Sum(l => (decimal)l[2]!).Should().Be(esperado);
            var acc = (decimal)T(r, "Produção por tipo de atendimento").Total![2]!;
            new[] { (decimal)T(r, "Produção por grupo").Total![2]!, (decimal)T(r, "Produção por profissional").Total![6]!, (decimal)T(r, "Segmentação").Total![4]! }
                .Should().OnlyContain(x => x == acc, "o acumulado também é o mesmo");
        }
        T(dia, "Saídas do balcão").Linhas.Single().Should().Match<IReadOnlyList<object?>>(l => (string)l[1]! == "Material de limpeza" && (decimal)l[5]! == 30m);
        T(dia, "A receber do período").Linhas.Single()[4].Should().Be(350m, "quem saiu sem pagar");
        dia.Avisos.Should().Contain(x => x.StartsWith("Ticket médio:", StringComparison.Ordinal));
        FormatoDoRelatorio.Csv(dia).Should().Contain("Frequência e ocupação").And.Contain("Ocupação;16,70;");
        FormatoDoRelatorio.Celula(new CelulaTipada(16.7m, TipoDaColuna.Percentual), TipoDaColuna.Inteiro).Should().Be("16,7%");

        // A tela "Entradas e saídas" é só o balcão: 1370 − 120 do Contas a receber.
        (await es.DiaAsync(new FiltroDoDia(Hoje))).Entrou.Should().Be(1250m);

        // O mês: os mesmos números do dinheiro e a tabela por dia.
        var mes = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        mes.Numeros.Single(n => n.Rotulo == "Recebido").Valor.Should().Be(1370m);
        // RDO do mês (Chefe, 26/11): sem a coluna Dia; só o Mês (até hoje no mês corrente), com o %.
        mes.Avisos[0].Should().Be("Mês: 01/11/2026 a 12/11/2026.");
        T(mes, "Recebimentos por forma").Colunas.Select(c => c.Rotulo).Should().Equal("Forma", "Mês", "% do mês");
        L(mes, "Recebimentos por forma", "Dinheiro").Should().Equal("Dinheiro", 1100m, 80.3m);
        T(mes, "Segmentação").Colunas.Select(c => c.Rotulo).Should().Equal("Segmento", "Mês (qtd)", "Mês (valor)");
        T(mes, "Produção por profissional").Colunas.Select(c => c.Rotulo).Should().Equal("Profissional", "Mês: atendimentos", "Mês: produzido", "Mês: recebido", "Mês: ticket");
        T(mes, "Frequência e ocupação").Colunas.Select(c => c.Rotulo).Should().Equal("Item", "Mês");
        mes.Tabelas.SelectMany(t => t.Colunas).Should().NotContain(c => c.Rotulo.StartsWith("Acumulado", StringComparison.Ordinal));
        T(mes, "Próximos 7 dias").Colunas[0].Rotulo.Should().Be("Dia", "a data da linha fica");
        var outubro = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        outubro.Avisos[0].Should().Be("Mês: 01/10/2026 a 31/10/2026.", "mês passado: o mês inteiro");
        var porDia = T(mes, "Por dia");
        porDia.Linhas.Should().HaveCount(30);
        porDia.Linhas.Single(l => (DateOnly)l[0]! == Hoje).Should().Equal(Hoje, 2, 16.7m, 700m, 1370m);

        // A recepção não abre o RDO (é dinheiro).
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver]);
        var semAcesso = () => a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        await semAcesso.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    /// <summary>
    /// A frequência do RDO fecha (Chefe, 26/11/2026): ofertados = ocupados na grade + vagos; o encaixe fica à parte (agendados =
    /// ocupados na grade + encaixes e fora da grade); o cancelado libera o horário; a falta ocupa.
    /// </summary>
    [FatoComBanco]
    public async Task A_frequencia_do_rdo_fecha_ofertados_sao_ocupados_na_grade_mais_vagos_e_o_encaixe_fica_a_parte()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Frequência", "CRM", "654336", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
            PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda]);
        // Grade das 8h às 10h, de 30 em 30 minutos: 4 horários ofertados por dia útil.
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(10, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        await CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.DefinirAsync(a, CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.SegASex, 8, 10); // v91: o horário da clínica é a oferta
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Frequência", null, new DateOnly(1979, 2, 3),
            RecepcaoNoBancoTests.Cpf("518237468"), SexoDoPaciente.Feminino, "(11) 90000-0008", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        a.Relogio.Hoje = Hoje.AddDays(-2);
        async Task<Guid> Marcar(int hora, int minuto, bool encaixe = false)
        {
            var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, minuto), TipoDeAgendamento.Consulta, null, Encaixe: encaixe));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor!.AgendamentoId;
        }

        await Marcar(8, 0);
        await Marcar(8, 30);
        var falta = await Marcar(9, 0);
        var cancelado = await Marcar(9, 30);
        await Marcar(8, 0, encaixe: true);
        a.Relogio.Hoje = Hoje;
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente pediu")).Sucesso.Should().BeTrue();

        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        var freq = rdo.Tabelas.Single(t => t.Titulo == "Frequência e ocupação");
        int Dia(string item) => (int)((CelulaTipada)freq.Linhas.Single(l => (string)l[0]! == item)[1]!).Valor!;
        int Acc(string item) => (int)((CelulaTipada)freq.Linhas.Single(l => (string)l[0]! == item)[2]!).Valor!;
        (Dia("Horários ofertados"), Dia("Ocupados na grade"), Dia("Vagos"), Dia("Encaixes e fora da grade (à parte)")).Should().Be((4, 3, 1, 1),
            "8h, 8h30 e a falta das 9h ocupam a grade; o cancelado das 9h30 libera; o encaixe fica à parte");
        foreach (var f in new Func<string, int>[] { Dia, Acc })
        {
            f("Horários ofertados").Should().Be(f("Ocupados na grade") + f("Vagos"), "a conta fecha, no dia e no acumulado");
        }

        rdo.Numeros.Single(n => n.Rotulo == "Agendados").Valor.Should().Be(Dia("Ocupados na grade") + Dia("Encaixes e fora da grade (à parte)"));
        rdo.Numeros.Single(n => n.Rotulo == "Ocupação").Valor.Should().Be(100.0m, "4 agendados (com o encaixe) ÷ 4 ofertados");
        rdo.Avisos.Should().Contain(x => x.StartsWith("Frequência: Horários ofertados = Ocupados na grade + Vagos", StringComparison.Ordinal));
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
        await CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.DefinirAsync(a, CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.SegASex, 8, 17); // v91: o horário da clínica é a oferta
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
        var modalidade = r.Tabelas.Single(t => t.Titulo == "Por quem paga");
        modalidade.Linhas.Select(l => (l[0], l[1], l[2])).Should().BeEquivalentTo(new[]
        {
            ((object?)"Particular", (object?)2, (object?)700m), ("Convênio Previsão Exemplo", 1, 120m), ("Pacote", 1, 100m),
        });
        // v95: agrupa pelo tipo de atendimento do horário (sem tipo, o rótulo: "Consulta"); a especialidade não aparece.
        var porTipo = r.Tabelas.Single(t => t.Titulo == "Por tipo de atendimento").Linhas.Select(l => (string)l[0]!).ToList();
        porTipo.Should().Contain("Consulta").And.NotContain("Clínica geral");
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
