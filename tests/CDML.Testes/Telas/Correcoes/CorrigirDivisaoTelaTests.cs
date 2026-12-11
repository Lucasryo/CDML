using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 (dono: "corrigir a divisão"), em Entradas e saídas sobre a prévia, com dados fictícios: de uma forma só chega-se à divisão
/// pelo "Trocar a forma"; o botão só libera quando o total fecha e há motivo; o comprovante dividido oferece "Corrigir a divisão".
/// </summary>
public class CorrigirDivisaoTelaTests : ContextoDasTelas
{
    [Fact]
    public async Task Divide_um_pagamento_e_depois_inverte_as_formas_sem_mudar_o_total()
    {
        var balcao = Services.GetRequiredService<IBalcaoNaTela>();
        var recebimento = (await balcao.TurnoAsync()).Recebimentos[0].RecebimentoId;
        var inicial = (await balcao.DivisaoAsync(recebimento))!;
        var total = inicial.Total;
        var t = RenderComponent<EntradasESaidas>();
        Esperar(t, () => t.FindAll("[data-numero]").Count == 3);

        void AbrirALinha()
        {
            var chave = t.FindAll("tr[data-lancamento=entrada]").Select(l => l.GetAttribute("data-chave")!).First(c => c.Contains(recebimento.ToString(), StringComparison.Ordinal));
            NaFila(t, () => t.Find($"tr[data-chave='{chave}']").Click());
        }

        void Escrever(string forma, decimal? valor) => NaFila(t, () => t.Find($"#cd-{forma}").Change(valor is { } v ? v.ToString("N2", new System.Globalization.CultureInfo("pt-BR")) : ""));
        bool Travado() => t.Find("[data-acao=confirmar-corrigir-divisao]").HasAttribute("disabled");

        AbrirALinha();
        Esperar(t, () => t.FindAll("[data-acao=trocar-forma]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=trocar-forma]").Click());
        Esperar(t, () => t.FindAll("[data-acao=dividir-valor]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=dividir-valor]").Click());
        Esperar(t, () => t.FindAll("#cd-Dinheiro").Count == 1);
        t.FindAll("[data-flutuante=trocar-forma]").Should().BeEmpty("um pop-out por vez");
        Travado().Should().BeTrue("nada mudou ainda");
        string Janela() => t.Find("[data-flutuante=corrigir-divisao]").TextContent;
        Janela().Should().Contain("Mude o valor que está errado.", "o botão apagado diz por quê");

        foreach (var forma in new[] { "Dinheiro", "Pix", "CartaoDeDebito", "CartaoDeCredito" }) Escrever(forma, null);
        Escrever("Dinheiro", total - 10m);
        Esperar(t, () => t.Find("[data-diferenca]").TextContent.Contains("Falta", StringComparison.Ordinal));
        NaFila(t, () => t.Find("#cd-motivo").Input("Foi pago em duas formas (teste)"));
        Travado().Should().BeTrue("o total não fecha");
        System.Text.RegularExpressions.Regex.Matches(Janela(), "Falta R").Should().ContainSingle("o aviso já explica: o botão não repete");
        Escrever("Pix", 20m);
        Esperar(t, () => t.Find("[data-diferenca]").TextContent.Contains("Passou", StringComparison.Ordinal));
        Escrever("Pix", 10m);
        Esperar(t, () => !Travado());
        NaFila(t, () => t.Find("[data-acao=confirmar-corrigir-divisao]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=corrigir-divisao]").Count == 0);
        (await balcao.DivisaoAsync(recebimento))!.Partes.Select(p => p.Valor).Should().BeEquivalentTo([total - 10m, 10m]);

        AbrirALinha();
        Esperar(t, () => t.FindAll("[data-acao=corrigir-divisao]").Count == 1);
        t.FindAll("[data-acao=trocar-forma]").Should().BeEmpty("dividido tem uma porta só");
        t.Find("[data-dividido-em]").TextContent.Should().Contain("Dinheiro").And.Contain(" + PIX", "o detalhe de uma parte diz que o comprovante é dividido");
        NaFila(t, () => t.Find("[data-acao=corrigir-divisao]").Click());
        Esperar(t, () => t.FindAll("#cd-Dinheiro").Count == 1);
        Escrever("Dinheiro", 10m);
        Escrever("Pix", total - 10m);
        NaFila(t, () => t.Find("#cd-motivo").Input("Lancei ao contrário (teste)"));
        Esperar(t, () => !Travado());
        NaFila(t, () => t.Find("[data-acao=confirmar-corrigir-divisao]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=corrigir-divisao]").Count == 0);

        var depois = (await balcao.DivisaoAsync(recebimento))!;
        depois.Total.Should().Be(total);
        depois.Partes.Single(p => p.Forma == CDML.Dominio.Recepcao.FormaNoBalcao.Dinheiro).Valor.Should().Be(10m);
    }
}
