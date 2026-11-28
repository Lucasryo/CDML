using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v86: os horários livres do pop-out Agendar vêm da mesma regra e da mesma fonte da grade do dia. Antes, o profissional SEM grade
/// (8 de 10 na implantação) tinha a lista vazia no Agendar ("Sem horário livre"), embora a grade mostrasse o expediente livre; só o
/// encaixe marcava. Hoje cai numa sexta e num domingo (lição 1 do CI); o relógio falso marca 10:00. Dados fictícios.
/// </summary>
public class AgendarLivresNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 27);
    private static readonly DateOnly Domingo = new(2026, 11, 29);
    private static readonly DateOnly Segunda = new(2026, 11, 30);
    private static readonly DateOnly Sabado = new(2026, 12, 5);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Tipo15);

    /// <summary>Uma profissional SEM grade (como a importada), um paciente e um tipo de atendimento de 15 minutos.</summary>
    private static async Task<Cenario> CenarioAsync(DateOnly hoje)
    {
        var a = await AmbienteComBanco.CriarAsync(hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Psic. Exemplo Sem Grade", "CRP", "123456", "SP", "251510", "Psicologia"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var tipo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta rápida", TipoDeAgendamento.Consulta, 15, null, null, null));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Agendar", null, new DateOnly(1985, 6, 2), null,
            SexoDoPaciente.NaoInformado, "(11) 90000-0201", null, null, null, false, false, false, null, null, null, null, null, null, false));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return new Cenario(a, prof.Valor, paciente.Valor, tipo.Valor);
    }

    private static async Task DefinirGradeAsync(Cenario c)
    {
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        var r = await c.A.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, null, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task Sem_grade_a_segunda_tem_os_livres_do_expediente_como_na_grade_e_marca_como_encaixe()
    {
        foreach (var hoje in new[] { Sexta, Domingo })
        {
            var c = await CenarioAsync(hoje);
            await using var a = c.A;
            var consultas = a.Servico<IConsultasDaAgenda>();

            var livres = await consultas.LivresDoDiaAsync(c.Profissional, Segunda, c.Tipo15);
            livres.SemGrade.Should().BeTrue($"hoje {hoje:dd/MM}: sem grade, os livres vêm do expediente");
            livres.Horarios.Should().HaveCount(24, "07:00 a 19:00 de 30 em 30 (o passo da grade sem agenda)");
            livres.Horarios[0].Should().Be(new TimeOnly(7, 0));

            var coluna = (await consultas.GradeDoDiaAsync(Segunda, c.Profissional)).Colunas.Single();
            livres.Horarios.Should().Equal(coluna.Livres.Select(l => l.Inicio), "o Agendar e a grade do dia leem a mesma regra");
            coluna.Livres.Should().OnlyContain(l => l.SemGrade);

            // Sem grade, a regra da agenda só aceita encaixe: o Agendar manda o livre do expediente como encaixe.
            var agenda = a.Servico<IServicoDaAgenda>();
            (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(8, 0), TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: c.Tipo15)))
                .Campo.Should().Be("profissional");
            var marcado = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(8, 0), TipoDeAgendamento.Consulta, null,
                Encaixe: true, TipoDeAtendimentoId: c.Tipo15));
            marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
            (await a.Servico<IConsultasDaAgenda>().LivresDoDiaAsync(c.Profissional, Segunda, c.Tipo15)).Horarios.Should().NotContain(new TimeOnly(8, 0), "marcado, sai da lista");
        }
    }

    [FatoComBanco]
    public async Task Sem_grade_hoje_so_os_que_ainda_nao_passaram()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        var livres = await a.Servico<IConsultasDaAgenda>().LivresDoDiaAsync(c.Profissional, Sexta, c.Tipo15);
        livres.SemGrade.Should().BeTrue();
        livres.Horarios.Should().NotBeEmpty().And.OnlyContain(h => h >= new TimeOnly(10, 0), "o relógio marca 10:00");
    }

    [FatoComBanco]
    public async Task Com_grade_o_tipo_de_15_minutos_fica_no_passo_da_grade()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        await DefinirGradeAsync(c);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null,
            TipoDeAtendimentoId: c.Tipo15));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);

        var livres = await a.Servico<IConsultasDaAgenda>().LivresDoDiaAsync(c.Profissional, Segunda, c.Tipo15);
        livres.SemGrade.Should().BeFalse();
        livres.Horarios.Select(h => h.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))
            .Should().Equal(["08:00", "08:30", "09:30", "10:00", "10:30", "11:00", "11:30"], "o passo é o da grade (30), sem o das 09:00, que está ocupado");
    }

    [FatoComBanco]
    public async Task Prova_negativa_com_grade_o_dia_sem_turno_nao_cai_no_expediente()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        await DefinirGradeAsync(c);
        var consultas = a.Servico<IConsultasDaAgenda>();
        var sabado = await consultas.LivresDoDiaAsync(c.Profissional, Sabado, c.Tipo15);
        sabado.Horarios.Should().BeEmpty("quem tem grade e não atende no sábado não ganha o expediente");
        sabado.SemGrade.Should().BeFalse();
        (await consultas.GradeDoDiaAsync(Sabado, c.Profissional)).Colunas.Single().Livres.Should().BeEmpty("a grade do dia diz o mesmo");
    }

    [FatoComBanco]
    public async Task Situacao_do_mes_mostra_feriado_bloqueio_dia_sem_turno_cheio_e_livre()
    {
        foreach (var hoje in new[] { Sexta, Domingo })
        {
            var c = await CenarioAsync(hoje);
            await using var a = c.A;
            await DefinirGradeAsync(c);
            var agenda = a.Servico<IServicoDaAgenda>();
            (await agenda.BloquearAsync(new DadosDoBloqueio(c.Profissional, new DateOnly(2026, 12, 2), null, null, null, "Congresso fictício"))).Sucesso.Should().BeTrue();
            (await agenda.BloquearAsync(new DadosDoBloqueio(c.Profissional, new DateOnly(2026, 12, 7), null, new TimeOnly(8, 0), new TimeOnly(9, 0), "Reunião"))).Sucesso.Should().BeTrue();
            // 03/12 (quinta) cheio: os 8 horários de 08:00 a 12:00 marcados.
            for (var h = new TimeOnly(8, 0); h < new TimeOnly(12, 0); h = h.AddMinutes(30))
            {
                var r = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, new DateOnly(2026, 12, 3), h, TipoDeAgendamento.Consulta, null));
                r.Sucesso.Should().BeTrue(r.Mensagem);
            }

            var dez = await a.Servico<IConsultasDaAgenda>().SituacaoDoMesAsync(c.Profissional, 2026, 12);
            dez.Should().HaveCount(31);
            dez[new DateOnly(2026, 12, 25)].Should().Be(SituacaoDoDiaNaAgenda.Feriado, $"hoje {hoje:dd/MM}");
            dez[new DateOnly(2026, 12, 2)].Should().Be(SituacaoDoDiaNaAgenda.Bloqueado, "bloqueio do dia inteiro");
            dez[new DateOnly(2026, 12, 7)].Should().Be(SituacaoDoDiaNaAgenda.Livre, "bloqueio de uma hora deixa o resto do dia");
            dez[new DateOnly(2026, 12, 3)].Should().Be(SituacaoDoDiaNaAgenda.Cheio, "atende, mas só cabe encaixe");
            dez[new DateOnly(2026, 12, 5)].Should().Be(SituacaoDoDiaNaAgenda.SemAtendimento, "sábado fora da grade");
            dez[new DateOnly(2026, 12, 4)].Should().Be(SituacaoDoDiaNaAgenda.Livre);

            var nov = await a.Servico<IConsultasDaAgenda>().SituacaoDoMesAsync(c.Profissional, 2026, 11);
            nov[new DateOnly(2026, 11, 26)].Should().Be(SituacaoDoDiaNaAgenda.SemAtendimento, "dia que já passou não se marca");
            nov[Segunda].Should().Be(SituacaoDoDiaNaAgenda.Livre);
        }
    }

    [FatoComBanco]
    public async Task Prova_negativa_sem_grade_o_mes_segue_o_expediente_e_so_o_feriado_fecha()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        var dez = await a.Servico<IConsultasDaAgenda>().SituacaoDoMesAsync(c.Profissional, 2026, 12);
        dez[new DateOnly(2026, 12, 5)].Should().Be(SituacaoDoDiaNaAgenda.Livre, "sem grade, os livres vêm do expediente (a mesma regra do Agendar, v86)");
        dez[new DateOnly(2026, 12, 25)].Should().Be(SituacaoDoDiaNaAgenda.Feriado);
        dez.Values.Should().NotContain(SituacaoDoDiaNaAgenda.SemAtendimento);
    }

    /// <summary>
    /// CI v89 ("Agendar o retorno"): o retorno abre o guia no dia do prazo; se ele cai num domingo (sem turno), o guia procura o
    /// próximo livre DA profissional a partir desse dia (não de hoje). Prova negativa: a mesma busca a partir de hoje acha antes.
    /// </summary>
    [FatoComBanco]
    public async Task O_proximo_livre_a_partir_de_um_dia_fechado_no_futuro_cai_no_primeiro_dia_util_depois_dele()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        await DefinirGradeAsync(c);
        var consultas = a.Servico<IConsultasDaAgenda>();
        var domingoDoPrazo = new DateOnly(2026, 12, 6);
        (await consultas.LivresDoDiaAsync(c.Profissional, domingoDoPrazo, c.Tipo15)).Horarios.Should().BeEmpty("o prazo cai num dia sem turno");

        var aPartirDoPrazo = await consultas.ProximosHorariosAsync(new BuscaDeHorario(c.Profissional, null, c.Tipo15, domingoDoPrazo));
        aPartirDoPrazo.Should().NotBeEmpty("a grade tem livres nas semanas seguintes");
        aPartirDoPrazo.Should().OnlyContain(h => h.ProfissionalId == c.Profissional && h.Data >= domingoDoPrazo, "nada antes do prazo");
        aPartirDoPrazo[0].Data.Should().Be(new DateOnly(2026, 12, 7), "a segunda logo depois do domingo");
        aPartirDoPrazo[0].Inicio.Should().Be(new TimeOnly(8, 0));

        var deHoje = await consultas.ProximosHorariosAsync(new BuscaDeHorario(c.Profissional, null, c.Tipo15, Sexta));
        deHoje[0].Data.Should().BeBefore(domingoDoPrazo, "prova negativa: sem o dia pedido, a busca começa hoje e acharia antes do prazo");
    }
}
