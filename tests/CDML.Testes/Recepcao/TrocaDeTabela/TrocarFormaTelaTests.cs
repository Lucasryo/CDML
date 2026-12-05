using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca passa a valer a qualquer instante, sem o chegou ou após o chegou"): o pop-out "Trocar
/// particular ou convênio", sobre o motor e os dados fictícios da prévia (o "Cartão Fictício Mais" é convênio sem ANS, com tabela
/// própria). Antes de confirmar, a tela mostra de quanto para quanto; antes da chegada não pede motivo; depois, pede.
/// </summary>
public class TrocarFormaTelaTests : ContextoDasTelas
{
    /// <summary>O convênio sem ANS da prévia (BalcaoDaPrevia.CartaoSemAns): consulta a R$ 173,00 pela tabela dele.</summary>
    private const string CartaoSemAns = "Cartão Fictício Mais";

    private DateOnly Hoje => Services.GetRequiredService<IRelogio>().Hoje;

    private async Task<IReadOnlyList<AgendamentoNaTela>> FilaAsync() => (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Hoje)).Itens;

    private async Task<(IReadOnlyList<ConvenioDaRecepcao> Todos, ConvenioDaRecepcao Cartao)> ConveniosAsync()
    {
        var todos = await Services.GetRequiredService<IPacientesNaTela>().ConveniosAsync();
        return (todos, todos.Single(c => c.Nome == CartaoSemAns));
    }

    /// <summary>Uma linha particular da prévia cujo atendimento tem preço na tabela do cartão (a prévia do motor diz), na situação pedida.</summary>
    private async Task<AgendamentoNaTela> ComPrecoNoCartaoAsync(Guid cartao, Func<AgendamentoNaTela, bool> situacao)
    {
        var servico = Services.GetRequiredService<IAgendaNaTela>();
        foreach (var a in (await FilaAsync()).Where(a => situacao(a) && a.Particular && a.TabelaDoConvenioId is null))
        {
            if ((await servico.PreverTrocaDeFormaAsync(a.AgendamentoId, cartao)).Previa is { ValorPara: not null }) return a;
        }

        throw new InvalidOperationException("A prévia não tem particular com preço na tabela do cartão nesta situação.");
    }

    /// <summary>Uma linha particular da prévia sem preço na tabela do cartão: a prévia pede o valor combinado.</summary>
    private async Task<AgendamentoNaTela?> SemPrecoNoCartaoAsync(Guid cartao)
    {
        var servico = Services.GetRequiredService<IAgendaNaTela>();
        foreach (var a in (await FilaAsync()).Where(a => a.Aberto && a.Particular && a.TabelaDoConvenioId is null))
        {
            if ((await servico.PreverTrocaDeFormaAsync(a.AgendamentoId, cartao)).Previa is { PedeValor: true }) return a;
        }

        return null;
    }

    private static void Escolher(IRenderedComponent<TrocarFormaDoAtendimento> t, string nome)
    {
        NaFila(t, () => t.Find("#fd-forma").Click());
        Esperar(t, () => t.FindAll("[role=option]").Count > 0);
        NaFila(t, () => t.FindAll("[role=option]").First(o => o.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
    }

    [Fact]
    public async Task Antes_da_chegada_mostra_de_quanto_para_quanto_e_troca_sem_motivo_e_sem_registrar_chegada()
    {
        var (convenios, cartao) = await ConveniosAsync();
        var alvo = await ComPrecoNoCartaoAsync(cartao.ConvenioId, a => a.Aberto);
        var feitos = 0;
        var t = RenderComponent<TrocarFormaDoAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.Convenios, convenios).Add(x => x.OnFeito, () => feitos++));

        t.Find("[data-acao=confirmar-forma]").HasAttribute("disabled").Should().BeTrue("sem escolher a forma não há o que confirmar");
        t.Markup.Should().Contain("Escolha para o que passa a ser", "o botão principal travado diz por quê");
        t.FindAll("#fd-motivo").Should().BeEmpty("antes da chegada é ato comum da recepção: não pede motivo");
        Escolher(t, CartaoSemAns);
        Esperar(t, () => t.FindAll("[data-previa-da-forma]").Count == 1);
        t.Find("[data-valor-da-forma]").TextContent.Should().Contain("de ").And.Contain("para ").And.Contain("R$");
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).TabelaDoConvenioId.Should().BeNull("a prévia não grava");

        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        Esperar(t, () => feitos == 1);
        var depois = (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId);
        (depois.TabelaDoConvenioId, depois.ConvenioId, depois.Situacao).Should().Be(((Guid?)cartao.ConvenioId, (Guid?)null, alvo.Situacao), "troca a forma e não registra chegada");
    }

    [Fact]
    public async Task Depois_da_chegada_pede_o_motivo_e_sem_ele_nada_grava()
    {
        var (convenios, cartao) = await ConveniosAsync();
        var alvo = await ComPrecoNoCartaoAsync(cartao.ConvenioId, a => a.Situacao == SituacaoDoAgendamento.Chegou);
        var feitos = 0;
        var t = RenderComponent<TrocarFormaDoAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.Convenios, convenios).Add(x => x.OnFeito, () => feitos++));

        t.FindAll("#fd-motivo").Should().ContainSingle("depois da chegada o motivo fica na trilha");
        Escolher(t, CartaoSemAns);
        Esperar(t, () => t.FindAll("[data-previa-da-forma]").Count == 1 || t.FindAll("[data-recusa-da-previa]").Count == 1);
        t.FindAll("[data-recusa-da-previa]").Should().BeEmpty("o particular que chegou pode passar para a tabela do cartão");
        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        Esperar(t, () => t.Markup.Contains("Diga o motivo da troca"));
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).TabelaDoConvenioId.Should().BeNull("sem motivo nada grava");

        t.Find("#fd-motivo").Input("Marcado na forma errada no balcão");
        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        Esperar(t, () => feitos == 1);
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).TabelaDoConvenioId.Should().Be(cartao.ConvenioId);
    }

    /// <summary>
    /// v114 (junção com o Financeiro): a tabela nova não tem preço para o atendimento. O pop-out pede o valor combinado e refaz a
    /// prévia com ele ("de … para R$ 150,00"); a troca grava com esse valor.
    /// </summary>
    [Fact]
    public async Task Sem_preco_na_tabela_nova_pede_o_valor_combinado_e_a_previa_usa_o_valor()
    {
        var (convenios, cartao) = await ConveniosAsync();
        var alvo = await SemPrecoNoCartaoAsync(cartao.ConvenioId);
        alvo.Should().NotBeNull("a prévia tem particular marcado sem preço na tabela do cartão (o caso que pede o valor)");
        var feitos = 0;
        var t = RenderComponent<TrocarFormaDoAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.Convenios, convenios).Add(x => x.OnFeito, () => feitos++));

        t.FindAll("#fd-valor").Should().BeEmpty("antes de escolher, nada a perguntar");
        Escolher(t, CartaoSemAns);
        Esperar(t, () => t.FindAll("#fd-valor").Count == 1);
        NaFila(t, () => t.Find("#fd-valor").Change("150,00"));
        Esperar(t, () => t.FindAll("[data-valor-da-forma]").Count == 1 && t.Find("[data-valor-da-forma]").TextContent.Contains("150,00", StringComparison.Ordinal));

        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        Esperar(t, () => feitos == 1);
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo!.AgendamentoId).TabelaDoConvenioId.Should().Be(cartao.ConvenioId);
    }

    /// <summary>
    /// Revisão da Qualidade: a linha da tela estava velha (marcado) e o paciente já chegou. O motor pede o motivo; o campo aparece
    /// com o erro, em vez de o botão voltar sem dizer nada.
    /// </summary>
    [Fact]
    public async Task Com_a_linha_velha_o_motivo_que_o_motor_pede_aparece_na_tela()
    {
        var (convenios, cartao) = await ConveniosAsync();
        var chegou = await ComPrecoNoCartaoAsync(cartao.ConvenioId, a => a.Situacao == SituacaoDoAgendamento.Chegou);
        var velha = chegou with { Situacao = SituacaoDoAgendamento.Agendado };
        var feitos = 0;
        var t = RenderComponent<TrocarFormaDoAtendimento>(p => p.Add(x => x.Agendamento, velha).Add(x => x.Convenios, convenios).Add(x => x.OnFeito, () => feitos++));

        t.FindAll("#fd-motivo").Should().BeEmpty("pelo retrato da tela, ainda não chegou");
        Escolher(t, CartaoSemAns);
        Esperar(t, () => t.FindAll("[data-previa-da-forma]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        Esperar(t, () => t.FindAll("#fd-motivo").Count == 1);
        t.Markup.Should().Contain("Diga o motivo");
        feitos.Should().Be(0);

        t.Find("#fd-motivo").Input("Marcado na forma errada no balcão");
        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        Esperar(t, () => feitos == 1);
    }

    /// <summary>O convênio sem ANS é particular pela tabela dele: a lista "Passa a ser" tira a forma de agora, não o "Particular".</summary>
    [Fact]
    public async Task A_lista_tira_a_forma_de_agora_tambem_de_quem_vai_pela_tabela_do_convenio_sem_ANS()
    {
        var (cartao, operadora) = (Guid.NewGuid(), Guid.NewGuid());
        IReadOnlyList<ConvenioDaRecepcao> convenios = [new(cartao, "Cartão Fictício Mais", EhOperadoraAns: false), new(operadora, "Convênio Fictício Norte")];
        var marcado = (await FilaAsync())[0] with { Situacao = SituacaoDoAgendamento.Agendado, ConvenioId = null, TabelaDoConvenioId = null };

        List<string> Opcoes(AgendamentoNaTela alvo)
        {
            var t = RenderComponent<TrocarFormaDoAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.Convenios, convenios));
            NaFila(t, () => t.Find("#fd-forma").Click());
            Esperar(t, () => t.FindAll("[role=option]").Count > 0);
            return [.. t.FindAll("[role=option]").Select(o => o.TextContent)];
        }

        Opcoes(marcado).Should().Contain(o => o.Contains("Cartão Fictício Mais")).And.Contain(o => o.Contains("Convênio Fictício Norte"))
            .And.NotContain(o => o.Contains("Particular") && !o.Contains("Cartão"), "já é particular");
        Opcoes(marcado with { AgendamentoId = Guid.NewGuid(), TabelaDoConvenioId = cartao }).Should()
            .Contain(o => o.Contains("Particular"), "quem vai pela tabela do cartão pode voltar ao particular")
            .And.Contain(o => o.Contains("Convênio Fictício Norte")).And.NotContain(o => o.Contains("Cartão Fictício Mais"), "é a forma de agora");
    }

    [Fact]
    public async Task A_acao_cabe_em_toda_situacao_viva_e_nao_no_que_acabou_nem_com_guia_criada()
    {
        var modelo = (await FilaAsync())[0] with { Guia = GuiaDoAtendimento.NaoSeAplica };
        foreach (var viva in new[] { SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.EmAtendimento, SituacaoDoAgendamento.Atendido })
        {
            TrocaDeFormaNaTela.Cabe(modelo with { Situacao = viva }).Should().BeTrue($"{viva} é situação viva");
        }

        TrocaDeFormaNaTela.Cabe(modelo with { Situacao = SituacaoDoAgendamento.Cancelado }).Should().BeFalse();
        TrocaDeFormaNaTela.Cabe(modelo with { Situacao = SituacaoDoAgendamento.Faltou }).Should().BeFalse();
        TrocaDeFormaNaTela.Cabe(modelo with { Situacao = SituacaoDoAgendamento.Atendido, Guia = GuiaDoAtendimento.Enviada }).Should().BeFalse("com guia criada, segue o faturamento");
        (TrocaDeFormaNaTela.FormaDeHoje(modelo with { ConvenioId = null, TabelaDoConvenioId = null, Convenio = null }),
                TrocaDeFormaNaTela.FormaDeHoje(modelo with { Convenio = "Particular · Cartão Fictício Mais" }), TrocaDeFormaNaTela.FormaDeHoje(modelo with { Convenio = "Convênio Fictício Norte" }))
            .Should().Be(("Particular", "Cartão Fictício Mais", "Convênio Fictício Norte"));
        (TrocaDeFormaNaTela.PedeMotivo(modelo with { Situacao = SituacaoDoAgendamento.Confirmado }), TrocaDeFormaNaTela.PedeMotivo(modelo with { Situacao = SituacaoDoAgendamento.EmAtendimento }))
            .Should().Be((false, true));
    }
}
