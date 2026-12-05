using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// Qualidade (revisão de dd2c87bd, N2): no "Trocar particular ou convênio", quem digita o valor combinado e clica direto em "Trocar"
/// (a prévia ainda relendo) troca num clique só, pelo valor digitado: o campo não some durante a leitura e o botão espera a prévia
/// nova. A prévia aqui só chega quando o teste solta. Prova negativa: com o campo escondido durante a leitura, o primeiro Should cai.
/// </summary>
public class ValorCombinadoEnquantoLeTelaTests : ContextoDasTelas
{
    private static readonly Guid Cartao = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public ValorCombinadoEnquantoLeTelaTests()
    {
        AgendaQueEspera.Previas.Clear();
        AgendaQueEspera.Trocas.Clear();
        Services.AddSingleton(DispatchProxy.Create<IAgendaNaTela, AgendaQueEspera>());
    }

    /// <summary>As prévias saem em ordem, cada uma quando o teste solta; a troca guarda o valor que recebeu.</summary>
    public class AgendaQueEspera : DispatchProxy
    {
        public static Queue<TaskCompletionSource<PreviaDaFormaNaTela>> Previas { get; } = new();
        public static List<decimal?> Trocas { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IAgendaNaTela.PreverTrocaDeFormaAsync) => Previas.Dequeue().Task,
            nameof(IAgendaNaTela.TrocarFormaAsync) => Trocou((decimal?)args![3]),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };

        private static Task<ResultadoDaAcao> Trocou(decimal? valor)
        {
            Trocas.Add(valor);
            return Task.FromResult(ResultadoDaAcao.Feito("Trocado."));
        }
    }

    private static PreviaDaFormaNaTela Previa(decimal? valor) =>
        new(new PreviaDaForma("particular", "Cartão Fictício Sem Preço", 280m, valor, 0m, valor ?? 0m, 0m, PedeValor: true, null), null);

    private static TaskCompletionSource<PreviaDaFormaNaTela> Proxima()
    {
        var p = new TaskCompletionSource<PreviaDaFormaNaTela>(TaskCreationOptions.RunContinuationsAsynchronously);
        AgendaQueEspera.Previas.Enqueue(p);
        return p;
    }

    [Fact]
    public void Quem_digita_o_valor_e_clica_direto_em_Trocar_troca_num_clique_pelo_valor_digitado()
    {
        var a = new AgendamentoNaTela(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictícia", null, Guid.NewGuid(), "Dra. Fictícia", new DateOnly(2026, 11, 18),
            new TimeOnly(10, 0), new TimeOnly(10, 30), TipoDeAgendamento.Consulta, null, null, false, SituacaoDoAgendamento.Agendado,
            null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);
        var feitos = 0;
        var primeira = Proxima();
        var t = RenderComponent<TrocarFormaDoAtendimento>(p => p.Add(x => x.Agendamento, a)
            .Add(x => x.Convenios, [new ConvenioDaRecepcao(Cartao, "Cartão Fictício Sem Preço", false)]).Add(x => x.OnFeito, () => feitos++));
        NaFila(t, () => t.Find("#fd-forma").Click());
        Esperar(t, () => t.FindAll("[role=option]").Count > 0);
        NaFila(t, () => t.FindAll("[role=option]").First(o => o.TextContent.Contains("Sem Preço", StringComparison.Ordinal)).Click());
        primeira.SetResult(Previa(null));
        Esperar(t, () => t.FindAll("#fd-valor").Count == 1);

        var segunda = Proxima();
        NaFila(t, () => t.Find("#fd-valor").Change("160,00"));
        Esperar(t, () => t.FindAll("[data-previa-da-forma]").Count == 0); // relendo
        t.FindAll("#fd-valor").Should().ContainSingle("o campo fica enquanto a prévia é relida");
        t.Find("[data-acao=confirmar-forma]").HasAttribute("disabled").Should().BeFalse("o botão espera a prévia nova, sem pedir outro clique");
        NaFila(t, () => t.Find("[data-acao=confirmar-forma]").Click());
        AgendaQueEspera.Trocas.Should().BeEmpty("a troca espera a prévia do valor novo");

        segunda.SetResult(Previa(160m));
        Esperar(t, () => feitos == 1);
        AgendaQueEspera.Trocas.Should().Equal(160m);
    }
}
