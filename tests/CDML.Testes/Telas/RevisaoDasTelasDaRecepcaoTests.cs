using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// A revisão de produto de 15/11/2026 nas telas da recepção (docs/decisoes/moldura-e-perfis.md, lente UX): uma ação
/// principal por vista, o sistema preenche o que sabe, número em destaque é dado e rótulos curtos que cabem.
/// </summary>
public class RevisaoDasTelasDaRecepcaoTests : ContextoDasTelas
{
    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto)
        where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void Pacientes_busca_larga_e_quem_nao_foi_achado_e_cadastrado_com_o_nome_buscado()
    {
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.Find(".busca").ClassList.Should().Contain("busca--larga", "a busca é o caminho principal da tela");
        t.Find("#pa-busca").GetAttribute("placeholder").Should().Be("Nome, CPF, fone ou nascimento");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Na lista", "Com horário marcado", "Ficha incompleta");

        NaFila(t, () => t.Find("#pa-busca").Input("Joana Inventada"));
        Esperar(t, () => t.FindAll("[data-acao=cadastrar-da-busca]").Count == 1);
        t.FindAll(".botao--principal").Should().ContainSingle("uma ação principal por vista: o Novo paciente do cabeçalho");
        var cadastrar = t.Find("[data-acao=cadastrar-da-busca]");
        cadastrar.TextContent.Trim().Should().Be("Cadastrar Joana Inventada");

        NaFila(t, () => t.Find("[data-acao=cadastrar-da-busca]").Click());
        Esperar(t, () => t.FindAll("#pa-nome").Count == 1);
        t.Find("#pa-nome").GetAttribute("value").Should().Be("Joana Inventada", "o sistema preenche o que sabe");
        t.Find("[data-flutuante=paciente]").ClassList.Should().Contain("modal--acao").And.Contain("modal--detalhe", "a ficha tem mais de 2 campos: pop-out grande, não painel lateral");
    }

    [Fact]
    public void Pacientes_cpf_buscado_vira_o_cpf_do_cadastro()
    {
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.Find("#pa-busca").Input("999.888.777-66"));
        Esperar(t, () => t.FindAll("[data-acao=cadastrar-da-busca]").Count == 1);
        t.Find("[data-acao=cadastrar-da-busca]").TextContent.Trim().Should().Be("Cadastrar com este CPF");

        NaFila(t, () => t.Find("[data-acao=cadastrar-da-busca]").Click());
        Esperar(t, () => t.FindAll("#pa-nome").Count == 1);
        t.Find("#pa-nome").GetAttribute("value").Should().BeNullOrEmpty("número não vira nome");
        t.Markup.Should().Contain("99988877766");
    }

    [Fact]
    public void Entradas_e_saidas_tem_o_que_entrou_saiu_e_o_saldo_do_dia_sem_abrir_nem_fechar_caixa()
    {
        // Caixa simples (dono, 26/11/2026): a tela do caixa do balcão virou Entradas e saídas.
        var t = Abrir<EntradasESaidas>(x => x.FindAll("[data-numero]").Count > 0);
        t.FindAll("[data-numero]").Select(n => n.GetAttribute("data-numero")).Should().Equal("entrou", "saiu", "saldo");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Entrou", "Saiu", "Saldo do dia");
        t.FindAll("[data-acao=abrir], [data-acao=fechar]").Should().BeEmpty();
        t.Markup.Should().NotContain("Abrir o caixa").And.NotContain("Fechar o caixa");
    }
}
