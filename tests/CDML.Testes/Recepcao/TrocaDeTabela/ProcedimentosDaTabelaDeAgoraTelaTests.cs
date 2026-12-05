using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// Qualidade (revisão de dd2c87bd, N3): a recepção trocou a forma com o atendimento aberto; o médico escolhe da lista velha e o motor
/// recusa ("da tabela deste atendimento"). A lista é relida da tabela de agora, sem recarregar a página, e a recusa fica à vista.
/// Prova negativa: sem reler depois da recusa, a lista continua a velha e o teste cai.
/// </summary>
public class ProcedimentosDaTabelaDeAgoraTelaTests : CDML.Testes.Telas.ContextoDasTelas
{
    public ProcedimentosDaTabelaDeAgoraTelaTests()
    {
        ConsultorioDeDuasTabelas.Leituras = 0;
        Services.AddSingleton(DispatchProxy.Create<IConsultorioV8NaTela, ConsultorioDeDuasTabelas>());
    }

    /// <summary>A primeira leitura vem da tabela do particular; depois da troca, da tabela da assistência.</summary>
    public class ConsultorioDeDuasTabelas : DispatchProxy
    {
        public static int Leituras { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "ContaAsync" => Task.FromResult<ContaDoAtendimento?>(new ContaDoAtendimento(true, 280m, "Consulta", [], 280m, false)),
            "ProcedimentosDaTabelaAsync" => Task.FromResult<IReadOnlyList<ProcedimentoDaTabela>>(++Leituras == 1
                ? [new ProcedimentoDaTabela(Guid.NewGuid(), "10101", "Curativo (particular)", 90m)]
                : [new ProcedimentoDaTabela(Guid.NewGuid(), "10101", "Curativo (assistência)", 70m)]),
            "MarcarProcedimentoAsync" => Task.FromResult(ResultadoDaAcao.Recusado("Este procedimento não é da tabela deste atendimento.",
                new Dictionary<string, string> { ["Procedimento"] = "Este procedimento não é da tabela deste atendimento: escolha de novo." })),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };
    }

    [Fact]
    public void Recusado_por_ser_de_outra_tabela_a_lista_e_relida_da_tabela_de_agora()
    {
        var dia = new DateTimeOffset(2026, 11, 18, 13, 0, 0, TimeSpan.Zero);
        var atendimento = new AtendimentoNaTela(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", 40, "Dra. Exemplo", new DateOnly(2026, 11, 18), "Consulta", true, null,
            SituacaoDoAtendimentoClinico.EmAtendimento, dia, dia, null, null, null, SinaisVitais.Nenhum, null, null, null, [], [], [], [], [], true);
        var t = RenderComponent<ProcedimentosDoAtendimento>(p => p.Add(x => x.Atendimento, atendimento));
        Esperar(t, () => t.FindAll("[data-marcar-procedimento]").Count == 1);
        NaFila(t, () => t.Find("#at-procedimento").Click());
        Esperar(t, () => t.FindAll("[role=option]").Count > 0);
        t.Markup.Should().Contain("Curativo (particular)");
        NaFila(t, () => t.FindAll("[role=option]").First(o => o.TextContent.Contains("Curativo", StringComparison.Ordinal)).Click());

        NaFila(t, () => t.Find("[data-marcar-procedimento]").Submit());

        Esperar(t, () => ConsultorioDeDuasTabelas.Leituras == 2);
        t.Markup.Should().Contain("escolha de novo", "a recusa fica à vista");
        NaFila(t, () => t.Find("#at-procedimento").Click());
        Esperar(t, () => t.FindAll("[role=option]").Count > 0);
        t.Markup.Should().Contain("Curativo (assistência)").And.NotContain("Curativo (particular)");
    }
}
