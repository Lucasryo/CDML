using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// D1 (teste de uso, 01/12/2026): remarcar um ENCAIXE posto por cima de outro paciente dizia "O horário antigo ficou livre · livre
/// agora", e o outro paciente continuava ali. O Remarcar só diz "livre" quando a regra dos livres confirma. Hoje é sexta,
/// 27/11/2026, 10:00; a agenda é da segunda, 30/11. Dados fictícios.
/// </summary>
public class HorarioAntigoDoRemarcarTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 27);
    private static readonly DateOnly Segunda = new(2026, 11, 30);
    private static readonly DateOnly Terca = new(2026, 12, 1);
    private static readonly TimeOnly As0900 = new(9, 0);

    [Fact]
    public void So_diz_livre_quando_a_regra_confirma()
    {
        RotulosDaRecepcao.HorarioAntigo(true, eraEncaixe: true, "seg 30/11 09:00").Should().Be(("O horário antigo ficou livre", "seg 30/11 09:00", true));
        var encaixe = RotulosDaRecepcao.HorarioAntigo(false, eraEncaixe: true, "seg 30/11 09:00");
        encaixe.Titulo.Should().Be("O horário antigo não ficou livre");
        encaixe.Detalhe.Should().Contain("o outro paciente continua nele");
        encaixe.Ok.Should().BeFalse();
        RotulosDaRecepcao.HorarioAntigo(false, eraEncaixe: false, "x").Titulo.Should().Be("O horário antigo não ficou livre");
        RotulosDaRecepcao.HorarioAntigo(null, eraEncaixe: false, "x").Titulo.Should().NotContain("ficou livre", "sem a conferência não afirma nada");
    }

    [FatoComBanco]
    public async Task Remarcar_o_encaixe_por_cima_de_outro_nao_libera_o_horario_e_o_normal_libera()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Sexta);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Remarcar", "CRM", "765499", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda]);
        var pacientes = a.Servico<IServicoDePacientes>();
        async Task<Guid> PacienteAsync(string nome, string telefone) => (await pacientes.CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1980, 1, 2), null,
            SexoDoPaciente.NaoInformado, telefone, null, null, null, false, false, false, null, null, null, null, null, null, false))).Valor;
        var debaixo = await PacienteAsync("Paciente Exemplo de Baixo", "(11) 90000-0501");
        var encaixado = await PacienteAsync("Paciente Exemplo Encaixe", "(11) 90000-0502");
        var agenda = a.Servico<IServicoDaAgenda>();
        var livres = a.Servico<IConsultasDaAgenda>();

        (await agenda.MarcarAsync(new DadosDoAgendamento(debaixo, prof, Segunda, As0900, TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        var enc = await agenda.MarcarAsync(new DadosDoAgendamento(encaixado, prof, Segunda, As0900, TipoDeAgendamento.Consulta, null, Encaixe: true));
        enc.Sucesso.Should().BeTrue(enc.Mensagem);
        enc.Valor!.Encaixe.Should().BeTrue("por cima de outro paciente é encaixe");

        (await agenda.RemarcarAsync(enc.Valor.AgendamentoId, Terca, As0900, false)).Sucesso.Should().BeTrue();
        (await livres.LivresDoDiaAsync(prof, Segunda)).Horarios.Should().NotContain(As0900, "o paciente de baixo continua às 09:00: o Remarcar não pode dizer livre");

        var normal = await agenda.MarcarAsync(new DadosDoAgendamento(encaixado, prof, Segunda, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null));
        (await agenda.RemarcarAsync(normal.Valor!.AgendamentoId, Terca, new TimeOnly(10, 0), false)).Sucesso.Should().BeTrue();
        (await livres.LivresDoDiaAsync(prof, Segunda)).Horarios.Should().Contain(new TimeOnly(10, 0), "sem ninguém por baixo, o horário antigo fica livre de verdade");
    }

    /// <summary>
    /// Reteste do D1 (Chefe, 01/12/2026): um agendamento que está num horário OCUPA esse horário para os livres, seja encaixe ou não
    /// (nunca se oferece de novo o mesmo minuto); e o encaixe remarcado para um horário livre deixa de ser encaixe.
    /// </summary>
    [FatoComBanco]
    public async Task O_encaixe_ocupa_o_horario_e_remarcado_para_um_livre_deixa_de_ser_encaixe()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Sexta);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Encaixe", "CRM", "765498", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda]);
        var pacientes = a.Servico<IServicoDePacientes>();
        async Task<Guid> PacienteAsync(string nome, string telefone) => (await pacientes.CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1981, 2, 3), null,
            SexoDoPaciente.NaoInformado, telefone, null, null, null, false, false, false, null, null, null, null, null, null, false))).Valor;
        var joao = await PacienteAsync("Paciente Exemplo João", "(11) 90000-0511");
        var rita = await PacienteAsync("Paciente Exemplo Rita", "(11) 90000-0512");
        var agenda = a.Servico<IServicoDaAgenda>();
        var livres = a.Servico<IConsultasDaAgenda>();

        // O João entra como encaixe por cima da Rita; a Rita sai (remarcada). O João continua encaixe às 10:00 e OCUPA as 10:00.
        var daRita = await agenda.MarcarAsync(new DadosDoAgendamento(rita, prof, Segunda, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null));
        var doJoao = await agenda.MarcarAsync(new DadosDoAgendamento(joao, prof, Segunda, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null, Encaixe: true));
        doJoao.Valor!.Encaixe.Should().BeTrue();
        (await agenda.RemarcarAsync(daRita.Valor!.AgendamentoId, Terca, new TimeOnly(10, 0), false)).Sucesso.Should().BeTrue();
        (await livres.LivresDoDiaAsync(prof, Segunda)).Horarios.Should().NotContain(new TimeOnly(10, 0), "o encaixe do João está nas 10:00: o minuto não se oferece de novo");

        // Remarcado para um horário livre, o encaixe vira horário normal.
        var remarcado = await agenda.RemarcarAsync(doJoao.Valor.AgendamentoId, Segunda, new TimeOnly(11, 0), true);
        remarcado.Sucesso.Should().BeTrue(remarcado.Mensagem);
        remarcado.Valor!.Encaixe.Should().BeFalse("num horário livre, ninguém precisa de encaixe");
        (await livres.LivresDoDiaAsync(prof, Segunda)).Horarios.Should().Contain(new TimeOnly(10, 0)).And.NotContain(new TimeOnly(11, 0));
    }
}
