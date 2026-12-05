using Bunit;
using CDML.Web.Moldura;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// O Ctrl K acha paciente (item 7 da auditoria de UX): quem vê a recepção digita nome, CPF ou telefone e o paciente aparece
/// no grupo "Pacientes", entre as telas e as ações, com a ficha como destino e "Agendar para …". Dados inventados da prévia.
/// </summary>
public class ComandoComPacientesTests : ContextoDasTelas
{
    [Fact]
    public void Nome_digitado_traz_o_paciente_com_a_ficha_e_o_agendar()
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        c.Find(".comando__busca input").GetAttribute("placeholder").Should().Be("Paciente, tela ou ação…");
        NaFila(c, () => c.Find(".comando__busca input").Input("Bento"));
        Esperar(c, () => c.FindAll("[data-comando-item=Pacientes]").Count > 0);
        var pacientes = c.FindAll("[data-comando-item=Pacientes]");
        pacientes[0].TextContent.Should().Contain("Bento");
        pacientes[0].GetAttribute("href").Should().StartWith("recepcao/pacientes?paciente=", "Enter abre a ficha");
        pacientes.Should().Contain(p => p.TextContent.Contains("Agendar para", StringComparison.Ordinal) && p.GetAttribute("href")!.StartsWith("recepcao/agenda?acao=agendar&paciente=", StringComparison.Ordinal));
        c.FindAll("[data-mov-grupo]").Select(g => g.GetAttribute("aria-label")).Should().Contain("Pacientes");
    }

    [Fact]
    public void Nome_com_letra_trocada_traz_o_paciente_marcado_como_nome_parecido()
    {
        // v113: a busca que perdoa erro de digitação. "Bemto" não é trecho de nenhum nome; o Bento vem como parecido, marcado.
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input("Bemto"));
        Esperar(c, () => c.FindAll("[data-comando-item=Pacientes]").Count > 0);
        var primeiro = c.FindAll("[data-comando-item=Pacientes]")[0];
        primeiro.TextContent.Should().Contain("Bento").And.Contain(CDML.Web.Telas.Recepcao.Parecido.Marca);
        NaFila(c, () => c.Find(".comando__busca input").Input("Bento"));
        Esperar(c, () => c.FindAll("[data-comando-item=Pacientes]").Count > 0 && !c.FindAll("[data-comando-item=Pacientes]")[0].TextContent.Contains(CDML.Web.Telas.Recepcao.Parecido.Marca, StringComparison.Ordinal));
        c.FindAll("[data-comando-item=Pacientes]")[0].TextContent.Should().Contain("Bento", "o exato vem sem a marca");
    }

    [Fact]
    public void Uma_letra_so_nao_busca_paciente()
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input("B"));
        c.FindAll("[data-comando-item=Pacientes]").Should().BeEmpty();
        Comando.BuscaDePaciente("Bo").Should().BeTrue();
        Comando.BuscaDePaciente("123").Should().BeFalse("número só a partir de 4 dígitos, como no formulário");
        Comando.BuscaDePaciente("1234").Should().BeTrue();
    }

    [Fact]
    public void Sem_nada_digitado_as_telas_recentes_vem_primeiro_sem_a_atual()
    {
        IReadOnlyList<ItemDoMenu> recentes = [MenuDoSistema.Todos.Single(i => i.Href == "recepcao/agenda"), MenuDoSistema.Todos.Single(i => i.Href == "recepcao/pacientes"), MenuDoSistema.Todos.Single(i => i.Href == "recepcao/caixa")];
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true).Add(x => x.Recentes, recentes));
        c.FindAll("[data-mov-grupo]").Select(g => g.GetAttribute("aria-label")).First().Should().Be("Recentes");
        c.FindAll("[data-comando-item=Recentes]").Select(i => i.TextContent).Should().Equal(["Pacientes", "Entradas e saídas"], "a primeira é a tela atual e não entra");
        NaFila(c, () => c.Find(".comando__busca input").Input("agen"));
        c.FindAll("[data-comando-item=Recentes]").Should().BeEmpty("digitando, a busca manda");
    }

    [Fact]
    public void Receita_acha_Documentos_pelo_sinonimo_e_diz_a_palavra()
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input("receita"));
        var docs = c.FindAll("[data-comando-item='Ir para']").Where(i => i.GetAttribute("href") == "consultorio/documentos").ToList();
        docs.Should().ContainSingle("avaliação v41: \"receita\" não achava nada");
        docs[0].TextContent.Should().Contain("Documentos").And.Contain("receita", "a palavra achada aparece ao lado");
        NaFila(c, () => c.Find(".comando__busca input").Input("recebimento"));
        c.FindAll("[data-comando-item]").Select(i => i.GetAttribute("href")).Should().Contain(["receber", "receber?acao=receber"]);
    }

    [Theory]
    [InlineData("procedimentos")]
    [InlineData("sessão")]
    [InlineData("sessoes")]
    public void Procedimentos_e_sessoes_acha_Servicos_e_precos(string termo)
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input(termo));
        c.FindAll("[data-comando-item='Ir para']").Select(i => i.GetAttribute("href"))
            .Should().Contain("configuracao/servicos-e-precos", "v91: o cadastro novo fica em Serviços e preços");
    }

    [Fact]
    public void Todo_sinonimo_aponta_para_uma_tela_do_menu()
    {
        var enderecos = MenuDoSistema.Todos.SelectMany(i => i.Enderecos).ToHashSet(StringComparer.Ordinal);
        MenuDoSistema.Sinonimos.Keys.Should().OnlyContain(h => enderecos.Contains(h));
    }

    [Fact]
    public void Busca_sem_resultado_diz_que_nao_achou_e_o_que_tentar()
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input("xqzw"));
        Esperar(c, () => c.FindAll("[data-comando-vazio]").Count > 0);
        c.Find("[data-comando-vazio]").TextContent.Should().Contain("Nada encontrado para “xqzw”").And.Contain("receita", "D077: o vazio ensina o que buscar");
    }
}
