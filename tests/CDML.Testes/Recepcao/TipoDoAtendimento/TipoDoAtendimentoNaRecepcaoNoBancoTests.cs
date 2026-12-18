using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using static CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v122 (defeito achado pelo dono na produção, 17/12/2026), num PostgreSQL de verdade com dados fictícios: a Recepção do dia lê o NOME
/// do tipo de atendimento (não só "Consulta" ou "Exame"), a troca muda esse nome na hora e a história do horário diz de qual para qual.
/// Mesmo cenário de <see cref="TrocaDeAtendimentoNoBancoTests"/>: "com preventivo" R$ 250, "sem preventivo" R$ 180.
/// </summary>
public class TipoDoAtendimentoNaRecepcaoNoBancoTests
{
    [FatoComBanco]
    public async Task A_recepcao_le_o_nome_do_atendimento_e_a_historia_da_troca_diz_de_qual_para_qual()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        var consultas = a.Servico<IConsultasDaRecepcao>();

        (await consultas.AgendamentoAsync(ag))!.Atendimento.Should().Be("Consulta com preventivo");
        (await consultas.FilaAsync(Hoje)).Itens.Should().ContainSingle(x => x.AgendamentoId == ag).Which.Atendimento.Should().Be("Consulta com preventivo",
            "a lista do dia lê o mesmo nome do pop-out");

        (await a.Servico<IServicoDaTrocaDeAtendimento>().TrocarAsync(ag, c.Sem)).Sucesso.Should().BeTrue();

        (await consultas.AgendamentoAsync(ag))!.Atendimento.Should().Be("Consulta sem preventivo", "a troca aparece na hora, sem esperar o pagamento");
        var historia = await a.Servico<IServicoDaHistoriaDoHorario>().LerAsync(ag);
        historia.Select(p => p.Frase).Should().Contain("Atendimento trocado: Consulta com preventivo → Consulta sem preventivo");
        (await TrilhaAsync(a, "titulo.valor")).Should().ContainSingle().Which.Resumo.Should()
            .EndWith("(Troca de atendimento: de Consulta com preventivo para Consulta sem preventivo)", "a mudança da conta diz que veio da troca");
    }

    [FatoComBanco]
    public async Task Horario_sem_tipo_de_atendimento_fica_sem_nome()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        c.A.Relogio.Hoje = Hoje.AddDays(-1);
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Outro, c.Profissional, Hoje, new TimeOnly(10, 0),
            CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta, null));
        c.A.Relogio.Hoje = Hoje;
        r.Sucesso.Should().BeTrue(r.Mensagem);

        (await a.Servico<IConsultasDaRecepcao>().AgendamentoAsync(r.Valor!.AgendamentoId))!.Atendimento.Should().BeNull("sem tipo, o pop-out fica como era");
    }
}
