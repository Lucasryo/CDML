using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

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
        Services.AddScoped<IAtendidosSemConta>(_ => falso);

        var t = RenderComponent<AtendidosSemContaNaTela>();

        Esperar(t, () => t.FindAll("[data-atendido]").Count == 1);
        t.Markup.Should().Contain("Atendido sem conta (1)").And.Contain("Valor combinado");
        NaFila(t, () => t.Find("[data-acao=lancar-conta]").Click());
        Esperar(t, () => t.FindAll("[data-recusa]").Count == 1);
        falso.Lancados.Should().ContainSingle().Which.Id.Should().Be(falso.Itens[0].AgendamentoId);
    }
}
