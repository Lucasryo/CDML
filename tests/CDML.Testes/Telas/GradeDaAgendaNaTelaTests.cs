using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// v97 (CI da v97, CliquesRapidosNaRecepcaoTests à tarde): o livre dura o tipo mais usado do profissional (60 min na fono da
/// prévia) e a grade anda de 30 em 30. Desenhado inteiro, cada livre cobria a metade de baixo do anterior: o clique no meio do
/// "15:00 Livre" caía no das 15:30 (o Playwright: "grade-agenda__vaga intercepts pointer events"). Na tela, o livre vai só até
/// o próximo começar; o horário que ele marca segue o do motor.
/// </summary>
public class GradeDaAgendaNaTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Dia = new(2026, 11, 30);

    private IRenderedComponent<GradeDaAgendaNaTela> Desenhar(params LivreNaGrade[] livres)
    {
        var coluna = new ColunaDaGrade(Guid.NewGuid(), "Fga. Fictícia", null, Dia, true, new TimeOnly(8, 0), new TimeOnly(18, 0), null, [], livres, []);
        var grade = new GradeDaAgenda(Dia, Dia, null, new TimeOnly(8, 0), new TimeOnly(18, 0), [coluna], [], [], 0);
        RenderFragment<(ColunaDaGrade Coluna, LivreNaGrade Livre)> livre = x => b =>
        {
            b.OpenElement(0, "button");
            b.AddAttribute(1, "data-livre", x.Livre.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
            b.CloseElement();
        };
        return RenderComponent<GradeDaAgendaNaTela>(p => p
            .Add(c => c.Grade, grade)
            .Add(c => c.Hoje, Dia)
            .Add(c => c.Bloco, _ => _ => { })
            .Add(c => c.Livre, livre));
    }

    private static Dictionary<string, string> AlturaPorLivre(IRenderedComponent<GradeDaAgendaNaTela> t) =>
        t.FindAll(".grade-agenda__vaga").ToDictionary(
            v => v.QuerySelector("[data-livre]")!.GetAttribute("data-livre")!,
            v => System.Text.RegularExpressions.Regex.Match(v.GetAttribute("style")!, @"--altura:\s*(\d+)").Groups[1].Value);

    [Fact]
    public void Livre_mais_longo_que_o_passo_vai_so_ate_o_proximo_e_nao_cobre_o_anterior()
    {
        var t = Desenhar(
            new LivreNaGrade(new TimeOnly(15, 0), new TimeOnly(16, 0), 0),
            new LivreNaGrade(new TimeOnly(15, 30), new TimeOnly(16, 30), 0),
            new LivreNaGrade(new TimeOnly(17, 0), new TimeOnly(18, 0), 0));

        // 8 px a cada 5 min: 30 min = 6 faixas. O último (sem vizinho colado) fica com a duração inteira (60 min = 12).
        AlturaPorLivre(t).Should().Equal(new Dictionary<string, string> { ["15:00"] = "6", ["15:30"] = "12", ["17:00"] = "12" });
    }

    [Fact]
    public void Livre_do_tamanho_do_passo_nao_muda()
    {
        var t = Desenhar(
            new LivreNaGrade(new TimeOnly(9, 0), new TimeOnly(9, 30), 0),
            new LivreNaGrade(new TimeOnly(9, 30), new TimeOnly(10, 0), 0));

        AlturaPorLivre(t).Should().Equal(new Dictionary<string, string> { ["09:00"] = "6", ["09:30"] = "6" });
    }
}
