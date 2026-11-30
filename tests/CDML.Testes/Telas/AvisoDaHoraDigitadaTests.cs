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

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name == nameof(IMarcacaoNaTela.ConflitoAsync)
            ? Task.FromResult(Conflito)
            : throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado aqui.");
    }

    private IRenderedComponent<AvisoDaHoraDigitada> Desenhar() => RenderComponent<AvisoDaHoraDigitada>(p => p
        .Add(x => x.ProfissionalId, Guid.NewGuid()).Add(x => x.Data, new DateOnly(2026, 12, 1))
        .Add(x => x.Inicio, new TimeOnly(9, 15)).Add(x => x.DuracaoEmMinutos, 30));

    [Fact]
    public void Sobre_outro_paciente_diz_o_nome_e_a_hora_de_quem_esta_ali()
    {
        MarcacaoComConflito.Conflito = new ConflitoDeHorario("Ana Fictícia", new TimeOnly(9, 0));
        var t = Desenhar();
        Esperar(t, () => t.FindAll("[data-conflito]").Count == 1);
        t.Find("[data-conflito]").TextContent.Should().Be("Cai sobre Ana Fictícia às 09:00: vai como encaixe.");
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
