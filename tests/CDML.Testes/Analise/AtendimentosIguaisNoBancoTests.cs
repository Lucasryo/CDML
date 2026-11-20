using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// D070 (dossiê, v38): Indicadores "Atendidos 70, faltas 6,7%" × Relatórios "Atendidos 77, faltas 6,1%" no mesmo período. A
/// causa: os Indicadores contam só o particular e os Relatórios, particular e convênio. A regra agora mora num lugar só
/// (RegraDosAtendimentos): com o mesmo recorte, os dois dão os mesmos números; sem recorte, o relatório diz quantos são
/// particulares. Num PostgreSQL de verdade, com dados fictícios; hoje é 12/11/2026.
/// </summary>
public class AtendimentosIguaisNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Dia = new(2026, 11, 3);

    private static DadosDoPaciente Paciente(string nome, string telefone) =>
        new(nome, null, new DateOnly(1985, 6, 20), null, SexoDoPaciente.NaoInformado, telefone, null, null, null, false, false, false, null, null, null, null, null, null);

    [FatoComBanco]
    public async Task Indicadores_e_relatorio_contam_atendidos_e_faltas_pela_mesma_regra()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Fictício D070", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "654321", await a.CategoriaAsync("1.03")))).Valor;
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo D070", "CRM", "111333", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
            PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda]);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var pacientes = a.Servico<IServicoDePacientes>();
        var ana = (await pacientes.CadastrarAsync(Paciente("Ana Exemplo D070", "(11) 98765-0701"))).Valor;
        var bruno = (await pacientes.CadastrarAsync(Paciente("Bruno Exemplo D070", "(11) 98765-0702"))).Valor;
        var clara = (await pacientes.CadastrarAsync(Paciente("Clara Exemplo D070", "(11) 98765-0703"))).Valor;
        (await pacientes.IncluirCarteirinhaAsync(ana, convenio, "D070-0001", new DateOnly(2027, 12, 31))).Sucesso.Should().BeTrue();

        // 03/11: Ana atendida pelo convênio, Clara atendida no particular, Bruno faltou no particular, e um horário cancelado.
        a.Relogio.Hoje = Dia.AddDays(-1);
        var pelo = (await agenda.MarcarAsync(new DadosDoAgendamento(ana, prof, Dia, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, convenio))).Valor!.AgendamentoId;
        var particular = (await agenda.MarcarAsync(new DadosDoAgendamento(clara, prof, Dia, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        var falta = (await agenda.MarcarAsync(new DadosDoAgendamento(bruno, prof, Dia, new TimeOnly(11, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Dia;
        var atendimento = a.Servico<IServicoDoAtendimento>();
        foreach (var id in new[] { pelo, particular })
        {
            (await atendimento.RegistrarChegadaAsync(id, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
            var r = await atendimento.MarcarAtendidoAsync(id);
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        a.Relogio.Hoje = Dia.AddDays(1);   // a falta se registra depois do horário
        var faltou = await atendimento.RegistrarFaltaAsync(falta);
        faltou.Sucesso.Should().BeTrue(faltou.Mensagem);
        a.Relogio.Hoje = Hoje;

        var inicio = new DateOnly(2026, 11, 1);
        var indicadores = await a.Servico<ILeiturasDoParticular>().IndicadoresAsync(inicio, Hoje);
        var central = a.Servico<ICentralDeRelatorios>();
        var soParticular = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Atendimentos, inicio, Hoje, Pagamento: PagamentoDoRelatorio.Particular));
        object? Numero(RelatorioPronto r, string rotulo) => r.Numeros.Single(n => n.Rotulo == rotulo).Valor;

        // Mesmo recorte, mesmos números: atendidos, faltas e a taxa (faltas ÷ atendidos mais faltas).
        indicadores.Atendimentos.Should().Be(1);
        indicadores.Faltas.Should().Be(1);
        Numero(soParticular, "Atendidos").Should().Be(indicadores.Atendimentos);
        Numero(soParticular, "Faltas").Should().Be(indicadores.Faltas);
        soParticular.Numeros.Single(n => n.Rotulo == "Faltas").Apoio.Should().StartWith($"{indicadores.TaxaDeFaltas!.Value.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}%");
        var linhaDoProfissional = soParticular.Tabelas[0].Linhas.Single(l => (string?)l[0] == "Dra. Exemplo D070");
        indicadores.PorProfissional.Single().Atendimentos.Should().Be(Convert.ToInt32(linhaDoProfissional[2], System.Globalization.CultureInfo.InvariantCulture));

        // Sem recorte, o relatório conta o convênio também e diz quantos são particulares (o número dos Indicadores).
        var todos = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Atendimentos, inicio, Hoje));
        Numero(todos, "Atendidos").Should().Be(2);
        todos.Numeros.Single(n => n.Rotulo == "Atendidos").Apoio.Should().Contain("1 particulares, 1 de convênio");
    }
}
