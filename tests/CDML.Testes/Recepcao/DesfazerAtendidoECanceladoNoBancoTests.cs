using CDML.Aplicacao.Financeiro;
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
/// v112 (dono, 04/12/2026): desfazer o "atendido" e o "cancelado" marcados por engano, pela correção do gerente, num PostgreSQL de
/// verdade, com dados fictícios. Hoje é quinta, 12/11/2026, 10h. A consulta com preventivo custa R$ 250 no particular.
/// </summary>
public class DesfazerAtendidoECanceladoNoBancoTests
{
    private const string Motivo = "Marcado na paciente errada";

    private static void Gerente(T.Cenario c) =>
        c.A.Usuario.Entrar("Gerente Exemplo", [.. T.DaRecepcao, PermissoesDaRecepcao.CorrigirAtendimento], Guid.NewGuid());

    private static void Recepcao(T.Cenario c) => c.A.Usuario.Entrar("Joana Recepção", T.DaRecepcao, Guid.NewGuid());

    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid ag) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);

    private static Task<List<Titulo>> ContasVivasAsync(AmbienteComBanco a, Guid ag)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
        return a.Banco().Set<Titulo>().AsNoTracking().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static Task<Resultado<string>> CorrigirAsync(T.Cenario c, TipoDeCorrecao tipo, Guid ag, string? motivo = Motivo) =>
        c.A.Servico<IServicoDoAtendimento>().CorrigirAsync(new CorrecaoDoGerente(tipo, ag, motivo));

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
    public async Task O_atendido_por_engano_volta_a_chegou_com_motivo_e_trilha_e_a_conta_fica_uma_so_na_ida_e_volta()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await AtendidoAsync(c);

        (await CorrigirAsync(c, TipoDeCorrecao.DesfazerAtendido, ag)).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "a recepção não desfaz o atendido");
        Gerente(c);
        (await CorrigirAsync(c, TipoDeCorrecao.DesfazerAtendido, ag, " ")).Campo.Should().Be("motivo");
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido, "sem motivo nada muda");

        // Ida e volta duas vezes, com o relógio parado: sempre uma conta só, nunca em dobro.
        for (var vez = 1; vez <= 2; vez++)
        {
            var r = await CorrigirAsync(c, TipoDeCorrecao.DesfazerAtendido, ag);
            r.Sucesso.Should().BeTrue(r.Mensagem);
            var lido = await LerAsync(a, ag);
            (lido.Situacao, lido.AtendidoEm, lido.AtendidoPorNome, lido.SaiuEm).Should().Be((SituacaoDoAgendamento.Chegou, (DateTimeOffset?)null, (string?)null, (DateTimeOffset?)null));
            lido.ChegouEm.Should().NotBeNull("a chegada fica");
            (await ContasVivasAsync(a, ag)).Should().ContainSingle().Which.ValorTotal.Should().Be(250m);
            (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue("volta a poder ser atendido");
            (await ContasVivasAsync(a, ag)).Should().ContainSingle();
        }

        (await T.TrilhaAsync(a, "recepcao.atendido-desfeito")).Should().HaveCount(2).And.OnlyContain(x => x.Motivo == Motivo && x.UsuarioNome == "Gerente Exemplo");
        (await a.Banco().Set<RetornoDevido>().AsNoTracking().CountAsync(r => r.AgendamentoDeOrigemId == ag && r.Situacao == SituacaoDoRetorno.Aberto))
            .Should().BeLessThanOrEqualTo(1, "o direito a retorno do atendido desfeito sai; só o do atendido de agora fica");
    }

    [FatoComBanco]
    public async Task O_atendido_que_o_profissional_finalizou_com_a_evolucao_nao_se_desfaz()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await AtendidoAsync(c);
        var banco = a.Banco();
        var dra = new Autor(Guid.NewGuid(), "Dra. Exemplo da Troca");
        var agendamento = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);
        var clinico = AtendimentoClinico.Importar(agendamento, "Evolução fictícia de teste.", SinaisInformados.Nenhum, null, a.Relogio.Agora, dra.Nome, "teste");
        banco.Add(clinico);
        await banco.SaveChangesAsync();
        Gerente(c);

        var r = await CorrigirAsync(c, TipoDeCorrecao.DesfazerAtendido, ag);
        (r.Sucesso, r.Mensagem).Should().Be((false, ServicoDoAtendimento.FraseDaEvolucao));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        (await T.TrilhaAsync(a, "recepcao.atendido-desfeito")).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task O_cancelado_por_engano_volta_com_a_conta_uma_so_e_o_horario_ja_ocupado_nao_volta()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var amanha = T.Hoje.AddDays(1);
        var ag = await T.MarcarAsync(c, amanha, 9, 0, c.Com);
        var agenda = a.Servico<IServicoDaAgenda>();

        // Ida e volta duas vezes, com o relógio parado: a conta cancelada volta, uma só.
        for (var vez = 1; vez <= 2; vez++)
        {
            (await agenda.CancelarAsync(ag, "Paciente desistiu")).Sucesso.Should().BeTrue();
            (await ContasVivasAsync(a, ag)).Should().BeEmpty("o cancelamento cancela a conta prevista");
            (await CorrigirAsync(c, TipoDeCorrecao.DesfazerCancelamento, ag)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
            Gerente(c);
            var r = await CorrigirAsync(c, TipoDeCorrecao.DesfazerCancelamento, ag);
            r.Sucesso.Should().BeTrue(r.Mensagem);
            var lido = await LerAsync(a, ag);
            (lido.Situacao, lido.CanceladoEm, lido.MotivoDoCancelamento).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null, (string?)null));
            (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta volta, uma só").Which.ValorTotal.Should().Be(250m);
            Recepcao(c);
        }

        (await T.TrilhaAsync(a, "recepcao.cancelamento-desfeito")).Should().HaveCount(2).And.OnlyContain(x => x.Motivo == Motivo);

        // Cancelado de novo, e outra paciente ocupa o horário: o desfazer diz quem está lá e não volta.
        (await agenda.CancelarAsync(ag, "Paciente desistiu")).Sucesso.Should().BeTrue();
        await T.MarcarAsync(c, amanha, 9, 0, c.Sem, c.Outro);
        Gerente(c);
        var ocupado = await CorrigirAsync(c, TipoDeCorrecao.DesfazerCancelamento, ag);
        (ocupado.Sucesso, ocupado.Campo).Should().Be((false, "horario"));
        ocupado.Mensagem.Should().Contain("Outra Paciente Exemplo").And.Contain("não foi desfeito");
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Cancelado);
        (await ContasVivasAsync(a, ag)).Should().BeEmpty();
        (await T.TrilhaAsync(a, "recepcao.cancelamento-desfeito")).Should().HaveCount(2, "a recusa não deixa trilha de desfeito");
    }

    [FatoComBanco]
    public async Task O_cancelado_de_um_dia_que_passou_nao_volta()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await T.MarcarAsync(c, T.Hoje, 15, 0, c.Com);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(ag, "Paciente desistiu")).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = T.Hoje.AddDays(1);
        Gerente(c);

        var r = await CorrigirAsync(c, TipoDeCorrecao.DesfazerCancelamento, ag);
        (r.Sucesso, r.Campo).Should().Be((false, "data"));
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Cancelado);
    }

    [FatoComBanco]
    public async Task O_remarcado_por_engano_volta_ao_horario_anterior_com_a_conta_uma_so_e_nao_volta_se_ocuparam()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var (amanha, depois) = (T.Hoje.AddDays(1), T.Hoje.AddDays(4));
        var ag = await T.MarcarAsync(c, amanha, 9, 0, c.Com);
        var agenda = a.Servico<IServicoDaAgenda>();
        Gerente(c);
        (await CorrigirAsync(c, TipoDeCorrecao.DesfazerRemarcacao, ag)).Mensagem.Should().Contain("não tem remarcação guardada", "nunca foi remarcado");

        Recepcao(c);
        var remarcado = await agenda.RemarcarAsync(ag, depois, new TimeOnly(14, 0), false);
        remarcado.Sucesso.Should().BeTrue(remarcado.Mensagem);
        (await CorrigirAsync(c, TipoDeCorrecao.DesfazerRemarcacao, ag)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Gerente(c);
        var r = await CorrigirAsync(c, TipoDeCorrecao.DesfazerRemarcacao, ag);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var lido = await LerAsync(a, ag);
        (lido.Data, lido.Inicio, lido.ProfissionalId, lido.Situacao, lido.Remarcacoes, lido.RemarcadoDeData)
            .Should().Be((amanha, new TimeOnly(9, 0), c.Profissional, SituacaoDoAgendamento.Agendado, 0, (DateOnly?)null));
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta acompanha, uma só").Which.ValorTotal.Should().Be(250m);
        (await T.TrilhaAsync(a, "recepcao.remarcacao-desfeita")).Should().ContainSingle().Which.Motivo.Should().Be(Motivo);
        (await CorrigirAsync(c, TipoDeCorrecao.DesfazerRemarcacao, ag)).Sucesso.Should().BeFalse("só a última remarcação; desfeita, não há outra guardada");

        // Remarcado de novo, e outra paciente ocupa o horário de antes: diz quem está lá e o paciente fica onde está.
        Recepcao(c);
        (await agenda.RemarcarAsync(ag, depois, new TimeOnly(14, 0), false)).Sucesso.Should().BeTrue();
        await T.MarcarAsync(c, amanha, 9, 0, c.Sem, c.Outro);
        Gerente(c);
        var ocupado = await CorrigirAsync(c, TipoDeCorrecao.DesfazerRemarcacao, ag);
        (ocupado.Sucesso, ocupado.Campo).Should().Be((false, "horario"));
        ocupado.Mensagem.Should().Contain("Outra Paciente Exemplo").And.Contain("não foi desfeita");
        var ficou = await LerAsync(a, ag);
        (ficou.Data, ficou.Inicio, ficou.RemarcadoDeData).Should().Be((depois, new TimeOnly(14, 0), (DateOnly?)amanha), "recusada, nada muda e a remarcação continua guardada");
        (await ContasVivasAsync(a, ag)).Should().ContainSingle();
        (await T.TrilhaAsync(a, "recepcao.remarcacao-desfeita")).Should().ContainSingle("a recusa não deixa trilha de desfeita");
    }
}
