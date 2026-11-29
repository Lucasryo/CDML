using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v95 (dono, 29/11/2026): "quero PROFISSIONAL e o tipo de atendimento é o que selecionar, sem isso de especialidade"; "ele TEM que
/// aparecer para todos os tipos"; "Retira isso de retorno grátis também!"; "Retirar todo vínculo de especialidade". A agenda não lê
/// mais especialidade: o tipo não filtra quem atende, a espera aceita "qualquer profissional", e o retorno é um tipo comum que cobra
/// o preço dele. PostgreSQL de verdade, dados fictícios; a especialidade guardada por baixo (dado antigo) fica sem uso. Hoje é 12/11/2026.
/// </summary>
public class AgendarSemEspecialidadeNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Autor Gestora = new(null, "Renata Gestora");

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, PermissoesDaRecepcao.ListaDeEspera,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Consulta, Guid Diu, Guid Retorno);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        // Dado antigo: a profissional tem "Clínica geral" guardada e o DIU tem "Ginecologia". Nenhum dos dois pode decidir nada.
        var prof = ProfissionalDaClinica.Criar("Dra. Exemplo Sem Especialidade", "CRM", "654399", "SP", "225125", "Clínica geral", null, DateTimeOffset.UnixEpoch);
        var consulta = TipoDeAtendimentoDaAgenda.Criar("Consulta clínica", TipoDeAgendamento.Consulta, 30, null, null, null, Gestora, DateTimeOffset.UnixEpoch);
        var diu = TipoDeAtendimentoDaAgenda.Criar("Colocação de DIU", TipoDeAgendamento.Sessao, 40, "Ginecologia", null, null, Gestora, DateTimeOffset.UnixEpoch);
        var retorno = TipoDeAtendimentoDaAgenda.Criar("Retorno", TipoDeAgendamento.Retorno, 30, null, null, null, Gestora, DateTimeOffset.UnixEpoch);
        var db = a.Banco();
        db.AddRange(prof, consulta, diu, retorno);
        await db.SaveChangesAsync();

        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var desde = new DateOnly(2026, 1, 1);
        foreach (var (natureza, tipo, valor) in new (TipoDeAgendamento, Guid, decimal)[] { (TipoDeAgendamento.Consulta, consulta.Id, 300m), (TipoDeAgendamento.Retorno, retorno.Id, 150m) })
        {
            var r = await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(natureza, null, null, $"{Agendamento.Rotulo(natureza)} exemplo", valor, desde, TipoDeAtendimentoId: tipo));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Sem Especialidade", null, new DateOnly(1981, 4, 2),
            RecepcaoNoBancoTests.Cpf("518237472"), SexoDoPaciente.Feminino, "(11) 90000-0022", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof.Id, paciente, consulta.Id, diu.Id, retorno.Id);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, DateOnly dia, int hora, TipoDeAgendamento natureza, Guid tipo)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), natureza, null,
            TipoDeAtendimentoId: tipo));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static async Task<decimal?> PrevistaAsync(AmbienteComBanco a, Guid agendamento)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamento);
        var titulos = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
        return titulos.SingleOrDefault()?.Parcelas.Single().Valor;
    }

    [FatoComBanco]
    public async Task O_tipo_nao_filtra_quem_atende_e_a_agenda_nao_entrega_especialidade()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // O defeito do dono: o tipo "de outra especialidade" sumia para o profissional. Agora o DIU acha horário com ela.
        var achados = await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, null, c.Diu, Hoje.AddDays(1)));
        achados.Should().NotBeEmpty().And.Contain(h => h.ProfissionalId == c.Profissional, "o tipo dá só a duração; nunca filtra quem atende");
        achados.Should().OnlyContain(h => h.Fim == h.Inicio.AddMinutes(40), "a duração vem do tipo");
        // A especialidade guardada da busca antiga também não filtra.
        (await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, "Cardiologia", null, Hoje.AddDays(1))))
            .Should().Contain(h => h.ProfissionalId == c.Profissional);

        var dela = (await a.Servico<IConsultasDaRecepcao>().ProfissionaisAsync()).Single(p => p.ProfissionalId == c.Profissional);
        (dela.Especialidade, dela.QueAtende.Count).Should().Be(((string?)null, 0), "a agenda não lê a especialidade guardada");

        // O tipo sugerido é o que ela mais marcou (dado), não o da especialidade.
        await MarcarAsync(c, Hoje.AddDays(5), 9, TipoDeAgendamento.Sessao, c.Diu);
        await MarcarAsync(c, Hoje.AddDays(6), 9, TipoDeAgendamento.Sessao, c.Diu);
        await MarcarAsync(c, Hoje.AddDays(7), 9, TipoDeAgendamento.Consulta, c.Consulta);
        (await a.Servico<IConsultasDaRecepcao>().ProfissionaisAsync()).Single(p => p.ProfissionalId == c.Profissional).TipoMaisUsado.Should().Be(c.Diu);

        // A lista de espera aceita "qualquer profissional", sem especialidade.
        var espera = await a.Servico<IServicoDaMarcacao>().IncluirNaEsperaAsync(new DadosDaEspera(c.Paciente, null, null, c.Diu, PeriodoDoDia.Qualquer, [], null,
            PrioridadeDaEspera.Normal, null));
        espera.Sucesso.Should().BeTrue(espera.Mensagem);
    }

    [FatoComBanco]
    public async Task Retorno_e_um_tipo_comum_e_cobra_o_preco_dele_mesmo_logo_depois_da_consulta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var consulta = await MarcarAsync(c, Hoje.AddDays(1), 9, TipoDeAgendamento.Consulta, c.Consulta);
        (await PrevistaAsync(a, consulta)).Should().Be(300m);

        // Antes (v93), o retorno com a mesma profissional em 20 dias saía grátis e não gerava conta. Agora cobra o preço do tipo Retorno.
        var retorno = await MarcarAsync(c, Hoje.AddDays(20), 9, TipoDeAgendamento.Retorno, c.Retorno);
        (await PrevistaAsync(a, retorno)).Should().Be(150m, "o retorno cobra o preço dele na tabela");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(retorno))!.ValorSugerido.Should().Be(150m, "o balcão da chegada cobra o mesmo");
    }
}
