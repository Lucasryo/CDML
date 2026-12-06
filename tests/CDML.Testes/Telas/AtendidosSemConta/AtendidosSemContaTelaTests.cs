using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>v114: o quadro "Atendido sem conta" lança pela própria linha, com o valor combinado quando a tabela não tem preço.</summary>
public class AtendidosSemContaTelaTests : ContextoDasTelas
{
    private sealed class Falso : IAtendidosSemConta
    {
        public List<AtendidoSemConta> Itens { get; } =
            [new(Guid.NewGuid(), new DateOnly(2026, 11, 28), new TimeOnly(9, 0), "Paciente Fictício", "Dra. Exemplo", "Consulta", null)];
        public List<(Guid Id, decimal? Valor)> Lancados { get; } = [];
        public Task<IReadOnlyList<AtendidoSemConta>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AtendidoSemConta>>([.. Itens]);
        public Task<Resultado> LancarAsync(Guid agendamentoId, decimal? valorCombinado = null, CancellationToken ct = default)
        {
            Lancados.Add((agendamentoId, valorCombinado));
            return Task.FromResult(Resultado.Falha("A tabela do particular não tem preço para este atendimento: informe o valor combinado.", "Valor"));
        }
    }

    [Fact]
    public void Mostra_o_atendido_pede_o_valor_sem_preco_e_diz_a_recusa()
    {
        var falso = new Falso();
        Services.Replace(ServiceDescriptor.Scoped<IAtendidosSemConta>(_ => falso));

        var t = RenderComponent<AtendidosSemContaNaTela>();

        Esperar(t, () => t.FindAll("[data-acao=ver-sem-conta]").Count == 1);
        t.Markup.Should().Contain("sem conta a receber");
        NaFila(t, () => t.Find("[data-acao=ver-sem-conta]").Click());
        Esperar(t, () => t.FindAll("[data-atendido]").Count == 1);
        t.Markup.Should().Contain("Valor combinado de Paciente Fictício");
        // O campo grava ao sair: o botão não nasce desligado, senão o primeiro clique de quem acabou de digitar se perde.
        t.Find("[data-acao=lancar-conta]").HasAttribute("disabled").Should().BeFalse();
        NaFila(t, () => t.Find($"#asc-{falso.Itens[0].AgendamentoId}").Change("150,00"));
        NaFila(t, () => t.Find("[data-acao=lancar-conta]").Click());
        Esperar(t, () => falso.Lancados.Count == 1);
        falso.Lancados[0].Should().Be((falso.Itens[0].AgendamentoId, (decimal?)150m));
        Esperar(t, () => t.Markup.Contains("informe o valor combinado", StringComparison.Ordinal));
    }
}
