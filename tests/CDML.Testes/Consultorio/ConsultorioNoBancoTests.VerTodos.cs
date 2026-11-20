using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// "O Master vê tudo, mesmo sem ser profissional" (decisão do dono, 19/11/2026): com a permissão de ver o consultório de todos,
/// a fila, a agenda e o atendimento de qualquer profissional aparecem, com o seletor "Profissional". Ver não é atender: chamar,
/// atender, escrever e emitir continuam do profissional ligado. Toda leitura de prontuário fica no registro de leituras.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    /// <summary>O Master de verdade tem todas as permissões, inclusive "atender", mas não está ligado a nenhum profissional.</summary>
    private static readonly string[] DoMaster =
    [
        .. DaRecepcao, .. DoProfissional, PermissoesDoConsultorio.VerTodos,
    ];

    private static Guid Master(Cenario c, Guid? id = null)
    {
        var eu = id ?? Guid.NewGuid();
        c.A.Usuario.Entrar("Lucas Master", DoMaster, eu);
        return eu;
    }

    private static ServicoDaVisaoDoConsultorio Visao(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario);

    private static async Task<Guid> ChegouComOutroAsync(Cenario c, int hora)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.OutroProfissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        return marcado.Valor.AgendamentoId;
    }

    [FatoComBanco]
    public async Task Master_sem_profissional_ve_a_fila_e_a_agenda_de_todos_e_escolhe_um_mas_nao_atende()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var daDra = await ChegouAsync(c, 14);
        await ChegouComOutroAsync(c, 15);

        Master(c);
        var todos = await Leituras(a).FilaAsync();
        todos.Ligado.Should().BeTrue("o Master não cai mais em \"não está ligado a um profissional\"");
        todos.Todos.Should().BeTrue();
        todos.Linhas.Should().HaveCount(2).And.OnlyContain(l => !l.DoUsuario, "nenhuma linha é dele: ele vê, não atende");
        todos.Linhas.Select(l => l.Profissional).Should().BeEquivalentTo(["Dra. Ana Exemplo", "Dr. Bruno Exemplo"]);

        var visao = await Visao(a).LerAsync();
        visao.PodeVerTodos.Should().BeTrue();
        visao.Todos.Should().BeTrue();
        visao.Profissionais.Select(p => p.Nome).Should().Contain(["Dra. Ana Exemplo", "Dr. Bruno Exemplo"]);

        await Visao(a).EscolherAsync(c.Profissional);
        var daAna = await Leituras(a).FilaAsync();
        daAna.Todos.Should().BeFalse();
        daAna.Profissional.Should().Be("Dra. Ana Exemplo");
        daAna.Linhas.Should().ContainSingle().Which.AgendamentoId.Should().Be(daDra);

        var agenda = await a.Servico<IConsultasDaRecepcao>().MinhaAgendaAsync(Hoje);
        agenda.Ligado.Should().BeTrue();
        agenda.Profissional.Should().Be("Dra. Ana Exemplo");
        await Visao(a).EscolherAsync(null);
        var agendaDeTodos = await a.Servico<IConsultasDaRecepcao>().MinhaAgendaAsync(Hoje);
        agendaDeTodos.Todos.Should().BeTrue();
        agendaDeTodos.Dias.Single(d => d.Data == Hoje).Agendamentos.Should().HaveCount(2, "a agenda completa de todos os médicos");

        var atender = await Atos(a).IniciarAsync(daDra);
        atender.Sucesso.Should().BeFalse("ver não é atender: só o profissional ligado atende");
        var chamar = await Atos(a).ChamarAsync(daDra, null);
        chamar.Sucesso.Should().BeFalse("o Master não chama o paciente do médico");
    }

    [FatoComBanco]
    public async Task Gerente_ve_o_consultorio_de_todos_mas_nunca_atende_nem_emite_mesmo_com_ligacao_antiga()
    {
        // Decisão do dono (19/11, B49): o Gerente vê o consultório inteiro, só leitura, como o Master, e NUNCA assina como médico.
        var c = await CenarioAsync();
        await using var a = c.A;
        var daDra = await ChegouAsync(c, 14);
        var gerentes = new Perfil("Gerente Exemplo", false, PerfilDePartida.Gerente,
            PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema())));
        gerentes.Permissoes.Should().Contain(PermissoesDoConsultorio.VerTodos, "o Gerente recebe ver o consultório de todos de partida");
        var usuario = new Usuario("Gerente Exemplo", "gerente@clinica.exemplo", gerentes.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = a.Banco();
        banco.Add(gerentes);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Gerente Exemplo", gerentes.Permissoes, usuario.Id);

        var todos = await Leituras(a).FilaAsync();
        todos.Ligado.Should().BeTrue("o Gerente não cai em \"não está ligado a um profissional\"");
        todos.Linhas.Should().Contain(l => l.AgendamentoId == daDra).And.OnlyContain(l => !l.DoUsuario);
        (await Atos(a).IniciarAsync(daDra)).Sucesso.Should().BeFalse("ver não é atender");
        (await Atos(a).ChamarAsync(daDra, null)).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Profissional_sem_ver_todos_continua_vendo_so_o_seu_mesmo_com_escolha_de_outro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ChegouAsync(c, 14);
        await ChegouComOutroAsync(c, 15);

        Dra(c);
        ProfissionalEmVista.Escolher(c.Usuario, c.OutroProfissional);
        await Visao(a).EscolherAsync(null);
        (await Visao(a).LerAsync()).PodeVerTodos.Should().BeFalse("o seletor não aparece para quem não pode ver todos");

        var fila = await Leituras(a).FilaAsync();
        fila.Todos.Should().BeFalse();
        fila.Profissional.Should().Be("Dra. Ana Exemplo");
        fila.Linhas.Should().ContainSingle().Which.DoUsuario.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Master_le_o_atendimento_de_outro_sem_poder_escrever_e_a_leitura_fica_registrada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao())).Sucesso.Should().BeTrue();

        var master = Master(c);
        var lido = await Leituras(a).AtendimentoAsync(id);
        lido.Should().NotBeNull("o Master lê o atendimento de qualquer profissional");
        lido!.PodeEditar.Should().BeFalse("só a Dra. Ana escreve no atendimento dela");
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao("Tentativa do Master"))).Sucesso.Should().BeFalse("o Master não escreve a evolução");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.UsuarioId == master && l.ReferenciaId == id))
            .Should().BeGreaterThan(0, "a leitura do Master fica no registro de leituras (LGPD)");
    }
}
