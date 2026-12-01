using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v86: os horários livres do Agendar vêm da mesma regra e da mesma fonte da grade do dia. v91 (dono, a pedido da cliente): a grade
/// dos profissionais saiu de vez; a "grade" de todos é o horário da clínica (Agenda › Horário da clínica), com bloqueio, feriado e
/// encaixe como sempre. Hoje cai numa sexta e num domingo (lição 1 do CI); o relógio falso marca 10:00. Dados fictícios.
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

    private static readonly DayOfWeek[] SegASex = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static Task<Resultado> HorarioAsync(Cenario c, IReadOnlyList<DayOfWeek> dias, int abre, int fecha, int duracao) =>
        c.A.Servico<IServicoDaFila>().DefinirHorarioDaClinicaAsync(new HorarioDaClinicaNaTela(dias, new TimeOnly(abre, 0), new TimeOnly(fecha, 0), duracao));

    /// <summary>
    /// v91 (dono, a pedido da cliente): a grade dos profissionais saiu de vez. Os livres de TODO profissional vêm do horário da clínica
    /// (o padrão: segunda a sábado, 07–19, horários de 30 min), e marcar neles é horário normal, não encaixe. Prova negativa: a grade
    /// antiga gravada (seg–sex 08–12) fica no banco sem uso; ela não muda os livres.
    /// </summary>
    [FatoComBanco]
    public async Task Os_livres_de_todo_profissional_seguem_o_horario_da_clinica_e_marcam_sem_encaixe()
    {
        foreach (var hoje in new[] { Sexta, Domingo })
        {
            var c = await CenarioAsync(hoje);
            await using var a = c.A;
            await DefinirGradeAsync(c); // a grade antiga: fica no banco, sem uso
            var consultas = a.Servico<IConsultasDaAgenda>();

            var livres = await consultas.LivresDoDiaAsync(c.Profissional, Segunda, c.Tipo15);
            livres.SemGrade.Should().BeFalse($"hoje {hoje:dd/MM}: o horário da clínica é a agenda de todos; nada de encaixe");
            livres.Horarios.Should().HaveCount(48, "07:00 a 19:00 de 15 em 15 (o passo da duração do tipo, v98-2), não 08–12 da grade antiga");
            livres.Horarios[0].Should().Be(new TimeOnly(7, 0));
            (await consultas.LivresDoDiaAsync(c.Profissional, Sabado, c.Tipo15)).Horarios.Should().HaveCount(48, "a clínica abre no sábado por padrão");

            var coluna = (await consultas.GradeDoDiaAsync(Segunda, c.Profissional)).Colunas.Single();
            livres.Horarios.Should().Equal(coluna.Livres.Select(l => l.Inicio), "o Agendar e a grade do dia leem a mesma regra");
            coluna.TemGrade.Should().BeTrue();

            var agenda = a.Servico<IServicoDaAgenda>();
            var marcado = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(7, 0), TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: c.Tipo15));
            marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
            (await consultas.LivresDoDiaAsync(c.Profissional, Segunda, c.Tipo15)).Horarios.Should().NotContain(new TimeOnly(7, 0), "marcado, sai da lista");
            var gravado = await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == marcado.Valor!.AgendamentoId);
            (gravado.Encaixe, gravado.DuracaoEmMinutos).Should().Be((false, 15), "horário normal, com a duração do tipo");
        }
    }

    /// <summary>
    /// CI v91 (robô LivresPeloHorarioDaClinica): a semana mostrava 08:30 livre (de 30 min) e o Agendar, com a sessão de 50 do
    /// psicólogo, recusava por cima do paciente das 09:00. Regra: livre na tela = o Agendar aceita, com o tipo que ele escolhe
    /// sozinho. Com alguém às 09:00, nem 09:00 nem 08:30 aparecem livres; 08:00 aparece e o Agendar aceita.
    /// </summary>
    [FatoComBanco]
    public async Task Com_alguem_as_9_a_semana_e_o_calendario_so_mostram_o_livre_que_o_Agendar_aceita()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var sessao = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Sessão de psicologia", TipoDeAgendamento.Consulta, 50, "Psicologia", null, null));
        sessao.Sucesso.Should().BeTrue(sessao.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: sessao.Valor)))
            .Sucesso.Should().BeTrue();

        var consultas = a.Servico<IConsultasDaAgenda>();
        var semana = (await consultas.GradeDaSemanaAsync(c.Profissional, Segunda))!;
        var livres = semana.Colunas.Single(col => col.Data == Segunda).Livres.Select(l => l.Inicio).ToList();
        livres.Should().NotContain(new TimeOnly(9, 0), "ocupado");
        livres.Should().NotContain(new TimeOnly(8, 30), "a sessão de 50 min das 08:30 bate no paciente das 09:00");
        livres.Should().Contain(new TimeOnly(8, 0));
        (await consultas.GradeDoDiaAsync(Segunda, c.Profissional)).Colunas.Single().Livres.Select(l => l.Inicio).Should().Equal(livres, "o dia e a semana, a mesma regra");
        (await consultas.LivresDoDiaAsync(c.Profissional, Segunda, sessao.Valor)).Horarios.Should().Equal(livres, "o guia, com o tipo que ele escolhe, vê os mesmos livres");

        // Livre na tela = o Agendar aceita, com o tipo padrão (sem encaixe).
        // Marca, um por vez, cada livre que a semana mostra no dia (relida a cada vez) até o dia encher: o Agendar aceita todos.
        for (var vez = 0; vez < 30; vez++)
        {
            var agora = (await consultas.GradeDaSemanaAsync(c.Profissional, Segunda))!.Colunas.Single(col => col.Data == Segunda).Livres;
            if (agora.Count == 0) break;
            var h = agora[vez % agora.Count].Inicio;
            var r = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, h, TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: sessao.Valor));
            r.Sucesso.Should().BeTrue($"{h:HH:mm} estava livre na tela: {r.Mensagem}");
        }

        (await consultas.GradeDaSemanaAsync(c.Profissional, Segunda))!.Colunas.Single(col => col.Data == Segunda).Livres.Should().BeEmpty("o dia encheu só com horários que a tela ofereceu");

        // Prova negativa: o 08:30 recusado pelo Agendar é justamente o que a tela não oferece.
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(8, 30), TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: sessao.Valor)))
            .Mensagem.Should().StartWith("Já há um paciente às");
    }

    [FatoComBanco]
    public async Task Hoje_so_os_que_ainda_nao_passaram()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        var livres = await a.Servico<IConsultasDaAgenda>().LivresDoDiaAsync(c.Profissional, Sexta, c.Tipo15);
        livres.SemGrade.Should().BeFalse();
        livres.Horarios.Should().NotBeEmpty().And.OnlyContain(h => h >= new TimeOnly(10, 0), "o relógio marca 10:00");
    }

    /// <summary>A clínica configura o horário (dias, abre, fecha) e a duração padrão: os livres de todos mudam juntos; sem tipo, vale a duração padrão.</summary>
    [FatoComBanco]
    public async Task Configurar_o_horario_muda_os_livres_de_todos_e_a_duracao_padrao_vale_sem_tipo()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        (await HorarioAsync(c, SegASex, 8, 12, 20)).Sucesso.Should().BeTrue();
        var lido = await a.Servico<IServicoDaFila>().HorarioDaClinicaAsync();
        lido.Should().BeEquivalentTo(new HorarioDaClinicaNaTela(SegASex, new TimeOnly(8, 0), new TimeOnly(12, 0), 20));
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "recepcao.horario-da-clinica")).Should().Be(1);

        var consultas = a.Servico<IConsultasDaAgenda>();
        var segunda = await consultas.LivresDoDiaAsync(c.Profissional, Segunda);
        segunda.Horarios.Select(h => h.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))
            .Should().Equal(["08:00", "08:20", "08:40", "09:00", "09:20", "09:40", "10:00", "10:20", "10:40", "11:00", "11:20", "11:40"]);
        (await consultas.LivresDoDiaAsync(c.Profissional, Sabado)).Horarios.Should().BeEmpty("a clínica não abre no sábado");

        var agenda = a.Servico<IServicoDaAgenda>();
        var semTipo = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(8, 0), TipoDeAgendamento.Consulta, null));
        semTipo.Sucesso.Should().BeTrue(semTipo.Mensagem);
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == semTipo.Valor!.AgendamentoId)).DuracaoEmMinutos.Should().Be(20, "sem tipo, a duração padrão");

        // Prova negativa: fora do horário da clínica, só como encaixe.
        var fora = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(13, 0), TipoDeAgendamento.Consulta, null));
        fora.Sucesso.Should().BeFalse();
        fora.Mensagem.Should().StartWith("Fora do horário da clínica");
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Segunda, new TimeOnly(13, 0), TipoDeAgendamento.Consulta, null, Encaixe: true)))
            .Sucesso.Should().BeTrue("o encaixe continua");
    }

    [FatoComBanco]
    public async Task Prova_negativa_o_horario_invalido_e_recusado_no_campo_e_nada_muda()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        (await HorarioAsync(c, [], 8, 12, 30)).Campo.Should().Be("dias");
        (await HorarioAsync(c, SegASex, 12, 8, 30)).Campo.Should().Be("fecha");
        (await HorarioAsync(c, SegASex, 8, 12, 7)).Campo.Should().Be("duracao");
        (await a.Servico<IServicoDaFila>().HorarioDaClinicaAsync()).Should().BeEquivalentTo(
            new HorarioDaClinicaNaTela([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday],
                new TimeOnly(7, 0), new TimeOnly(19, 0), 30), "nada gravado: segue o padrão");
    }

    /// <summary>O livre respeita bloqueio e feriado (e o bloqueio de uma hora só tira aquela hora).</summary>
    [FatoComBanco]
    public async Task Os_livres_respeitam_bloqueio_e_feriado()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.BloquearAsync(new DadosDoBloqueio(c.Profissional, new DateOnly(2026, 12, 7), null, new TimeOnly(8, 0), new TimeOnly(9, 0), "Reunião"))).Sucesso.Should().BeTrue();
        (await agenda.BloquearAsync(new DadosDoBloqueio(c.Profissional, new DateOnly(2026, 12, 2), null, null, null, "Congresso fictício"))).Sucesso.Should().BeTrue();
        var consultas = a.Servico<IConsultasDaAgenda>();

        var comReuniao = await consultas.LivresDoDiaAsync(c.Profissional, new DateOnly(2026, 12, 7));
        comReuniao.Horarios.Should().HaveCount(22).And.NotContain([new TimeOnly(8, 0), new TimeOnly(8, 30)]).And.Contain([new TimeOnly(7, 30), new TimeOnly(9, 0)]);
        (await consultas.LivresDoDiaAsync(c.Profissional, new DateOnly(2026, 12, 2))).Horarios.Should().BeEmpty("bloqueio do dia inteiro");
        (await consultas.LivresDoDiaAsync(c.Profissional, new DateOnly(2026, 12, 25))).Horarios.Should().BeEmpty("feriado");
        (await consultas.LivresDoDiaAsync(c.Profissional, new DateOnly(2026, 12, 8))).Horarios.Should().HaveCount(24, "prova negativa: o dia sem bloqueio fica inteiro");
        var achados = await consultas.ProximosHorariosAsync(new BuscaDeHorario(c.Profissional, null, null, new DateOnly(2026, 12, 2)));
        achados[0].Data.Should().Be(new DateOnly(2026, 12, 3), "a procura pula o dia bloqueado");
    }

    [FatoComBanco]
    public async Task Situacao_do_mes_mostra_feriado_bloqueio_clinica_fechada_cheio_e_livre()
    {
        foreach (var hoje in new[] { Sexta, Domingo })
        {
            var c = await CenarioAsync(hoje);
            await using var a = c.A;
            (await HorarioAsync(c, SegASex, 8, 12, 30)).Sucesso.Should().BeTrue();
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
            dez[new DateOnly(2026, 12, 3)].Should().Be(SituacaoDoDiaNaAgenda.Cheio, "a clínica abre, mas só cabe encaixe");
            dez[new DateOnly(2026, 12, 5)].Should().Be(SituacaoDoDiaNaAgenda.SemAtendimento, "sábado: a clínica não abre");
            dez[new DateOnly(2026, 12, 4)].Should().Be(SituacaoDoDiaNaAgenda.Livre);

            var nov = await a.Servico<IConsultasDaAgenda>().SituacaoDoMesAsync(c.Profissional, 2026, 11);
            nov[new DateOnly(2026, 11, 26)].Should().Be(SituacaoDoDiaNaAgenda.SemAtendimento, "dia que já passou não se marca");
            nov[Segunda].Should().Be(SituacaoDoDiaNaAgenda.Livre);
        }
    }

    [FatoComBanco]
    public async Task Prova_negativa_no_horario_padrao_so_o_domingo_o_feriado_e_o_passado_fecham()
    {
        var c = await CenarioAsync(Sexta);
        await using var a = c.A;
        var dez = await a.Servico<IConsultasDaAgenda>().SituacaoDoMesAsync(c.Profissional, 2026, 12);
        dez[new DateOnly(2026, 12, 5)].Should().Be(SituacaoDoDiaNaAgenda.Livre, "sábado abre no padrão");
        dez[new DateOnly(2026, 12, 6)].Should().Be(SituacaoDoDiaNaAgenda.SemAtendimento, "domingo: a clínica não abre");
        dez[new DateOnly(2026, 12, 25)].Should().Be(SituacaoDoDiaNaAgenda.Feriado);
        dez.Count(d => d.Value == SituacaoDoDiaNaAgenda.SemAtendimento).Should().Be(4, "só os quatro domingos de dezembro");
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
        aPartirDoPrazo[0].Inicio.Should().Be(new TimeOnly(7, 0), "v91: o horário da clínica abre às 07:00");

        var deHoje = await consultas.ProximosHorariosAsync(new BuscaDeHorario(c.Profissional, null, c.Tipo15, Sexta));
        deHoje[0].Data.Should().BeBefore(domingoDoPrazo, "prova negativa: sem o dia pedido, a busca começa hoje e acharia antes do prazo");
    }
}
