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
    public void Pronto_mostra_o_heroi_com_grafico_a_rosca_os_tres_estados_e_a_lista_de_hoje()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll(".hoje-v5__linha").Count > 0 && tela.FindAll(".legenda-item").Count > 0);

        tela.Find("#heroi-titulo").TextContent.Should().Be("Recebido em novembro");
        tela.Find("svg.grafico-heroi").GetAttribute("aria-label").Should().StartWith("Recebido R$");
        tela.FindAll("[data-estado-v5]").Select(e => e.GetAttribute("data-estado-v5")).Should().Equal("vencido", "hoje", "saldo");
        tela.FindAll(".rosca__fatia").Should().HaveCount(tela.FindAll(".legenda-item").Count, "uma fatia por item da legenda");
        tela.Find("#hoje-titulo").TextContent.Should().Be("Hoje");
    }

    [Fact]
    public void Hover_no_grafico_mostra_o_dia_e_o_clique_na_fatia_abre_os_titulos_dela()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll(".grafico-heroi__alvo").Count > 1 && tela.FindAll(".legenda-item").Count > 0);

        tela.FindAll(".grafico-heroi__alvo")[3].TriggerEvent("onmouseenter", new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Esperar(tela, () => tela.FindAll("[data-popout-grafico]").Count == 1);
        tela.Find("[data-popout-grafico]").TextContent.Should().Contain("Recebido").And.Contain("Previsto");

        tela.FindAll(".legenda-item")[0].Click();
        Esperar(tela, () => tela.FindAll("[data-popout-fatia] .lista-curta__linha").Count > 0);
        tela.FindAll("[data-popout-fatia]").Should().ContainSingle("um pop-out aberto por vez");
        tela.FindAll("[data-popout-grafico]").Should().ContainSingle("o hover do gráfico é independente do clique");
    }

    [Fact]
    public void Saldo_mostra_as_contas_no_hover_e_a_aba_30_dias_troca_o_heroi()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-estado-v5=saldo]").Count == 1);

        tela.Find("[data-estado-v5=saldo]").TriggerEvent("onmouseenter", new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Esperar(tela, () => tela.FindAll("[data-popout-saldo] dt").Count > 0);
        tela.Find("[data-popout-saldo]").TextContent.Should().Contain("Banco Pioneiro");

        tela.FindAll(".segmento").First(b => b.TextContent.Contains("30 dias", StringComparison.Ordinal)).Click();
        Esperar(tela, () => tela.Find("#heroi-titulo").TextContent == "Recebido nos próximos 30 dias");
    }

    [Fact]
    public void A_lista_Hoje_traz_a_Trilha_viva_da_conciliacao_no_lugar_do_marcador()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-trilha-lugar=conciliacao] .trilha").Count == 1);
        tela.Find("[data-trilha-lugar=conciliacao]").TextContent.Should().Contain("Importar extrato", "o estado vem do mesmo tradutor da Conciliação");
    }

    [Fact]
    public void Registrar_do_topo_abre_a_frase_com_quem_pagou_e_a_linha_de_hoje_expande_no_lugar()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-acao=registrar-topo]").Count == 1 && tela.FindAll("[data-hoje-abre]").Count > 0);

        tela.Find("[data-acao=registrar-topo]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-recebimento] #r-devedor").Count == 1);
        tela.Find("#r-devedor").TextContent.Should().Contain("quem pagou?");
        tela.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled").Should().BeTrue("sem devedor não se registra");

        tela.Find("[data-hoje-abre]").Click();
        Esperar(tela, () => tela.FindAll("[data-hoje-detalhe]").Count == 1 && tela.FindAll("[data-hoje-detalhe] .esqueleto").Count == 0);
        tela.Find("[data-hoje-abre]").GetAttribute("aria-expanded").Should().Be("true");
    }

    private sealed class PainelVivoComOsNumerosNovos(IPainelVivo base_) : IPainelVivo
    {
        public Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default) => base_.PeriodoAsync(aba, ct);
        public async Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default) => (await base_.SaldosAsync(ct)) with { Variacao = 1234.56m };
        public async Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default) => (await base_.PorOrigemAsync(ct)).Select(f => f with { Titulos = 2 }).ToList();
    }

    [Fact]
    public void Sem_as_leituras_novas_nada_e_inventado_e_com_elas_o_mais_do_saldo_e_os_titulos_da_rosca_aparecem()
    {
        var sem = RenderComponent<Painel>();
        Esperar(sem, () => sem.FindAll("[data-rosca-titulos]").Count == 1);
        sem.Find("[data-rosca-titulos]").TextContent.Should().Be("a receber");
        sem.FindAll("[data-saldo-variacao]").Should().BeEmpty("a variação do saldo ainda não vem do motor");

        using var ctx = new ContextoDasTelas();
        ctx.Services.AddScoped<IPainelVivo>(sp => new PainelVivoComOsNumerosNovos(new CDML.Web.Previa.PainelVivoDaPrevia(sp.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>())));
        var com = ctx.RenderComponent<Painel>();
        Esperar(com, () => com.FindAll("[data-saldo-variacao]").Count == 1);
        com.Find("[data-saldo-variacao]").TextContent.Should().Contain("+ R$\u00a01.234,56");
        com.Find("[data-rosca-titulos]").TextContent.Should().EndWith("títulos");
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
