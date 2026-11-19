using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Previa;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Segurança (auditoria de 19/11/2026): o Master e o Gerente não assinam como profissional de saúde. Antes, quem configurava
/// a agenda ligava um usuário da gestão (ou trocava a ligação do médico) e o consultório passava a reconhecê-lo como o
/// médico, com o nome e o conselho dele na receita e no atestado. Dados fictícios, sem banco.
/// </summary>
public class GestaoNaoAssinaComoProfissionalTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 19, 10, 0, 0, TimeSpan.FromHours(-3));

    private sealed record Cenario(ServicoDaAgenda Servico, DadosEmMemoria Dados, ProfissionalDaClinica Medico, Usuario Gerente, Usuario Master, Usuario MedicoA, Usuario MedicoB);

    private static async Task<Cenario> MontarAsync(params string[] permissoes)
    {
        var dados = new DadosEmMemoria();
        var gerente = new Perfil("Gerente", false, PerfilDePartida.Gerente, []);
        var master = new Perfil("Master", true, PerfilDePartida.Nenhum, []);
        var profissional = new Perfil("Profissional", false, PerfilDePartida.Profissional, []);
        var uGerente = new Usuario("Gestora Exemplo", "gestora@clinica.exemplo", gerente.Id, "hash", Agora, Agora);
        var uMaster = new Usuario("Dona Exemplo", "dona@clinica.exemplo", master.Id, "hash", Agora, Agora);
        var uMedicoA = new Usuario("Dra. Ana Exemplo", "ana@clinica.exemplo", profissional.Id, "hash", Agora, Agora);
        var uMedicoB = new Usuario("Dr. Bruno Exemplo", "bruno@clinica.exemplo", profissional.Id, "hash", Agora, Agora);
        var medico = ProfissionalDaClinica.Criar("Dra. Ana Exemplo", "CRM", "000000", "SP", "225125", null, null, Agora);
        foreach (var e in new object[] { gerente, master, profissional, uGerente, uMaster, uMedicoA, uMedicoB, medico })
        {
            dados.Adicionar(e);
        }

        await dados.SalvarAsync();
        var usuario = new UsuarioFalso("Pessoa da Agenda", permissoes);
        return new Cenario(new ServicoDaAgenda(dados, usuario, new RelogioFalso(new DateOnly(2026, 11, 19)), new CalendarioFalso()),
            dados, medico, uGerente, uMaster, uMedicoA, uMedicoB);
    }

    private static DadosDaGrade Grade(ProfissionalDaClinica p, Guid? usuarioId) =>
        new(p.Id, 30, [new TurnoInformado(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0))], null, usuarioId);

    [Fact]
    public async Task Usuario_do_Gerente_ou_do_Master_nao_se_liga_a_um_profissional()
    {
        var c = await MontarAsync(PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDoAcesso.Gerenciar);

        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.Gerente.Id))).Mensagem.Should().Be(GestaoNaoAssina.Frase);
        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.Master.Id))).Mensagem.Should().Be(GestaoNaoAssina.Frase);
        c.Dados.Ler<AgendaDoProfissional>().Should().BeEmpty("nada foi gravado");
    }

    [Fact]
    public async Task Ligar_o_proprio_profissional_a_primeira_vez_continua_com_a_agenda_e_trocar_por_outro_e_do_Master()
    {
        var c = await MontarAsync(PermissoesDaRecepcao.ConfigurarAgenda);

        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.MedicoA.Id))).Sucesso.Should().BeTrue();
        c.Dados.Ler<AgendaDoProfissional>().Single().UsuarioId.Should().Be(c.MedicoA.Id);

        var troca = await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.MedicoB.Id));
        troca.Sucesso.Should().BeFalse();
        troca.Mensagem.Should().Be(GestaoNaoAssina.FraseDaTroca);
        c.Dados.Ler<AgendaDoProfissional>().Single().UsuarioId.Should().Be(c.MedicoA.Id, "a ligação do médico não muda");

        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.MedicoA.Id))).Sucesso.Should().BeTrue("salvar a grade com o mesmo usuário continua");

        // A troca em dois passos (desligar e religar a outro) também é do Master.
        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, null))).Mensagem.Should().Be(GestaoNaoAssina.FraseDaTroca);
        c.Dados.Ler<AgendaDoProfissional>().Single().UsuarioId.Should().Be(c.MedicoA.Id);
    }

    [Fact]
    public async Task O_Master_troca_a_ligacao_e_a_troca_fica_na_trilha()
    {
        var c = await MontarAsync(PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDoAcesso.Gerenciar);

        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.MedicoA.Id))).Sucesso.Should().BeTrue();
        (await c.Servico.DefinirGradeAsync(Grade(c.Medico, c.MedicoB.Id))).Sucesso.Should().BeTrue();
        c.Dados.Ler<AgendaDoProfissional>().Single().UsuarioId.Should().Be(c.MedicoB.Id);
        c.Dados.Ler<CDML.Dominio.Financeiro.RegistroDeAuditoria>().Select(a => a.Resumo).Should().Contain(r => r.Contains($"{c.MedicoA.Id} → {c.MedicoB.Id}", StringComparison.Ordinal));
    }
}
