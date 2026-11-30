using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v97 (Chefe, 30/11/2026): o robô dos Kits em 1024 contou os botões de atender com o Meu dia ainda carregando e concluiu "sem
/// paciente" (CI do #300). O Meu dia ganha um marcador oculto, <c>data-meu-dia-lido</c>, que só existe depois que a leitura do dia
/// terminou: "pronto" ou "falha". Nunca enquanto carrega. Os robôs esperam por ele (Ajuda.MeuDiaLidoAsync).
/// </summary>
public class MeuDiaLidoTests : ContextoDasTelas
{
    public MeuDiaLidoTests()
    {
        ConsultorioQueEspera.Fila = new TaskCompletionSource<FilaDoConsultorio>(TaskCreationOptions.RunContinuationsAsynchronously);
        Services.AddSingleton(DispatchProxy.Create<IConsultorioNaTela, ConsultorioQueEspera>());
        VerComoProfissional();
    }

    /// <summary>A fila do consultório só chega quando o teste solta (como uma leitura que espera a vez no banco).</summary>
    public class ConsultorioQueEspera : DispatchProxy
    {
        public static TaskCompletionSource<FilaDoConsultorio> Fila { get; set; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IConsultorioNaTela.FilaAsync) => Fila.Task,
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };
    }

    private static FilaDoConsultorio FilaVazia() => new(true, Guid.NewGuid(), "Dra. Exemplo", new DateOnly(2026, 11, 12), []);

    [Fact]
    public void O_marcador_so_aparece_depois_que_a_leitura_do_dia_termina()
    {
        var t = RenderComponent<MeuDia>();
        t.FindAll("[data-meu-dia-lido]").Should().BeEmpty("enquanto a fila não chega, o robô não pode concluir nada");
        t.Markup.Should().Contain("Carregando o seu dia");

        ConsultorioQueEspera.Fila.SetResult(FilaVazia());

        Esperar(t, () => t.FindAll("[data-meu-dia-lido]").Count == 1);
        t.Find("[data-meu-dia-lido]").GetAttribute("data-meu-dia-lido").Should().Be("pronto");
        t.Find("[data-meu-dia-lido]").HasAttribute("hidden").Should().BeTrue("é só para os robôs; a pessoa não vê");
    }

    [Fact]
    public void Na_falha_o_marcador_diz_falha()
    {
        var t = RenderComponent<MeuDia>();
        ConsultorioQueEspera.Fila.SetException(new InvalidOperationException("banco fora (fictício)"));

        Esperar(t, () => t.FindAll("[data-meu-dia-lido]").Count == 1);
        t.Find("[data-meu-dia-lido]").GetAttribute("data-meu-dia-lido").Should().Be("falha");
    }
}
