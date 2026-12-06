using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.SemPacote;

/// <summary>v114: "Não usar o pacote neste atendimento" devolve a sessão, cria a conta pela tabela, libera o ajuste e volta atrás.</summary>
public class SemPacoteNoBancoTests
{
    private static async Task<(Cenario C, Guid Id)> AtendidoNoPacoteAsync()
    {
        var c = await CenarioAsync();
        ComoGestora(c.A);
        var pacotes = c.A.Servico<IServicoDePacotes>();
        var noCatalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 5", TipoDeAgendamento.Consulta, null, 5, 900m, 90));
        noCatalogo.Sucesso.Should().BeTrue(noCatalogo.Mensagem);
        var venda = await pacotes.VenderAsync(new VendaDePacote(c.Paciente, noCatalogo.Valor));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        ComoRecepcao(c.A);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        (await c.A.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id)).Sucesso.Should().BeTrue();
        return (c, id);
    }

    private static Task<int> SessoesVivasAsync(Cenario c, Guid id) => c.A.Banco().Set<ConsumoDePacote>().CountAsync(x => x.AgendamentoId == id && x.DevolvidoEm == null);

    [FatoComBanco]
    public async Task Nao_usar_devolve_a_sessao_cria_a_conta_e_o_ajuste_passa_a_valer_e_usar_de_novo_desfaz()
    {
        var (c, id) = await AtendidoNoPacoteAsync();
        await using var a = c.A;
        (await SessoesVivasAsync(c, id)).Should().Be(1);
        var uso = a.Servico<IUsoDoPacoteNoAtendimento>();
        (await uso.EstadoAsync(id)).Cobre.Should().Be("Consultas · 5");

        var r = await uso.NaoUsarAsync(id, "Cobrar à parte (fictício)");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await SessoesVivasAsync(c, id)).Should().Be(0);
        (await ContaUnicaAsync(a, id)).Should().Be((280m, 0m));
        ComoRecepcao(a);
        var ajuste = await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(id, 250m, MotivoDoAjusteDeValor.Desconto, "Combinado (fictício)");
        ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);

        var volta = await uso.UsarDeNovoAsync(id);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        (await SessoesVivasAsync(c, id)).Should().Be(1);
        (await ContasAsync(a, id)).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Com_a_conta_avulsa_recebida_nao_volta_ao_pacote()
    {
        var (c, id) = await AtendidoNoPacoteAsync();
        await using var a = c.A;
        var uso = a.Servico<IUsoDoPacoteNoAtendimento>();
        (await uso.NaoUsarAsync(id, "Cobrar à parte (fictício)")).Sucesso.Should().BeTrue();
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 280m));

        (await uso.EstadoAsync(id)).PodeVoltar.Should().BeFalse();
        var volta = await uso.UsarDeNovoAsync(id);
        volta.Sucesso.Should().BeFalse();
        volta.Mensagem.Should().Contain("devolva o recebimento");
        (await SessoesVivasAsync(c, id)).Should().Be(0);
    }
}
