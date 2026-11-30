using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// CI do #303 (Cliques rápidos na recepção, 30/11/2026): "div.grade-agenda__vaga intercepts pointer events" no livre das 15:00. O
/// livre dura o tipo que o profissional mais marca (v95), e os inícios andam no passo da grade: com tipo de 40 min e passo de 30, o
/// livre das 14:30 ia até 15:10 e cobria o botão das 15:00 (as vagas ocupam a largura toda). Na grade, cada livre termina no começo
/// do próximo; a duração de verdade continua no Agendar.
/// </summary>
public class LivresSemSobreposicaoNaGradeTests : ContextoDasTelas
{
    private static readonly DateOnly Dia = new(2026, 11, 12);

    private static GradeDaAgenda Grade(params LivreNaGrade[] livres) => new(Dia, Dia, null, new TimeOnly(8, 0), new TimeOnly(18, 0),
        [new ColunaDaGrade(Guid.NewGuid(), "Fga. Exemplo Fictícia", null, Dia, true, new TimeOnly(8, 0), new TimeOnly(18, 0), null, [], livres, [])],
        [], [], 0);

    private IRenderedComponent<GradeDaAgendaNaTela> Desenhar(GradeDaAgenda grade) => RenderComponent<GradeDaAgendaNaTela>(p => p
        .Add(x => x.Grade, grade)
        .Add(x => x.Hoje, Dia)
        .Add(x => x.Bloco, (RenderFragment<BlocoNaGrade>)(_ => _ => { }))
        .Add(x => x.Livre, (RenderFragment<(ColunaDaGrade Coluna, LivreNaGrade Livre)>)(v => b =>
        {
            b.OpenElement(0, "button");
            b.AddContent(1, v.Livre.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
            b.CloseElement();
        })));

    private static string Estilo(IRenderedComponent<GradeDaAgendaNaTela> t, string de) => t.Find($"[data-livre-de='{de}']").GetAttribute("style")!;

    [Fact]
    public void O_livre_mais_longo_que_o_passo_termina_onde_comeca_o_proximo()
    {
        // Tipo de 40 min, passo de 30: 14:30–15:10 e 15:00–15:40 se cruzam; 16:00 fica sozinho.
        var t = Desenhar(Grade(new LivreNaGrade(new TimeOnly(14, 30), new TimeOnly(15, 10), 0), new LivreNaGrade(new TimeOnly(15, 0), new TimeOnly(15, 40), 0),
            new LivreNaGrade(new TimeOnly(16, 0), new TimeOnly(16, 40), 0)));

        Estilo(t, "14:30").Should().EndWith("--altura: 6", "30 min até o livre das 15:00 (faixas de 5 min): não cobre o botão de baixo");
        Estilo(t, "15:00").Should().EndWith("--altura: 8", "o próximo livre só começa às 16:00: fica com os 40 min do tipo");
        Estilo(t, "16:00").Should().EndWith("--altura: 8");
        t.FindAll("button").Should().HaveCount(3, "todo livre continua na grade, com o seu botão");
    }

    [Fact]
    public void Livres_que_nao_se_cruzam_ficam_com_a_duracao_inteira()
    {
        var t = Desenhar(Grade(new LivreNaGrade(new TimeOnly(9, 0), new TimeOnly(9, 30), 0), new LivreNaGrade(new TimeOnly(9, 30), new TimeOnly(10, 0), 0)));

        Estilo(t, "09:00").Should().EndWith("--altura: 6");
        Estilo(t, "09:30").Should().EndWith("--altura: 6");
    }
}
