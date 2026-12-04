using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v112 (ação sem volta do financeiro, item 1): trocar a forma de pagamento no detalhe da entrada, em Entradas e saídas. Sem a forma
/// certa e sem motivo, a frase fica junto do campo e nada muda; com os dois, a linha passa a mostrar a forma nova e nenhuma
/// devolução entra na lista. Sobre a prévia, com dados fictícios.
/// </summary>
public class TrocaDeFormaTelaTests : ContextoDasTelas
{
    private static readonly string[] Formas = ["Dinheiro", "Pix", "CartaoDeDebito", "CartaoDeCredito"];

    [Fact]
    public async Task Trocar_a_forma_pede_a_forma_e_o_motivo_e_a_linha_passa_a_mostrar_a_forma_nova_sem_devolucao()
    {
        var recebimento = (await Services.GetRequiredService<CDML.Web.Contratos.IBalcaoNaTela>().TurnoAsync()).Recebimentos[0].RecebimentoId;
        var t = RenderComponent<EntradasESaidas>();
        Esperar(t, () => t.FindAll("[data-numero]").Count == 3);
        var chave = t.FindAll("tr[data-lancamento=entrada]").Select(l => l.GetAttribute("data-chave")!).First(c => c.Contains(recebimento.ToString(), StringComparison.Ordinal));
        var devolucoesAntes = t.FindAll("tr[data-lancamento=estorno]").Count;
        var entradasAntes = t.FindAll("tr[data-lancamento=entrada]").Count;
        NaFila(t, () => t.Find($"tr[data-chave='{chave}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=trocar-forma]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=trocar-forma]").Click());
        Esperar(t, () => t.FindAll("#tf-motivo").Count == 1);

        // A forma atual não é opção: sobram as outras três.
        var opcoes = t.FindAll("[data-flutuante=trocar-forma] [role=radio]");
        opcoes.Should().HaveCount(3);
        var atual = Formas.Single(f => opcoes.All(o => o.Id != $"tf-forma-{f}"));
        var nova = atual == "CartaoDeDebito" ? "CartaoDeCredito" : "CartaoDeDebito";

        // Prova negativa: sem forma e sem motivo, recusa junto dos campos e o pop-out fica.
        NaFila(t, () => t.Find("[data-acao=confirmar-trocar-forma]").Click());
        Esperar(t, () => t.FindAll("#tf-forma-erro").Count == 1);
        NaFila(t, () => t.Find($"#tf-forma-{nova}").Click());
        NaFila(t, () => t.Find("[data-acao=confirmar-trocar-forma]").Click());
        Esperar(t, () => t.FindAll("#tf-motivo-erro").Count == 1);
        t.FindAll("[data-flutuante=trocar-forma]").Should().ContainSingle("recusada, nada foi trocado e o pop-out fica");

        NaFila(t, () => t.Find("#tf-motivo").Input("Lançado na forma errada (teste)"));
        NaFila(t, () => t.Find("[data-acao=confirmar-trocar-forma]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=trocar-forma]").Count == 0);

        var rotulo = nova == "CartaoDeDebito" ? "Débito" : "Crédito";
        Esperar(t, () => t.FindAll("tr[data-lancamento=entrada]").Any(l => l.GetAttribute("data-chave")!.Contains(recebimento.ToString(), StringComparison.Ordinal)
            && l.TextContent.Contains(rotulo, StringComparison.Ordinal)));
        t.FindAll("tr[data-lancamento=estorno]").Should().HaveCount(devolucoesAntes, "trocar a forma não devolve nada");
        t.FindAll("tr[data-lancamento=entrada]").Should().HaveCount(entradasAntes, "nem recebe de novo");
        var comprovante = (await Services.GetRequiredService<CDML.Web.Contratos.IBalcaoNaTela>().ComprovanteAsync(recebimento))!;
        (comprovante.Estornado, comprovante.Devolvido).Should().Be((false, 0m));
    }
}
