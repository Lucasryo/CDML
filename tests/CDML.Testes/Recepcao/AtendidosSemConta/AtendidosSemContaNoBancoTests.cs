using CDML.Aplicacao.Recepcao;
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
}
