using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v115, o "A fazer agora" na tela (bUnit; quinta, 12/11/2026, 10h). Com a prévia: o serviço de verdade sobre os dados fictícios, a
/// fila com cada tipo, a ação pronta na linha e o dispensar com o motivo junto do campo. Com dublês: o vazio e a falha, diferentes.
/// </summary>
public class AFazerAgoraTelaTests : ContextoDasTelas
{
    private sealed class FilaDeTeste(FilaDoAFazer? fila) : IServicoDoAFazer
    {
        public Task<FilaDoAFazer> LerAsync(CancellationToken ct = default) =>
            fila is null ? throw new InvalidOperationException("banco fora do ar (teste)") : Task.FromResult(fila);

        public Task<Resultado> AdiarAsync(string chave, DateOnly ate, string? motivo, CancellationToken ct = default) => Task.FromResult(Resultado.Ok());

        public Task<Resultado> DispensarAsync(string chave, string? motivo, CancellationToken ct = default) => Task.FromResult(Resultado.Ok());

        public Task<Resultado> ReabrirAsync(string chave, CancellationToken ct = default) => Task.FromResult(Resultado.Ok());
    }

    [Fact]
    public void Na_previa_a_fila_traz_cada_tipo_com_a_acao_pronta_na_ordem_de_urgencia()
    {
        var t = RenderComponent<AFazerAgora>();
        Esperar(t, () => t.FindAll("tr[data-sugestao]").Count > 0);

        var tipos = t.FindAll("tr[data-sugestao]").Select(l => l.GetAttribute("data-tipo")).ToList();
        tipos.Should().Contain(["Vaga", "Falta", "Confirmar", "Retorno"]);
        tipos.Should().NotContain("Cobrar");
        t.Markup.Should().NotContain("A cobrar").And.NotContainEquivalentOf("régua").And.NotContainEquivalentOf("cobrança");
        tipos[0].Should().Be("Vaga", "a vaga de hoje (o cancelamento das 11h) vem primeiro");
        var falta = t.FindAll("tr[data-sugestao]").First(l => l.GetAttribute("data-tipo") == "Falta");
        falta.TextContent.Should().Contain("Renata Siqueira Exemplo").And.Contain("não tem outro horário marcado");
        falta.QuerySelector("[data-acao=aprovar]")!.GetAttribute("href").Should().StartWith("recepcao/agenda?acao=agendar&paciente=");
        t.FindAll("tr[data-tipo=Vaga]").Select(l => l.TextContent).Should().Contain(x => x.Contains("16/11 15:00") && x.Contains("Oferecer a "),
            "o cancelamento semeado para o A fazer combina com a lista de espera da prévia");
        t.Find("[data-numero=a-fazer] [data-conta]").TextContent.Should().Be(tipos.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        t.Markup.Should().NotContain("(s)");
    }

    [Fact]
    public void Dispensar_sem_motivo_mostra_o_erro_no_campo_e_com_motivo_tira_da_fila()
    {
        var t = RenderComponent<AFazerAgora>();
        Esperar(t, () => t.FindAll("tr[data-tipo=Falta]").Count > 0);
        var chave = t.Find("tr[data-tipo=Falta]").GetAttribute("data-sugestao")!;
        t.Find("tr[data-tipo=Falta]").Click();
        Esperar(t, () => t.FindAll("[data-acao=dispensar]").Count > 0);
        t.Find("[data-acao=dispensar]").Click();
        t.Find("[data-acao=confirmar-passo]").Click();
        Esperar(t, () => t.Markup.Contains("Diga por que dispensa", StringComparison.Ordinal));
        t.FindAll($"tr[data-sugestao='{chave}']").Should().NotBeEmpty("recusou: nada mudou");

        t.Find("#af-motivo").Input("Já remarcou por telefone (fictício)");
        t.Find("[data-acao=confirmar-passo]").Click();
        Esperar(t, () => t.FindAll($"tr[data-sugestao='{chave}']").Count == 0);
        t.Find("[data-numero=deixadas] [data-conta]").TextContent.Should().Be("1");
    }

    [Fact]
    public void O_numero_das_deixadas_nao_promete_que_a_dispensada_volta()
    {
        // A tela diz a verdade (UX 8): só a adiada volta no dia marcado; a dispensada fica até alguém pôr de volta na fila.
        var t = RenderComponent<AFazerAgora>();
        Esperar(t, () => t.FindAll("[data-numero=deixadas]").Count > 0);
        t.Find("[data-numero=deixadas]").TextContent.Should().Contain("as adiadas voltam no dia marcado");
    }

    [Fact]
    public void Vazio_e_falha_tem_caras_diferentes()
    {
        Services.AddScoped<IServicoDoAFazer>(_ => new FilaDeTeste(new FilaDoAFazer([], [], [TipoDeSugestao.Falta])));
        var vazio = RenderComponent<AFazerAgora>();
        Esperar(vazio, () => vazio.FindAll("[data-estado=vazio]").Count == 1);
        vazio.Markup.Should().Contain("Nada pede ação agora");

        using var outro = new ContextoDasTelas();
        outro.Services.AddScoped<IServicoDoAFazer>(_ => new FilaDeTeste(null));
        var falha = outro.RenderComponent<AFazerAgora>();
        Esperar(falha, () => falha.Markup.Contains("Falha ao ler o que fazer", StringComparison.Ordinal));
        falha.Markup.Should().NotContain("Nada pede ação agora");
    }
}
