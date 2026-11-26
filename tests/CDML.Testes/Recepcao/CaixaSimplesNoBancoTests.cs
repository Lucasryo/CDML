using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Caixa simples (dono, 26/11/2026; Shared/CDML/caixa-simples), a TAREFA do fechamento automático num PostgreSQL de verdade, com o
/// relógio avançado dia a dia e dados fictícios: a sessão aberta à mão anteontem (como as que existem hoje na produção) fecha na
/// primeira rodada; a sessão do dia em que se recebe fica aberta até a virada; na virada fecha, uma vez só, assinada pelo sistema
/// (não por quem está logado), e o recebimento do dia novo abre a sessão do dia novo sozinho.
/// </summary>
public class CaixaSimplesNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao,
    ];

    [FatoComBanco]
    public async Task A_tarefa_fecha_a_sessao_antiga_aberta_a_mao_e_cada_dia_na_virada_assinada_pelo_sistema()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco fictício · conta movimento");
        var gaveta = await a.ContaAsync("Caixa da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Fictícia do Caixa", "CRM", "654399", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora Fictícia", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção Fictícia", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Fictícia do Caixa", null, new DateOnly(1981, 4, 2),
            RecepcaoNoBancoTests.Cpf("518237491"), SexoDoPaciente.Feminino, "(11) 90000-0091", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        async Task ReceberHojeAsync(int hora)
        {
            var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, a.Relogio.Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
            marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
            var ag = marcado.Valor!.AgendamentoId;
            (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0091", null, null))).Sucesso.Should().BeTrue();
            var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(ag, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 350m)], PixConferido: true, Guid.NewGuid()));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        // Como na produção de hoje: uma sessão aberta À MÃO anteontem (com operador e contagem) e esquecida aberta.
        {
            var dados = a.Banco();
            dados.Add(SessaoDeCaixa.Abrir(gaveta, new Autor(Guid.NewGuid(), "Operadora Antiga Fictícia"), 100m, 100m, null, Hoje.AddDays(-2), new DateTimeOffset(Hoje.AddDays(-2).ToDateTime(new TimeOnly(8, 0)), TimeSpan.FromHours(-3))));
            await dados.SaveChangesAsync();
        }

        // A tarefa roda como o sistema, sem depender de quem está logado (aqui, ninguém com permissão de caixa).
        var tarefa = new TarefaDoFechamentoAutomatico(a.Escopos, new OpcoesDasTarefasDoFinanceiro(), TimeProvider.System, NullLogger<TarefaDoFechamentoAutomatico>.Instance);
        a.Usuario.Entrar("Sem Permissão Fictícia", []);
        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(1, "a sessão aberta à mão anteontem fecha na primeira rodada");
        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(0, "idempotente");

        // Hoje: recebe sem abrir nada; a sessão do dia fica aberta enquanto é hoje.
        a.Usuario.Entrar("Joana Recepção Fictícia", DaRecepcao);
        await ReceberHojeAsync(11);
        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(0, "a sessão de hoje não fecha antes da virada");

        // Virada: amanhã a tarefa fecha a de hoje; o dia novo recebe e abre a sua sozinho; e a virada seguinte fecha a dele.
        a.Relogio.Hoje = Hoje.AddDays(1);
        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(1);
        await ReceberHojeAsync(12);
        a.Relogio.Hoje = Hoje.AddDays(2);
        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(1);

        var bd = a.Banco();
        var sessoes = await bd.Set<SessaoDeCaixa>().OrderBy(s => s.DataDeAbertura).ToListAsync();
        sessoes.Should().HaveCount(3).And.OnlyContain(s => !s.Aberta, "anteontem (à mão), hoje e amanhã: todas fechadas pela tarefa");
        sessoes.Select(s => s.DataDeAbertura).Should().Equal(Hoje.AddDays(-2), Hoje, Hoje.AddDays(1));
        sessoes.Should().OnlyContain(s => s.JustificativaNoFechamento == SessaoDeCaixa.JustificativaDoFechamentoAutomatico);
        var trilha = await bd.Set<RegistroDeAuditoria>().Where(r => r.Acao == CaixaDoDia.AcaoDoFechamentoAutomatico).ToListAsync();
        trilha.Should().HaveCount(3).And.OnlyContain(r => r.UsuarioNome == TarefaDoFechamentoAutomatico.NomeDoUsuario, "assinado pelo sistema");
        (await bd.Set<Movimento>().AnyAsync(m => m.Tipo == TipoDeMovimento.DiferencaDeCaixa)).Should().BeFalse("sem contagem, sem diferença de caixa");
    }
}
