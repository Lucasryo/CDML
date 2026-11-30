using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2 (Chefe, pedido da cliente, 30/11/2026): a hora digitada fora dos livres diz, ANTES de confirmar, sobre quem ela cai:
/// "Cai sobre Ana Fictícia às 09:00: vai como encaixe". Vaga, diz que fica horário normal.
/// </summary>
public class AvisoDaHoraDigitadaTests : ContextoDasTelas
{
    public AvisoDaHoraDigitadaTests() => Services.AddSingleton(DispatchProxy.Create<IMarcacaoNaTela, MarcacaoComConflito>());

    public class MarcacaoComConflito : DispatchProxy
    {
        public static ConflitoDeHorario? Conflito { get; set; }

        /// <summary>Quando não nula, cada chamada devolve a próxima tarefa desta fila (para provar a corrida).</summary>
        public static Queue<TaskCompletionSource<ConflitoDeHorario?>>? Respostas { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name == nameof(IMarcacaoNaTela.ConflitoAsync)
            ? Respostas is { Count: > 0 } r ? r.Dequeue().Task : Task.FromResult(Conflito)
            : throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado aqui.");
    }

    private IRenderedComponent<AvisoDaHoraDigitada> Desenhar() => RenderComponent<AvisoDaHoraDigitada>(p => p
        .Add(x => x.ProfissionalId, Guid.NewGuid()).Add(x => x.Data, new DateOnly(2026, 12, 1))
        .Add(x => x.Inicio, new TimeOnly(9, 15)).Add(x => x.DuracaoEmMinutos, 30));

    [Fact]
    public void Sobre_outro_paciente_diz_o_nome_e_a_hora_de_quem_esta_ali()
    {
        MarcacaoComConflito.Conflito = new ConflitoDeHorario("Cai sobre Ana Fictícia às 09:00");
        var t = Desenhar();
        Esperar(t, () => t.FindAll("[data-conflito]").Count == 1);
        t.Find("[data-conflito]").TextContent.Should().Be("Cai sobre Ana Fictícia às 09:00: vai como encaixe.");
    }

    /// <summary>
    /// Revisão da Qualidade do 47040b52: a resposta de uma hora ANTERIOR que volta depois da resposta da hora nova não sobrescreve
    /// o aviso. Prova do contrário: com a atribuição antes da conferência, a resposta velha vence e o teste reprova.
    /// </summary>
    [Fact]
    public void A_resposta_de_uma_hora_anterior_nao_sobrescreve_o_aviso()
    {
        var primeira = new TaskCompletionSource<ConflitoDeHorario?>();
        var segunda = new TaskCompletionSource<ConflitoDeHorario?>();
        MarcacaoComConflito.Respostas = new([primeira, segunda]);
        try
        {
            var t = Desenhar();
            t.SetParametersAndRender(p => p.Add(x => x.Inicio, new TimeOnly(10, 45)));
            segunda.SetResult(null);   // a hora nova (10:45) está vaga
            Esperar(t, () => t.FindAll("[data-hora-digitada]").Count == 1);
            primeira.SetResult(new ConflitoDeHorario("Cai sobre Ana Fictícia às 09:00"));   // a resposta velha (09:15) chega depois
            t.FindAll("[data-conflito]").Should().BeEmpty("a resposta da hora anterior não vale mais");
            t.Find("[data-hora-digitada]").TextContent.Should().Contain("fica horário normal");
        }
        finally
        {
            MarcacaoComConflito.Respostas = null;
        }
    }

    [Fact]
    public void Vaga_diz_que_fica_horario_normal()
    {
        MarcacaoComConflito.Conflito = null;
        var t = Desenhar();
        Esperar(t, () => t.FindAll("[data-hora-digitada]").Count == 1);
        t.FindAll("[data-conflito]").Should().BeEmpty();
        t.Find("[data-hora-digitada]").TextContent.Should().Contain("fica horário normal");
    }
}
