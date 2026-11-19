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
        IReadOnlyList<ItemDoMenu> recentes = [MenuDoSistema.Todos.Single(i => i.Href == "recepcao/agenda"), MenuDoSistema.Todos.Single(i => i.Href == "recepcao/pacientes"), MenuDoSistema.Todos.Single(i => i.Href == "caixa")];
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true).Add(x => x.Recentes, recentes));
        c.FindAll("[data-mov-grupo]").Select(g => g.GetAttribute("aria-label")).First().Should().Be("Recentes");
        c.FindAll("[data-comando-item=Recentes]").Select(i => i.TextContent).Should().Equal(["Pacientes", "Caixa do dia"], "a primeira é a tela atual e não entra");
        NaFila(c, () => c.Find(".comando__busca input").Input("agen"));
        c.FindAll("[data-comando-item=Recentes]").Should().BeEmpty("digitando, a busca manda");
    }
}
