using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Modelos;
using CDML.Dominio.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Telas.Consultorio.Modelos;
using FluentAssertions;

namespace CDML.Testes.Consultorio.V8;

/// <summary>
/// No modelo da especialidade, o que este atendimento já mediu (peso, altura, IMC) vem preenchido com "Já medido neste
/// atendimento; confira."; sem medida, em branco, nunca chutado.
/// </summary>
public class PreenchimentoDoMedidoNoModeloTests : ContextoDasTelas
{
    private static readonly ModeloDoCatalogo Pediatria = CatalogoDeModelosDeEvolucao.Padrao.Da("Pediatria")!;

    private static ExtrasDoAtendimento Extras(Guid atendimento, IReadOnlyDictionary<string, string>? medido = null) => new(atendimento, [], [],
        [new ModeloDeFichaNaTela(Pediatria.Id, UsoDoModeloDeFicha.Evolucao, Pediatria.Nome, Pediatria.Especialidade, false, Pediatria.Campos)],
        new Dictionary<UsoDoModeloDeFicha, Guid> { [UsoDoModeloDeFicha.Evolucao] = Pediatria.Id }, [], [], null, medido, "Pediatria");

    private static string? Campo(IRenderedFragment t, string rotulo) =>
        t.FindAll("label").First(l => l.TextContent.StartsWith(rotulo, StringComparison.Ordinal)).ParentElement!.QuerySelector("input")!.GetAttribute("value");

    [Fact]
    public void Peso_altura_e_imc_ja_medidos_vem_no_modelo_com_a_marca_para_conferir()
    {
        var id = Guid.NewGuid();
        var t = RenderComponent<FichasDoAtendimento>(p => p.Add(f => f.AtendimentoId, id).Add(f => f.PodeEditar, true)
            .Add(f => f.Extras, Extras(id, CatalogoDeModelosDeEvolucao.JaMedido(18.2m, 108, null, null, null))));

        Campo(t, "Peso").Should().Be("18,2");
        Campo(t, "Altura").Should().Be("108");
        t.Markup.Should().Contain("Já medido neste atendimento; confira.");
        Campo(t, "Perímetro cefálico").Should().BeNullOrEmpty("ninguém mediu: fica em branco");
    }

    [Fact]
    public void Sem_medida_fica_em_branco_e_a_triagem_nao_aparece()
    {
        var id = Guid.NewGuid();
        var t = RenderComponent<FichasDoAtendimento>(p => p.Add(f => f.AtendimentoId, id).Add(f => f.PodeEditar, true).Add(f => f.Extras, Extras(id)));
        Campo(t, "Peso").Should().BeNullOrEmpty("sem medida, nunca um palpite");
        t.Markup.Should().NotContainEquivalentOf("triagem", "a triagem saiu do sistema");
    }

    [Fact]
    public void A_regra_do_medido_e_uma_so_com_o_imc_do_peso_e_da_altura()
    {
        var m = CatalogoDeModelosDeEvolucao.JaMedido(82.4m, 170, 162, 148, 92);
        (m["Peso"], m["Altura"], m["IMC"], m["Glicemia"], m["Pressão arterial"]).Should().Be(("82,4", "170", "28,5", "162", "148/92 mmHg"));
        CatalogoDeModelosDeEvolucao.JaMedido(null, null, null, null, null).Should().BeEmpty();
    }
}
