using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Evolucoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// UX 7: "Salvar modelo" é botão de enviar (sem OnClick, o Botao não se marca ocupado). Duplo clique ou Enter duas vezes enquanto o
/// primeiro ainda grava não chama o motor duas vezes; o arco aparece só enquanto grava. Dados fictícios.
/// </summary>
public class ModeloDaEvolucaoNoCampoTelaTests : ContextoDasTelas
{
    private sealed class SalvarQueDemora : IEvolucoesNaTela
    {
        public int Chamadas { get; private set; }

        public TaskCompletionSource<ModeloSalvoNaTela> Resposta { get; } = new();

        public Task<ModeloSalvoNaTela> SalvarComoModeloAsync(Guid atendimentoId, ModeloDaEvolucaoInformado modelo, CancellationToken ct = default)
        {
            Chamadas++;
            return Resposta.Task;
        }

        public Task<EvolucoesNaTela> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ImpressaoNaTela> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<UltimaNaTela> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ModeloProntoNaTela> UsarModeloAsync(Guid atendimentoId, Guid modeloId, CancellationToken ct = default) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Enviar_duas_vezes_enquanto_grava_chama_o_motor_uma_vez_so()
    {
        var falso = new SalvarQueDemora();
        Services.AddSingleton<IEvolucoesNaTela>(falso);
        var t = RenderComponent<ModeloDaEvolucaoNoCampo>(p => p.Add(x => x.AtendimentoId, Guid.NewGuid()).Add(x => x.Texto, "Retorno: dor ___ melhor."));

        t.Find("[data-acao=salvar-modelo-da-evolucao]").Click();
        t.Find("#at-texto-modelo-nome").Input("Retorno fictício");
        t.Find("[data-form-modelo-da-evolucao]").Submit();
        t.Find("[data-form-modelo-da-evolucao]").Submit();

        falso.Chamadas.Should().Be(1, "o segundo envio chega com o primeiro ainda gravando");
        t.Find("[data-acao=confirmar-modelo-da-evolucao]").GetAttribute("data-estado").Should().Be("gravando");

        await t.InvokeAsync(() => falso.Resposta.SetResult(new ModeloSalvoNaTela(ResultadoDaAcao.Recusado("Recusa fictícia."), null)));
        t.WaitForAssertion(() => t.Find("[data-acao=confirmar-modelo-da-evolucao]").GetAttribute("data-estado").Should().BeNull("gravou: o botão volta"));
        t.Find("[data-erro-campo]").TextContent.Should().Contain("Recusa fictícia.");
    }
}
