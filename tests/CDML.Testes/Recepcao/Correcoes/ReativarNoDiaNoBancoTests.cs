using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v118 (M1, "errei, e agora?"): a recepção reativa no mesmo dia o horário que cancelou por engano, sem chamar o gerente, num
/// PostgreSQL de verdade, com dados fictícios. Hoje é quinta, 12/11/2026, 10h; a consulta com preventivo custa R$ 250 no particular.
/// O cancelado em outro dia, o horário já ocupado e quem não agenda são recusados, e a recusa não deixa trilha.
/// </summary>
public class ReativarNoDiaNoBancoTests
{
    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid ag) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);

    private static Task<List<Titulo>> ContasVivasAsync(AmbienteComBanco a, Guid ag)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
        return a.Banco().Set<Titulo>().AsNoTracking().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static async Task<Guid> CanceladoAsync(T.Cenario c, DateOnly dia)
    {
        var ag = await T.MarcarAsync(c, dia, 11, 0, c.Com);
        var r = await c.A.Servico<IServicoDaAgenda>().CancelarAsync(ag, "Paciente desistiu");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return ag;
    }

    [FatoComBanco]
    public async Task A_recepcao_reativa_o_cancelado_de_hoje_com_o_motivo_na_trilha_e_a_conta_volta_uma_so()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await CanceladoAsync(c, T.Hoje);
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);
        var servico = a.Servico<IServicoDoAtendimento>();

        var r = await servico.ReativarNoDiaAsync(ag);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor.Should().Contain("voltou a agendado");
        var lido = await LerAsync(a, ag);
        (lido.Situacao, lido.CanceladoEm).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null));
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta que o cancelamento cancelou volta, uma só").Which.ValorTotal.Should().Be(250m);
        var trilha = (await T.TrilhaAsync(a, "recepcao.cancelamento-desfeito")).Should().ContainSingle().Which;
        (trilha.Motivo, trilha.UsuarioNome).Should().Be((ServicoDoAtendimento.MotivoDaReativacaoNoDia, "Joana Recepção"));

        (await servico.ReativarNoDiaAsync(ag)).Sucesso.Should().BeFalse("já não está cancelado");
        (await ContasVivasAsync(a, ag)).Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task O_horario_de_hoje_que_ja_passou_tambem_volta()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await CanceladoAsync(c, T.Hoje);
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);
        a.Relogio.Hora = new TimeOnly(11, 20); // o paciente das 11h, cancelado por engano, está na sala

        var r = await a.Servico<IServicoDoAtendimento>().ReativarNoDiaAsync(ag);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
    }

    [FatoComBanco]
    public async Task O_cancelado_em_outro_dia_vai_pelo_gerente()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await CanceladoAsync(c, T.Hoje.AddDays(7));
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);
        a.Relogio.Hoje = T.Hoje.AddDays(1);

        var r = await a.Servico<IServicoDoAtendimento>().ReativarNoDiaAsync(ag);
        (r.Sucesso, r.Mensagem).Should().Be((false, ServicoDoAtendimento.FraseDoCanceladoEmOutroDia));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Cancelado, "recusado, nada muda");
        (await T.TrilhaAsync(a, "recepcao.cancelamento-desfeito")).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task O_horario_que_outro_paciente_ja_ocupou_nao_volta()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await CanceladoAsync(c, T.Hoje);
        var outro = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com, c.Outro);
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);

        var r = await a.Servico<IServicoDoAtendimento>().ReativarNoDiaAsync(ag);
        r.Sucesso.Should().BeFalse("o horário já é de outro paciente");
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Cancelado);
        (await LerAsync(a, outro)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado, "quem ocupou fica");
        (await T.TrilhaAsync(a, "recepcao.cancelamento-desfeito")).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Quem_nao_agenda_nao_reativa()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await CanceladoAsync(c, T.Hoje);
        a.Usuario.Entrar("Leitora Exemplo", [PermissoesDaRecepcao.Ver], Guid.NewGuid());

        var r = await a.Servico<IServicoDoAtendimento>().ReativarNoDiaAsync(ag);
        (r.Sucesso, r.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Cancelado);
        (await T.TrilhaAsync(a, "recepcao.cancelamento-desfeito")).Should().BeEmpty();
    }
}
