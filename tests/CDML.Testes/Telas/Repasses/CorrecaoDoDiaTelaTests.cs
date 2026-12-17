using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Tela = CDML.Web.Telas.Financeiro.Repasses;

namespace CDML.Testes.Telas;

/// <summary>
/// v121: "Corrigir valor" no repasse do dia de um profissional, sobre o IRepassesDoDia falso (Dra. Ana Lima, duas consultas de
/// R$ 90,00 hoje, 12/11/2026): abre no lugar, pede o certo e o motivo, mostra a diferença, a correção aparece logo abaixo da linha e
/// "Desfazer" pede motivo. Quem só vê não corrige. Dados inventados.
/// </summary>
public class CorrecaoDoDiaTelaTests : ContextoDasTelas
{
    private readonly RepassesDoDiaFalso _dia = new(new RelogioParado());

    private IRenderedComponent<Tela> AbrirAna()
    {
        Services.AddSingleton<IRepassesDoDia>(_dia);
        Services.AddSingleton<IRepasses>(sp => _dia.Sobre(ActivatorUtilities.CreateInstance<RepassesDaPrevia>(sp)));
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-visao-dia='2026-11-12']").Count == 1 && t.FindAll("[data-profissionais-do-dia]").Count > 0);
        NaFila(t, () => t.Find("[data-profissional-do-dia='Dra. Ana Lima']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-do-dia] [data-linhas-do-dia]").Count == 1);
        return t;
    }

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent.Replace(' ', ' '), @"\s+", " ").Trim();

    [Fact]
    public void Corrigir_valor_abre_no_lugar_pede_o_certo_e_o_motivo_e_a_correcao_fica_abaixo_da_linha()
    {
        var t = AbrirAna();
        t.FindAll("[data-acao=corrigir-valor]").Should().HaveCount(2).And.OnlyContain(b => b.ClassList.Contains("botao--texto"), "corrigir é ação secundária da linha");

        NaFila(t, () => t.FindAll("[data-acao=corrigir-valor]")[0].Click());
        Esperar(t, () => t.FindAll("[data-no-lugar=corrigir-valor]").Count == 1);
        t.FindAll("[data-flutuante]").Should().ContainSingle("nunca pop-out sobre pop-out");
        Texto(t.Find("[data-valor-calculado]")).Should().Be("R$ 90,00");
        t.FindAll("[data-flutuante=repasse-do-dia] .botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("confirmar-corrigir-valor");

        t.Find("[data-acao=confirmar-corrigir-valor]").Click();
        Esperar(t, () => t.FindAll("#rd-certo-erro").Count == 1);
        t.Find("#rd-certo-erro").TextContent.Should().Be("Informe o valor certo da linha.");

        t.Find("#rd-certo").Change("60,00");
        t.FindAll("#rd-certo-erro, #rd-motivo-correcao-erro").Should().BeEmpty("a frase vermelha some assim que a pessoa mexe no campo");
        Texto(t.Find("[data-diferenca]")).Should().Be("Diferença: −R$ 30,00");
        t.Find("#rd-motivo-correcao").Input("Valor por atendimento, não por item");
        t.Find("[data-acao=confirmar-corrigir-valor]").Click();
        Esperar(t, () => t.FindAll("[data-no-lugar=corrigir-valor]").Count == 0 && t.FindAll("[data-correcao]").Count == 1);

        _dia.Correcoes[^1].Should().Match<PedidoDeCorrecaoDoDia>(p => p.ValorCerto == 60m && p.ValorVisto == 90m && p.Motivo == "Valor por atendimento, não por item");
        var linhas = t.FindAll("[data-linhas-do-dia] tbody tr");
        linhas.Should().HaveCount(3);
        linhas[1].HasAttribute("data-correcao").Should().BeTrue("a correção fica logo abaixo da linha que ela corrige");
        Texto(linhas[1]).Should().Contain("Correção do valor").And.Contain("correção com motivo").And.Contain("−R$ 30,00").And.EndWith("Desfazer");
        Texto(t.Find("[data-total-a-fechar]")).Should().Be("R$150,00");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Valor corrigido. A correção entra no fechamento do dia, com o motivo.");
    }

    [Fact]
    public void Desfazer_pede_o_motivo_e_volta_ao_valor_calculado()
    {
        var t = AbrirAna();
        NaFila(t, () => t.FindAll("[data-acao=corrigir-valor]")[0].Click());
        Esperar(t, () => t.FindAll("#rd-certo").Count == 1);
        t.Find("#rd-certo").Change("60,00");
        t.Find("#rd-motivo-correcao").Input("Valor por atendimento");
        t.Find("[data-acao=confirmar-corrigir-valor]").Click();
        Esperar(t, () => t.FindAll("[data-acao=desfazer-correcao]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=desfazer-correcao]").Click());
        Esperar(t, () => t.FindAll("[data-no-lugar=desfazer-correcao]").Count == 1);
        Texto(t.Find("[data-no-lugar=desfazer-correcao]")).Should().Contain("Consulta particular · Paciente", "o subtítulo diz a linha corrigida");
        t.Find("[data-acao=confirmar-desfazer-correcao]").Click();
        Esperar(t, () => t.FindAll("#rd-motivo-desfazer-erro").Count == 1);
        _dia.Desfeitas.Should().ContainSingle().Which.Item2.Should().BeNull();

        t.Find("#rd-motivo-desfazer").Input("Corrigido na linha errada");
        t.Find("[data-acao=confirmar-desfazer-correcao]").Click();
        Esperar(t, () => t.FindAll("[data-no-lugar=desfazer-correcao]").Count == 0 && t.FindAll("[data-correcao]").Count == 0);
        Texto(t.Find("[data-total-a-fechar]")).Should().Be("R$180,00");
    }

    [Fact]
    public void Quem_so_ve_nao_corrige()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = AbrirAna();

        t.FindAll("[data-acao=corrigir-valor], [data-acao=desfazer-correcao]").Should().BeEmpty();
        t.FindAll("[data-linhas-do-dia] thead th").Should().HaveCount(4, "sem a coluna da ação");
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro";
        public bool Pode(string permissao) => permissao == P.Ver;
    }
}
