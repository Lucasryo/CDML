using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v118 (A3, "errei, e agora?"): a recepção desfaz o "Marcar atendido" do paciente errado no mesmo dia, sem chamar o gerente, num
/// PostgreSQL de verdade, com dados fictícios. Hoje é quinta, 12/11/2026, 10h; a consulta com preventivo custa R$ 250 no particular.
/// Outro dia, evolução finalizada e quem não registra chegada são recusados, e a recusa não deixa trilha.
/// </summary>
public class DesfazerAtendidoNoDiaNoBancoTests
{
    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid ag) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);

    private static Task<List<Titulo>> ContasVivasAsync(AmbienteComBanco a, Guid ag)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
        return a.Banco().Set<Titulo>().AsNoTracking().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static async Task<Guid> AtendidoAsync(T.Cenario c)
    {
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        var servico = c.A.Servico<IServicoDoAtendimento>();
        (await servico.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();
        var atendido = await servico.MarcarAtendidoAsync(ag);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        return ag;
    }

    [FatoComBanco]
    public async Task A_recepcao_desfaz_o_atendido_de_hoje_com_o_motivo_na_trilha_e_a_conta_fica_uma_so()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await AtendidoAsync(c);
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);
        var servico = a.Servico<IServicoDoAtendimento>();

        var r = await servico.DesfazerAtendidoNoDiaAsync(ag);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var lido = await LerAsync(a, ag);
        (lido.Situacao, lido.AtendidoEm, lido.AtendidoPorNome).Should().Be((SituacaoDoAgendamento.Chegou, (DateTimeOffset?)null, (string?)null));
        lido.ChegouEm.Should().NotBeNull("a chegada fica: o paciente volta à sala de espera");
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("nada de conta em dobro").Which.ValorTotal.Should().Be(250m);
        var trilha = (await T.TrilhaAsync(a, "recepcao.atendido-desfeito")).Should().ContainSingle().Which;
        (trilha.Motivo, trilha.UsuarioNome).Should().Be((ServicoDoAtendimento.MotivoDoAtendidoDesfeitoNoDia, "Joana Recepção"));

        (await servico.DesfazerAtendidoNoDiaAsync(ag)).Sucesso.Should().BeFalse("já não está atendido");
        (await servico.MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue("volta a poder ser atendido, como o certo");
        (await ContasVivasAsync(a, ag)).Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task O_atendido_de_outro_dia_vai_pela_correcao_do_gerente()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await AtendidoAsync(c);
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);
        a.Relogio.Hoje = T.Hoje.AddDays(1);

        var r = await a.Servico<IServicoDoAtendimento>().DesfazerAtendidoNoDiaAsync(ag);
        (r.Sucesso, r.Mensagem).Should().Be((false, ServicoDoAtendimento.FraseDeOutroDia));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido, "recusado, nada muda");
        (await T.TrilhaAsync(a, "recepcao.atendido-desfeito")).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task O_atendido_com_a_evolucao_finalizada_nao_se_desfaz_nem_no_mesmo_dia()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await AtendidoAsync(c);
        var banco = a.Banco();
        var agendamento = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);
        banco.Add(AtendimentoClinico.Importar(agendamento, "Evolução fictícia de teste.", SinaisInformados.Nenhum, null, a.Relogio.Agora, "Dra. Exemplo da Troca", "teste"));
        await banco.SaveChangesAsync();
        CorrecoesDoGerenteNoBancoTests.Recepcao(c);

        var r = await a.Servico<IServicoDoAtendimento>().DesfazerAtendidoNoDiaAsync(ag);
        (r.Sucesso, r.Mensagem).Should().Be((false, ServicoDoAtendimento.FraseDaEvolucao));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        (await T.TrilhaAsync(a, "recepcao.atendido-desfeito")).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Quem_nao_registra_chegada_nao_desfaz()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await AtendidoAsync(c);
        a.Usuario.Entrar("Leitora Exemplo", [PermissoesDaRecepcao.Ver], Guid.NewGuid());

        var r = await a.Servico<IServicoDoAtendimento>().DesfazerAtendidoNoDiaAsync(ag);
        (r.Sucesso, r.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        (await T.TrilhaAsync(a, "recepcao.atendido-desfeito")).Should().BeEmpty();
    }
}
