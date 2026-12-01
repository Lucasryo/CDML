using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v98-2 (revisão da Qualidade do 6a707032; decisão do Chefe, 01/12/2026): uma regra só para TUDO o que oferece horário. O portal,
/// a lista de horários do pedido do portal (a recepção propõe outro), a Minha agenda e o dia da agenda andam no passo da duração
/// (ProcuraDeHorario.PassoDosLivres), como a grade e o Agendar. Sem tipo (portal e pedido): a duração da clínica, no passo dela.
/// Hoje é sexta, 27/11/2026, 10:00; os livres são da segunda, 30/11. Dados fictícios.
/// </summary>
public class LivresQueSeOferecemNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 27);
    private static readonly DateOnly Segunda = new(2026, 11, 30);
    private static readonly TimeOnly As0720 = new(7, 20);

    private static readonly DayOfWeek[] SegASex = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private static async Task<(AmbienteComBanco A, Guid Profissional, Guid Paciente)> CenarioAsync(int duracaoDaClinica)
    {
        var a = await AmbienteComBanco.CriarAsync(Sexta);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Psic. Exemplo Passo", "CRP", "654321", "SP", "251510", "Psicologia"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        (await a.Servico<IServicoDaFila>().DefinirHorarioDaClinicaAsync(new HorarioDaClinicaNaTela(SegASex, new TimeOnly(7, 0), new TimeOnly(19, 0), duracaoDaClinica)))
            .Sucesso.Should().BeTrue();
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Passo", null, new DateOnly(1990, 3, 4), null,
            SexoDoPaciente.NaoInformado, "(11) 90000-0420", null, null, null, false, false, false, null, null, null, null, null, null, false));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return (a, prof.Valor, paciente.Valor);
    }

    [FatoComBanco]
    public async Task Com_a_clinica_de_20_minutos_o_portal_e_o_pedido_do_portal_oferecem_as_0720()
    {
        var (a, prof, _) = await CenarioAsync(20);
        await using var _a = a;

        (await a.Servico<IServicoDoPortalDoPaciente>().HorariosLivresAsync(prof, Segunda)).Should().Contain(As0720, "o portal anda no passo da duração");
        (await a.Servico<IConsultasDaRecepcao>().HorariosLivresAsync(prof, Segunda)).Should().Contain(As0720, "a recepção propõe ao pedido do portal os mesmos livres");
    }

    [FatoComBanco]
    public async Task Com_a_clinica_de_45_minutos_o_portal_anda_de_30_em_30_e_nao_de_45()
    {
        var (a, prof, _) = await CenarioAsync(45);
        await using var _a = a;

        var livres = await a.Servico<IServicoDoPortalDoPaciente>().HorariosLivresAsync(prof, Segunda);
        livres.Should().Contain(new TimeOnly(7, 30), "45 minutos não dividem a hora: o passo é 30");
        livres.Should().NotContain(new TimeOnly(7, 45), "o passo da grade (45) não oferece mais horário");
        (await a.Servico<IConsultasDaRecepcao>().HorariosLivresAsync(prof, Segunda)).Should().Equal(livres, "o portal e a recepção leem a mesma regra");
    }

    [FatoComBanco]
    public async Task Com_o_tipo_de_20_minutos_a_Minha_agenda_e_o_dia_oferecem_as_0720_como_a_grade()
    {
        var (a, prof, paciente) = await CenarioAsync(30);
        await using var _a = a;
        var tipo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Retorno curto", TipoDeAgendamento.Consulta, 20, null, null, null));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        // O tipo que ele mais marca passa a ser o de 20 minutos (a mesma escolha da grade da Agenda).
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Segunda, new TimeOnly(18, 0), TipoDeAgendamento.Consulta, null,
            TipoDeAtendimentoId: tipo.Valor))).Sucesso.Should().BeTrue();
        var consultas = a.Servico<IConsultasDaRecepcao>();

        var semana = await consultas.SemanaAsync(prof, Segunda);
        semana!.Dias[0].HorariosLivres.Should().Contain(As0720, "a Minha agenda anda no passo da duração do tipo");
        var dia = await consultas.DiaAsync(Segunda, prof);
        dia.Profissionais.Single().Horarios.Should().Contain(h => h.Inicio == As0720 && h.Livre, "o dia (encaixe, bloqueio) oferece o mesmo passo");
        var grade = (await a.Servico<IConsultasDaAgenda>().GradeDoDiaAsync(Segunda, prof)).Colunas.Single();
        semana.Dias[0].HorariosLivres.Should().Equal(grade.Livres.Select(l => l.Inicio), "a Minha agenda e a grade da Agenda leem a mesma regra");
    }
}
