using Bunit;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas.TrocaDeFormaNaConta;

/// <summary>
/// v118 (revisão do desenho): o recebimento de outro dia não pode virar beco sem saída. Quem devolve tem o botão ali mesmo, que abre a
/// confirmação da devolução; quem não devolve nem vê "Trocar a forma" nessa conta. Sobre a prévia, com dados fictícios.
/// </summary>
public class TrocaDeFormaNaContaTelaTests : ContextoDasTelas
{
    private sealed class Pessoa(bool devolve) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Recepção Exemplo";
        public bool Pode(string permissao) => devolve || permissao != P.Estornar;
    }

    [Fact]
    public async Task Quem_devolve_tem_o_botao_na_propria_vista_e_ele_pede_a_confirmacao()
    {
        var t = await AbrirRecebidaDeOutroDiaAsync(devolve: true);
        NaFila(t, () => t.Find("[data-acao=trocar-forma]").Click());
        Esperar(t, () => t.FindAll("[data-recusa-da-troca]").Count == 1 && t.FindAll("[data-acao=devolver-pela-troca]").Count == 1);
        t.FindAll("[data-acao=confirmar-trocar-forma]").Should().BeEmpty();

        NaFila(t, () => t.Find("[data-acao=devolver-pela-troca]").Click());
        Esperar(t, () => t.FindAll("[data-acao=confirmar-acao-na-conta]").Count == 1);
    }

    [Fact]
    public async Task Quem_nao_devolve_nao_ve_trocar_a_forma_no_recebimento_de_outro_dia()
    {
        var t = await AbrirRecebidaDeOutroDiaAsync(devolve: false);
        t.FindAll("[data-acao=trocar-forma]").Should().BeEmpty();
    }

    private async Task<IRenderedComponent<ContasAReceber>> AbrirRecebidaDeOutroDiaAsync(bool devolve)
    {
        Services.AddScoped<IUsuarioAtual>(_ => new Pessoa(devolve));
        var hoje = Services.GetRequiredService<IRelogio>().Hoje;
        var pagas = (await Services.GetRequiredService<IContasSimplesNaTela>().ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas))).Linhas;
        var antiga = pagas.First(c => c.MovimentoId is not null && c.PagaEm is not null && c.DataDoUltimo != hoje);

        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var t = RenderComponent<ContasAReceber>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.Contains("Recebidas", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll($"tr[data-conta=\"{antiga.Quem}\"]").Count > 0);
        NaFila(t, () => t.FindAll($"tr[data-conta=\"{antiga.Quem}\"]")[0].Click());
        Esperar(t, () => t.FindAll("[data-acao=recibo]").Count > 0);
        return t;
    }
}
