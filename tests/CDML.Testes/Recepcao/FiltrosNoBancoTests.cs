using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Os filtros nas consultas sobre um PostgreSQL de verdade (dados fictícios): a grade do dia esconde colunas e horários e diz
/// quantos, a "primeira vez" olha o histórico, a fila conta com e sem filtro, a lista de pacientes filtra no banco (convênio,
/// faltas, consentimento, celular, cadastro incompleto, último atendimento) e as ligações leem um período. Hoje é 12/11/2026.
/// </summary>
public class FiltrosNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Antes = new(2026, 11, 3);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.RegistrarLigacao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Cardio, Guid Psico, Guid Ana, Guid Bruno, Guid Clara);

    private static DadosDoPaciente Paciente(string nome, string? telefone, bool consenteWhatsApp) =>
        new(nome, null, new DateOnly(1985, 6, 20), null, SexoDoPaciente.NaoInformado, telefone, null, null, null, consenteWhatsApp, false, false,
            consenteWhatsApp ? "ficha assinada na recepção" : null, null, null, null, null, null);

    /// <summary>
    /// Dois profissionais (cardiologia e psicologia) e três pacientes: Ana (celular, consente WhatsApp, carteirinha do convênio,
    /// atendida em 03/11), Bruno (só fixo, sem consentimento, faltou em 03/11) e Clara (pré-cadastro). Hoje: Ana às 14h com a
    /// cardiologista pelo convênio, Bruno às 15h com a psicóloga e Clara às 15h com a cardiologista, particulares.
    /// </summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Fictício Filtro", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "654321", await a.CategoriaAsync("1.03")))).Valor;
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        await a.EspecialidadesDoCatalogoAsync();
        var cardio = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Filtro", "CRM", "111222", "SP", "225125", "Clínica geral"));
        var psico = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Psic. Exemplo Filtro", "CRP", "333444", "SP", "251510", "Psicologia infantil"));
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.DefinirGradeAsync(new DadosDaGrade(cardio.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        (await agenda.DefinirGradeAsync(new DadosDaGrade(psico.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();

        var pacientes = a.Servico<IServicoDePacientes>();
        var ana = (await pacientes.CadastrarAsync(Paciente("Ana Exemplo Filtro", "(11) 98765-0001", true))).Valor;
        var bruno = (await pacientes.CadastrarAsync(Paciente("Bruno Exemplo Filtro", "(11) 3333-0002", false))).Valor;
        var clara = await pacientes.PreCadastrarAsync(new DadosDoPreCadastro("Clara Exemplo Filtro", new DateOnly(1990, 1, 2), "(11) 98765-0003"));
        clara.Sucesso.Should().BeTrue(clara.Mensagem);
        (await pacientes.IncluirCarteirinhaAsync(ana, convenio, "FILTRO-0001", new DateOnly(2027, 12, 31))).Sucesso.Should().BeTrue();

        // O passado: Ana foi atendida e Bruno faltou em 03/11.
        a.Relogio.Hoje = Antes.AddDays(-1);
        var deAna = (await agenda.MarcarAsync(new DadosDoAgendamento(ana, cardio.Valor, Antes, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!;
        var deBruno = (await agenda.MarcarAsync(new DadosDoAgendamento(bruno, psico.Valor, Antes, new TimeOnly(8, 0), TipoDeAgendamento.Consulta, null))).Valor!;
        a.Relogio.Hoje = Antes;
        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(deAna.AgendamentoId, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        (await atendimento.MarcarAtendidoAsync(deAna.AgendamentoId)).Sucesso.Should().BeTrue();
        (await atendimento.RegistrarFaltaAsync(deBruno.AgendamentoId)).Sucesso.Should().BeTrue();

        a.Relogio.Hoje = Hoje;
        (await agenda.MarcarAsync(new DadosDoAgendamento(ana, cardio.Valor, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, convenio))).Sucesso.Should().BeTrue();
        (await agenda.MarcarAsync(new DadosDoAgendamento(bruno, psico.Valor, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        (await agenda.MarcarAsync(new DadosDoAgendamento(clara.Valor, cardio.Valor, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        return new Cenario(a, convenio, cardio.Valor, psico.Valor, ana, bruno, clara.Valor);
    }

    [FatoComBanco]
    public async Task Grade_do_dia_esconde_colunas_e_horarios_e_diz_quantos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var consultas = a.Servico<IConsultasDaAgenda>();

        var tudo = await consultas.GradeDoDiaAsync(Hoje, FiltroDaAgenda.Nenhum);
        (tudo.Colunas.Count, tudo.ColunasEscondidas, tudo.HorariosEscondidos, tudo.HorariosNoTotal).Should().Be((2, 0, 0, 3));

        var daCardio = await consultas.GradeDoDiaAsync(Hoje, new FiltroDaAgenda { Profissionais = [c.Cardio] });
        daCardio.Colunas.Should().ContainSingle().Which.ProfissionalId.Should().Be(c.Cardio);
        (daCardio.ColunasEscondidas, daCardio.HorariosEscondidos, daCardio.HorariosNoTotal).Should().Be((1, 1, 3), "a psicóloga e o horário do Bruno ficaram de fora");

        var pelaEspecialidade = await consultas.GradeDoDiaAsync(Hoje, new FiltroDaAgenda { Especialidade = "psicologia infantil" });
        pelaEspecialidade.Colunas.Single().ProfissionalId.Should().Be(c.Psico);

        var particulares = await consultas.GradeDoDiaAsync(Hoje, new FiltroDaAgenda { Convenio = new EscolhaDeConvenio([], true) });
        particulares.Colunas.SelectMany(k => k.Blocos).Select(b => b.Agendamento.PacienteId).Should().BeEquivalentTo([c.Bruno, c.Clara]);
        particulares.Colunas.Should().HaveCount(2, "o filtro de horário não esconde a coluna: os livres continuam para marcar");
        particulares.HorariosEscondidos.Should().Be(1);

        var primeiraVez = await consultas.GradeDoDiaAsync(Hoje, new FiltroDaAgenda { SoPrimeiraVez = true });
        primeiraVez.Colunas.SelectMany(k => k.Blocos).Select(b => b.Agendamento.PacienteId).Should().BeEquivalentTo([c.Bruno, c.Clara],
            "Ana já foi atendida em 03/11; Bruno só faltou, então ainda é a primeira vez");
        tudo.Colunas.SelectMany(k => k.Blocos).Single(b => b.Agendamento.PacienteId == c.Ana).PrimeiraVez.Should().BeFalse();

        var semana = await consultas.GradeDaSemanaAsync(c.Cardio, Hoje.AddDays(-3), new FiltroDaAgenda { Profissionais = [c.Psico], Paciente = "clara" });
        semana!.Colunas.SelectMany(k => k.Blocos).Should().ContainSingle("na semana, o profissional é o da semana; o resto do filtro vale")
            .Which.Agendamento.PacienteId.Should().Be(c.Clara);
    }

    [FatoComBanco]
    public async Task Fila_do_dia_filtra_e_conta_e_a_ordem_sugerida_ve_todos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var consultas = a.Servico<IConsultasDaRecepcao>();
        var fila = await consultas.FilaAsync(Hoje, new FiltroDaAgenda { Profissionais = [c.Cardio], Convenio = new EscolhaDeConvenio([], true) });
        fila.Itens.Should().ContainSingle().Which.PacienteId.Should().Be(c.Clara);
        (fila.Total, fila.Resumo.Agendados).Should().Be((3, 1), "os números do topo seguem o filtro; o total diz o que havia");

        (await consultas.FilaAsync(Hoje)).Total.Should().Be(3);
    }

    [FatoComBanco]
    public async Task Lista_de_pacientes_filtra_no_banco_e_conta_com_e_sem_filtro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pacientes = a.Servico<IServicoDePacientes>();

        async Task<IReadOnlyList<Guid>> Ids(FiltroDePacientes f, string? texto = null)
        {
            var r = await pacientes.ListarAsync(new PedidoDaListaDePacientes(texto, f, TamanhoDaPagina: 100));
            r.Cadastro.Should().Be(3);
            r.Achados.Should().Be(r.Pagina.Itens.Count);
            r.Pagina.Total.Should().Be(r.Achados);
            return r.Pagina.Itens.Select(p => p.PacienteId).ToList();
        }

        (await Ids(FiltroDePacientes.Nenhum)).Should().HaveCount(3);
        (await Ids(new FiltroDePacientes { Convenios = [c.Convenio] })).Should().Equal(c.Ana);
        (await Ids(new FiltroDePacientes { ComFaltas = true })).Should().Equal(c.Bruno);
        (await Ids(new FiltroDePacientes { SemConsentimentoDeWhatsApp = true })).Should().BeEquivalentTo([c.Bruno, c.Clara]);
        (await Ids(new FiltroDePacientes { SemCelular = true })).Should().Equal([c.Bruno], "fixo não é celular (a regra do WhatsApp)");
        (await Ids(new FiltroDePacientes { CadastroIncompleto = true })).Should().Equal(c.Clara);
        (await Ids(new FiltroDePacientes { UltimoAtendimento = IntervaloDeDatas.DoAtalho("30d", Hoje)! })).Should().Equal(c.Ana);
        (await Ids(new FiltroDePacientes { UltimoAtendimento = IntervaloDeDatas.DoAtalho("180d+", Hoje)! })).Should().BeEmpty("o último atendimento da Ana é recente");
        (await Ids(new FiltroDePacientes { SemConsentimentoDeWhatsApp = true, SemCelular = true })).Should().Equal([c.Bruno], "os critérios somam");
        (await Ids(new FiltroDePacientes { SemConsentimentoDeWhatsApp = true }, "clara")).Should().Equal([c.Clara], "a busca e o filtro juntos");
        (await pacientes.BuscarAsync(null)).Should().HaveCount(3, "a busca de antes continua igual");

        // Filtro e página juntos: a página corta o que o filtro deixou, e as contas são do filtro inteiro (não da página).
        var semZap = new FiltroDePacientes { SemConsentimentoDeWhatsApp = true };
        var pagina1 = await pacientes.ListarAsync(new PedidoDaListaDePacientes(null, semZap, Pagina: 1, TamanhoDaPagina: 1));
        var pagina2 = await pacientes.ListarAsync(new PedidoDaListaDePacientes(null, semZap, Pagina: 2, TamanhoDaPagina: 1));
        (pagina1.Pagina.Total, pagina1.Achados, pagina1.Cadastro, pagina1.FichasIncompletas).Should().Be((2, 2, 3, 1));
        pagina1.Pagina.Itens.Concat(pagina2.Pagina.Itens).Select(p => p.PacienteId).Should().BeEquivalentTo([c.Bruno, c.Clara], "ninguém em duas páginas, ninguém some");
        var incompletas = await pacientes.ListarAsync(new PedidoDaListaDePacientes(null, semZap, SoFichaIncompleta: true));
        incompletas.Pagina.Itens.Select(p => p.PacienteId).Should().Equal([c.Clara], "a aba e o filtro somam");
        // "Sem celular" (regra do WhatsApp, em memória) também pagina e conta pelo filtro.
        var semCelular = await pacientes.ListarAsync(new PedidoDaListaDePacientes(null, new FiltroDePacientes { SemCelular = true }, Pagina: 5, TamanhoDaPagina: 1));
        (semCelular.Pagina.Total, semCelular.Pagina.NumeroDaPagina, semCelular.Achados).Should().Be((1, 1, 1), "página além da última vira a última");
        semCelular.Pagina.Itens.Select(p => p.PacienteId).Should().Equal([c.Bruno]);
    }

    [FatoComBanco]
    public async Task Ligacoes_leem_o_periodo_e_filtram_pelo_motivo_e_por_quem_atendeu()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoPreAtendimento>();
        a.Relogio.Hoje = Hoje.AddDays(-2);
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(c.Ana, MotivoDaLigacao.Remarcar, null, null))).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje;
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(c.Bruno, MotivoDaLigacao.Agendar, null, null))).Sucesso.Should().BeTrue();

        var consultas = a.Servico<IConsultasDoPreAtendimento>();
        var hoje = await consultas.LigacoesAsync(FiltroDasLigacoes.Nenhum);
        (hoje.De, hoje.Ate, hoje.Itens.Count, hoje.Total).Should().Be((Hoje, Hoje, 1, 1), "sem período, vale hoje");

        var semana = await consultas.LigacoesAsync(new FiltroDasLigacoes { Periodo = IntervaloDeDatas.DoAtalho("7d", Hoje)! });
        (semana.Itens.Count, semana.Total).Should().Be((2, 2));
        semana.Atendentes.Should().Equal("Joana Recepção");

        var remarcar = await consultas.LigacoesAsync(new FiltroDasLigacoes { Periodo = IntervaloDeDatas.DoAtalho("7d", Hoje)!, Motivos = [MotivoDaLigacao.Remarcar] });
        (remarcar.Itens.Count, remarcar.Total).Should().Be((1, 2));
        remarcar.PorMotivo.Should().ContainSingle().Which.Motivo.Should().Be(MotivoDaLigacao.Remarcar, "o indicador segue o filtro");
    }
}
