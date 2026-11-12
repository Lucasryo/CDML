using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

public class PainelTests : ContextoDasTelas
{
    private sealed class PainelQueFalha : IPainelFinanceiro
    {
        public int Leituras { get; private set; }
        public bool Falhar { get; set; } = true;
        public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default)
        {
            Leituras++;
            if (Falhar) throw new InvalidOperationException("banco fora");
            return Task.FromResult(Vazio);
        }
    }

    private static readonly PainelDoFinanceiro Vazio = new(true, new(0, 0, null, 0, 0, 0, null, 0, 0), null, [], new(0, 0, 0, [0, 0], [0, 0], 0, 0, 0), []);

    [Fact]
    public void Pronto_mostra_indicadores_proximo_passo_e_pendencias_vindos_do_servico()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll(".acao-item").Count > 0);

        tela.FindAll(".indicador__rotulo").Select(r => r.TextContent).Should().Equal("A receber vencido", "A pagar hoje", "Saldo nas contas", "A receber no mês");
        tela.Find(".passo-cartao").TextContent.Should().Contain("Próximo passo");
        tela.Find("#pendencias").TextContent.Should().Be("Pendências");
        tela.FindAll(".acao-item .selo").Should().NotBeEmpty();
        tela.Find("svg.grafico").GetAttribute("aria-label").Should().StartWith("Recebido até hoje: R$");
    }

    [Fact]
    public void Falha_tem_cara_de_falha_e_tentar_de_novo_le_outra_vez()
    {
        var falso = new PainelQueFalha();
        Services.AddSingleton<IPainelFinanceiro>(falso);
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-estado=falha]").Count == 1);
        tela.Find("[data-estado=falha]").TextContent.Should().Contain("Falha ao carregar o painel").And.Contain("12/11/2026 às 10:00");

        falso.Falhar = false;
        tela.Find("[data-estado=falha] button").Click();
        Esperar(tela, () => tela.FindAll("[data-estado=vazio]").Count == 1);
        falso.Leituras.Should().Be(2);
        tela.Find(".passo-cartao__lista").TextContent.Should().Contain("Cadastrar as contas do banco e do caixa");
    }

    [Fact]
    public void Enquanto_le_mostra_esqueleto_e_avisa_o_leitor_de_tela()
    {
        var espera = new TaskCompletionSource<PainelDoFinanceiro>();
        Services.AddSingleton<IPainelFinanceiro>(new PainelQueEspera(espera.Task));
        var tela = RenderComponent<Painel>();

        tela.Find("[role=status]").TextContent.Should().Be("Carregando o painel…");
        tela.FindAll(".esqueleto").Should().NotBeEmpty();
        espera.SetResult(Vazio);
    }

    private sealed class PainelQueEspera(Task<PainelDoFinanceiro> t) : IPainelFinanceiro
    {
        public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default) => t;
    }
}
