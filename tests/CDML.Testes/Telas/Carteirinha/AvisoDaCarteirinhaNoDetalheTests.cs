using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v117 (revisão do Design, fa2be387): o "Imprimir recibo" do detalhe (LQ3) entrou entre o bloco da chegada e o
/// "else if (AvisoDeCarteirinha)", e o else passou a ser do recibo: o aviso da carteirinha da linha aparecia também para quem
/// registra a chegada (em dobro com a conferência). O aviso da linha é só para quem NÃO registra a chegada.
/// </summary>
public class AvisoDaCarteirinhaNoDetalheTests : ContextoDasTelas
{
    private const string Aviso = "Carteirinha fictícia vence hoje: confira com o paciente.";

    /// <summary>A agenda da prévia, com o aviso da carteirinha posto na linha do paciente sem pacote (o resto passa direto).</summary>
    public class ComAviso : DispatchProxy
    {
        public IAgendaNaTela Real { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var r = targetMethod!.Invoke(Real, args);
            return r is Task<FilaDoDia> fila ? ComOAvisoAsync(fila) : r;
        }

        private static async Task<FilaDoDia> ComOAvisoAsync(Task<FilaDoDia> fila)
        {
            var f = await fila;
            return f with { Itens = [.. f.Itens.Select(a => a.Paciente == RecepcaoDaPrevia.PacienteSemPacote ? a with { AvisoDeCarteirinha = Aviso } : a)] };
        }
    }

    [Fact]
    public void Quem_registra_a_chegada_nao_ve_o_aviso_da_linha_em_dobro()
    {
        Services.AddScoped<IAgendaNaTela>(sp =>
        {
            var p = DispatchProxy.Create<IAgendaNaTela, ComAviso>();
            ((ComAviso)(object)p).Real = sp.GetRequiredService<RecepcaoDaPrevia>().Agenda(sp);
            return p;
        });
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        var linha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(RecepcaoDaPrevia.PacienteSemPacote, StringComparison.Ordinal));
        NaFila(t, () => linha.QuerySelector("[data-paciente]")!.Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-chegada]").Count == 1);

        t.Find("[data-detalhe-grande]").TextContent.Should().NotContain(Aviso, "com o bloco da chegada à vista, o aviso da linha não se repete");
    }
}
