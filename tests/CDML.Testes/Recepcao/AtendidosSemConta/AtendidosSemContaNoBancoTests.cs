using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>v114 (uso real, 05/12/2026): o particular atendido sem conta ganha a conta na conclusão, e o que já passou aparece e se lança.</summary>
public class AtendidosSemContaNoBancoTests
{
    /// <summary>Simula o horário que ficou sem conta: a que existia sai e solta a chave (nada se apaga).</summary>
    private static async Task TirarAContaAsync(AmbienteComBanco a, Guid id, bool soltarAChave = true)
    {
        var banco = a.Banco();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        var titulo = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave);
        titulo.Cancelar("Teste fictício", new CDML.Dominio.Financeiro.Autor(null, "Teste"), DateTimeOffset.UtcNow);
        if (soltarAChave) titulo.LiberarChaveDeOrigem();
        await banco.SaveChangesAsync();
    }

    private static Task<int> ContasAtivasAsync(AmbienteComBanco a, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        return a.Banco().Set<Titulo>().AsNoTracking().CountAsync(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null);
    }

    [FatoComBanco]
    public async Task A_conclusao_lanca_a_conta_que_faltava_e_o_que_ja_passou_aparece_e_se_lanca()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoRecepcao(a);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await TirarAContaAsync(a, id);
        (await ContasAtivasAsync(a, id)).Should().Be(0);

        var atendido = await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        (await ContasAtivasAsync(a, id)).Should().Be(1, "a conclusão é a última hora de a conta nascer sozinha");

        ComoGestora(a);
        var servico = a.Servico<IAtendidosSemConta>();
        (await servico.ListarAsync()).Should().BeEmpty();
        await TirarAContaAsync(a, id);
        var item = (await servico.ListarAsync()).Should().ContainSingle().Which;
        item.AgendamentoId.Should().Be(id);
        item.Valor.Should().BePositive();

        ComoRecepcao(a);
        (await a.Servico<IAtendidosSemConta>().LancarAsync(id)).Sucesso.Should().BeFalse("lançar conta pede a permissão do financeiro");
        ComoGestora(a);
        var lancada = await a.Servico<IAtendidosSemConta>().LancarAsync(id);
        lancada.Sucesso.Should().BeTrue(lancada.Mensagem);
        (await ContasAtivasAsync(a, id)).Should().Be(1);
        (await a.Servico<IAtendidosSemConta>().ListarAsync()).Should().BeEmpty();
        (await a.Servico<IAtendidosSemConta>().LancarAsync(id)).Sucesso.Should().BeFalse();

        await TirarAContaAsync(a, id, soltarAChave: false);
        (await a.Servico<IAtendidosSemConta>().ListarAsync()).Should().BeEmpty("a conta cancelada à mão é decisão de quem cancelou");
    }

    /// <summary>
    /// DX 11: a lista lê a tabela de preços e os procedimentos UMA vez. O resultado tem de ser o mesmo do caminho do atendimento
    /// sozinho (PrecoDoAgendamentoAsync + ValorDaTabelaAsync), com vários tipos, vigências (a vigente no dia vence a antiga e a futura
    /// não vale) e a tabela de um convênio sem ANS.
    /// </summary>
    [FatoComBanco]
    public async Task A_lista_le_os_precos_de_uma_vez_e_da_o_mesmo_valor_do_atendimento_sozinho()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoGestora(a);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório (reajuste)", 310m, Hoje.AddDays(-10)),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório (futuro)", 999m, Hoje.AddDays(30)),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Retorno, null, null, "Retorno em consultório", 120m, new DateOnly(2026, 1, 1)),
                 })
        {
            var r = await tabela.IncluirPrecoAsync(p);
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        ComoRecepcao(a);
        async Task<Guid> AtenderAsync(TipoDeAgendamento tipo, Guid? convenio, int hora)
        {
            a.Relogio.Hora = new TimeOnly(hora, 0); // o relógio falso para às 10h: marcar às 9h "já passou". Cada atendimento na sua hora.
            var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0), tipo, convenio));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            var id = r.Valor!.AgendamentoId;
            await ChegarAsync(c, id);
            var feito = await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
            feito.Sucesso.Should().BeTrue(feito.Mensagem);
            await TirarAContaAsync(a, id);
            return id;
        }

        var consulta = await AtenderAsync(TipoDeAgendamento.Consulta, null, 9);
        var retorno = await AtenderAsync(TipoDeAgendamento.Retorno, null, 10);
        var assistencia = await AtenderAsync(TipoDeAgendamento.Consulta, c.Assistencia, 11);

        ComoGestora(a);
        var lista = await a.Servico<IAtendidosSemConta>().ListarAsync();
        lista.Select(x => x.AgendamentoId).Should().Equal(consulta, retorno, assistencia);
        lista.Single(x => x.AgendamentoId == consulta).Valor.Should().Be(310m, "a vigência mais recente até o dia vence; a futura não vale");
        lista.Single(x => x.AgendamentoId == retorno).Valor.Should().Be(120m);

        var dados = a.Servico<IDadosDoFinanceiro>();
        foreach (var item in lista)
        {
            var ag = await LerAsync(a, item.AgendamentoId);
            var preco = await ContaDoAgendamento.PrecoDoAgendamentoAsync(dados, ag);
            item.Valor.Should().Be(await ContaDoAgendamento.ValorDaTabelaAsync(dados, ag, preco, default), "a lista e o atendimento sozinho dão o mesmo valor");
            item.Atendimento.Should().Be(preco?.Descricao ?? Agendamento.Rotulo(ag.Tipo));
        }
    }
}
