using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Modelos;
using CDML.Dominio.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Telas.Consultorio.Modelos;
using FluentAssertions;

namespace CDML.Testes.Consultorio.V8;

/// <summary>
/// Design CDML, v48: no modelo da especialidade, o que a triagem já mediu (peso, altura, IMC) chegava em branco. Agora vem
/// preenchido com "Veio da triagem; confira." (o mesmo do cartão da evolução); sem triagem, em branco, nunca chutado.
/// </summary>
public class PreenchimentoDaTriagemNoModeloTests : ContextoDasTelas
{
    private static readonly ModeloDoCatalogo Pediatria = CatalogoDeModelosDeEvolucao.Padrao.Da("Pediatria")!;

    private static ExtrasDoAtendimento Extras(Guid atendimento) => new(atendimento, [], [],
        [new ModeloDeFichaNaTela(Pediatria.Id, UsoDoModeloDeFicha.Evolucao, Pediatria.Nome, Pediatria.Especialidade, false, Pediatria.Campos)],
        new Dictionary<UsoDoModeloDeFicha, Guid> { [UsoDoModeloDeFicha.Evolucao] = Pediatria.Id }, [], [], null, null, "Pediatria");

    private static TriagemNaTela Triagem(decimal? peso, int? altura) => new(Guid.NewGuid(), Guid.NewGuid(), "Rotina", 100, 60, 90, null, 36.5m, 98,
        peso, altura, null, 0, ClassificacaoDeRisco.NaoUrgente, ClassificacaoDeRisco.NaoUrgente, null, null, "Enf. Exemplo", "COREN 000000", DateTimeOffset.UnixEpoch, 1, true);

    private static string? Campo(IRenderedFragment t, string rotulo) =>
        t.FindAll("label").First(l => l.TextContent.StartsWith(rotulo, StringComparison.Ordinal)).ParentElement!.QuerySelector("input")!.GetAttribute("value");

    [Fact]
    public void Peso_altura_e_imc_da_triagem_vem_no_modelo_com_a_marca_para_conferir()
    {
        var id = Guid.NewGuid();
        var t = RenderComponent<FichasDoAtendimento>(p => p.Add(f => f.AtendimentoId, id).Add(f => f.PodeEditar, true).Add(f => f.Extras, Extras(id))
            .Add(f => f.Triagem, Triagem(18.2m, 108)));

        Campo(t, "Peso").Should().Be("18,2");
        Campo(t, "Altura").Should().Be("108");
        t.Markup.Should().Contain("Veio da triagem; confira.");
        Campo(t, "Perímetro cefálico").Should().BeNullOrEmpty("a triagem não mede: fica em branco");
    }

    [Fact]
    public void A_triagem_que_chega_depois_dos_extras_completa_so_o_vazio_e_sem_triagem_fica_em_branco()
    {
        var id = Guid.NewGuid();
        var t = RenderComponent<FichasDoAtendimento>(p => p.Add(f => f.AtendimentoId, id).Add(f => f.PodeEditar, true).Add(f => f.Extras, Extras(id)));
        Campo(t, "Peso").Should().BeNullOrEmpty("sem triagem, nunca um palpite");
        t.Markup.Should().NotContain("Veio da triagem");

        t.FindAll("label").First(l => l.TextContent.StartsWith("Altura", StringComparison.Ordinal)).ParentElement!.QuerySelector("input")!.Input("110");
        t.SetParametersAndRender(p => p.Add(f => f.Triagem, Triagem(18.2m, 108)));

        Campo(t, "Peso").Should().Be("18,2", "a triagem chegou: o vazio se completa");
        Campo(t, "Altura").Should().Be("110", "o que a pessoa escreveu fica");
    }

    [Fact]
    public void A_regra_do_medido_e_uma_so_com_o_imc_do_peso_e_da_altura()
    {
        var m = CatalogoDeModelosDeEvolucao.JaMedido(82.4m, 170, 162, 148, 92);
        (m["Peso"], m["Altura"], m["IMC"], m["Glicemia"], m["Pressão arterial"]).Should().Be(("82,4", "170", "28,5", "162", "148/92 mmHg"));
        CatalogoDeModelosDeEvolucao.JaMedido(null, null, null, null, null).Should().BeEmpty();
    }
}
