using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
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
        var venda = await pacotes.VenderAsync(new VendaDePacote(c.Paciente, noCatalogo.Valor, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)));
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
    public async Task Com_o_pacote_vencido_usar_de_novo_recusa_e_a_conta_fica()
    {
        var (c, id) = await AtendidoNoPacoteAsync();
        await using var a = c.A;
        var uso = a.Servico<IUsoDoPacoteNoAtendimento>();
        (await uso.NaoUsarAsync(id, "Cobrar à parte (fictício)")).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = new DateOnly(2026, 11, 18).AddDays(200);

        (await uso.EstadoAsync(id)).PodeVoltar.Should().BeFalse();
        var volta = await uso.UsarDeNovoAsync(id);
        volta.Sucesso.Should().BeFalse();
        volta.Mensagem.Should().Contain("cobre mais");
        (await ContaUnicaAsync(a, id)).Should().Be((280m, 0m));
    }

    [FatoComBanco]
    public async Task Sessao_ja_repassada_sai_como_ajuste_ao_nao_usar_o_pacote()
    {
        var (c, id) = await AtendidoNoPacoteAsync();
        await using var a = c.A;
        ComoGestora(a);
        var repasses = a.Servico<IServicoDeRepasses>();
        var regra = await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, null, TipoDeRepasse.ValorFixo, 40m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Delta", CDML.Dominio.Cadastros.TipoDeContraparte.Profissional);
        var fechou = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, new DateOnly(2026, 12, 10), quemRecebe));
        fechou.Sucesso.Should().BeTrue(fechou.Mensagem);
        var repassado = await a.Banco().Set<ItemDaProducaoNoFechamento>().AsNoTracking().Where(i => i.AgendamentoId == id).SumAsync(i => i.Valor);
        repassado.Should().Be(40m);
        // Novembro segue aberto no financeiro: só o repasse fechou.
        ComoRecepcao(a);
        var r = await a.Servico<IUsoDoPacoteNoAtendimento>().NaoUsarAsync(id, "Cobrar à parte (fictício)");

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await a.Banco().Set<AjusteDeRepasse>().AsNoTracking().SingleAsync()).Valor.Should().Be(-40m);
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

    /// <summary>
    /// v117 (Chefe, LQ2): a recepção perdeu o Ajustar valor e, com ele, o único jeito de não usar o pacote. Agora a ação é da linha,
    /// com a permissão de AGENDAR: sem o Ajustar valor ela funciona; sem o Agendar, recusa. A linha passa a dizer "sem o pacote".
    /// </summary>
    [FatoComBanco]
    public async Task Nao_usar_o_pacote_pede_a_permissao_de_agendar_e_nao_a_de_ajustar_valor()
    {
        var (c, id) = await AtendidoNoPacoteAsync();
        await using var a = c.A;
        var recepcao = PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, a.Servico<CatalogoDePermissoes>())
            .Where(p => p != PermissoesDaRecepcao.AjustarValorDoAtendimento).ToList();
        recepcao.Should().Contain(PermissoesDaRecepcao.Agendar);
        a.Usuario.Entrar("Joana Recepção", [.. recepcao.Where(p => p != PermissoesDaRecepcao.Agendar)], Guid.NewGuid());
        var uso = a.Servico<IUsoDoPacoteNoAtendimento>();
        (await uso.EstadoAsync(id)).Cobre.Should().BeNull("sem agendar, a linha não oferece a ação");
        (await uso.NaoUsarAsync(id, "Cobrar à parte (fictício)")).Sucesso.Should().BeFalse();

        a.Usuario.Entrar("Joana Recepção", [.. recepcao], Guid.NewGuid());
        (await uso.EstadoAsync(id)).Cobre.Should().Be("Consultas · 5");
        var r = await uso.NaoUsarAsync(id, "Cobrar à parte (fictício)");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await SessoesVivasAsync(c, id)).Should().Be(0);
        var linha = (await a.Servico<IConsultasDaRecepcao>().AgendamentoAsync(id))!;
        (linha.SemPacote, linha.Pacote).Should().Be((true, (string?)null), "a linha oferece \"Usar o pacote de novo\"");
        (await uso.UsarDeNovoAsync(id)).Sucesso.Should().BeTrue();
        (await SessoesVivasAsync(c, id)).Should().Be(1);
    }
}
