using Bunit;
using CDML.Web.Design;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v108 (dono, 03/12/2026: "esses seletores estão muito feios"): as escolhas com mais de 4 opções saem das pílulas. Lista em
/// linhas, grade de opções que recolhe em "Trocar" e a faixa de dias com os horários em Manhã e Tarde. Dados inventados.
/// </summary>
public class EscolhasV108Tests : ContextoDasTelas
{
    [Fact]
    public void Lista_so_aplica_tem_seta_e_nao_marca_e_a_linha_de_agora_vira_selo()
    {
        string? escolhido = null;
        var c = RenderComponent<ListaDeEscolha>(p => p
            .Add(x => x.Id, "hoje").Add(x => x.Rotulo, "Hoje").Add(x => x.SoAplica, true)
            .Add(x => x.Itens, new[] { new ItemDeEscolha("a", "Paciente Um", "08:00", "Atendido"), new ItemDeEscolha("b", "Paciente Dois", "08:30", "Em atendimento", Destaque: true) })
            .Add(x => x.OnEscolher, v => escolhido = v));

        c.Find(".escolha-lista__titulo").TextContent.Should().Contain("Hoje").And.Contain("2");
        var linhas = c.FindAll("[data-lista-de-escolha=hoje] button[data-valor]");
        linhas.Should().HaveCount(2);
        linhas[0].HasAttribute("aria-pressed").Should().BeFalse("um clique aplica e segue: nada fica marcado");
        linhas[1].ClassList.Should().Contain("escolha-linha--agora");
        linhas[1].QuerySelector(".selo")!.TextContent.Should().Be("Em atendimento");
        c.FindAll("[data-busca-da-lista]").Should().BeEmpty("com 2 linhas a lista cabe à vista");
        linhas[1].Click();
        escolhido.Should().Be("b");
    }

    [Fact]
    public void Lista_com_mais_de_6_tem_busca_sem_acento_e_grupos_com_titulo()
    {
        var itens = Enumerable.Range(1, 6).Select(n => new ItemDeEscolha($"c{n}", $"Modelo {n}", Grupo: "Da clínica"))
            .Append(new ItemDeEscolha("m1", "Ecografia do pé", Grupo: "Meus modelos")).ToArray();
        var c = RenderComponent<ListaDeEscolha>(p => p.Add(x => x.Id, "mod").Add(x => x.Itens, itens).Add(x => x.Escolhido, "c2"));

        c.FindAll("[data-grupo]").Select(g => g.GetAttribute("data-grupo")).Should().Equal("Da clínica", "Meus modelos");
        c.Find("[data-valor=c2]").GetAttribute("aria-pressed").Should().Be("true");
        c.Find("[data-busca-da-lista]").Input("ecografia do pe");
        c.FindAll("button[data-valor]").Select(b => b.GetAttribute("data-valor")).Should().Equal("m1");
        c.Find("[data-busca-da-lista]").Input("xyz");
        c.Find("[data-lista-sem-achados]").TextContent.Should().Contain("xyz");
    }

    [Fact]
    public void Grade_marca_com_visto_recolhe_na_linha_e_trocar_reabre()
    {
        string? escolhido = null;
        var tipos = new[] { new Opcao("laudo", "Laudo"), new Opcao("atestado", "Atestado"), new Opcao("receita", "Receita"), new Opcao("exame", "Pedido de exame"), new Opcao("termo", "Termo") };
        var c = RenderComponent<GradeDeOpcoes>(p => p.Add(x => x.Id, "tipo").Add(x => x.Rotulo, "Documento").Add(x => x.Itens, tipos)
            .Add(x => x.Recolher, true).Add(x => x.OnEscolher, v => escolhido = v));

        c.FindAll("[data-grade-de-opcoes=tipo] [role=radio]").Should().HaveCount(5);
        c.FindAll("[role=radio][tabindex='0']").Should().ContainSingle("só uma opção entra no Tab");
        c.Find("[data-valor=atestado]").Click();
        escolhido.Should().Be("atestado");

        c.SetParametersAndRender(p => p.Add(x => x.Escolhido, "atestado"));
        c.Find("[data-escolhido=tipo]").TextContent.Should().Contain("Documento").And.Contain("Atestado").And.Contain("Trocar");
        c.FindAll("[data-grade-de-opcoes=tipo]").Should().BeEmpty("escolhida, a grade vira uma linha e o passo seguinte ganha a vista");
        c.Find("[data-acao=trocar-tipo]").Click();
        c.Find("[data-valor=atestado]").GetAttribute("aria-checked").Should().Be("true");
    }

    [Fact]
    public void Faixa_mostra_7_dias_desde_hoje_risca_o_fechado_e_separa_manha_e_tarde()
    {
        var hoje = new DateOnly(2026, 12, 3); // quinta
        DateOnly? dia = null;
        string? hora = null;
        var c = RenderComponent<EscolhaDeHorario>(p => p
            .Add(x => x.Id, "q").Add(x => x.Hoje, hoje).Add(x => x.Dia, hoje)
            .Add(x => x.Situacao, d => d.DayOfWeek == DayOfWeek.Sunday ? SituacaoDoDia.SemAtendimento : SituacaoDoDia.Livre)
            .Add(x => x.Horas, new[] { new TimeOnly(11, 20), new TimeOnly(11, 40), new TimeOnly(14, 0) })
            .Add(x => x.Proxima, new TimeOnly(11, 20)).Add(x => x.Escolhida, new TimeOnly(14, 0))
            .Add(x => x.OnDia, d => dia = d).Add(x => x.OnHora, h => hora = h));

        var dias = c.FindAll("[data-dia-da-faixa]");
        dias.Should().HaveCount(7);
        dias[0].GetAttribute("data-dia-da-faixa").Should().Be("2026-12-03");
        dias[0].TextContent.Should().Contain("hoje");
        c.Find("[data-dia-da-faixa='2026-12-06']").HasAttribute("disabled").Should().BeTrue("domingo sem atendimento vem riscado");
        c.FindAll(".horas__titulo").Select(h => h.TextContent).Should().Equal("Manhã 2 livres", "Tarde 1 livre");
        c.Find("[data-hora-livre='11:20']").ClassList.Should().Contain("hora--proximo");
        c.Find("[data-hora-livre='14:00']").GetAttribute("aria-pressed").Should().Be("true");
        c.Find(".horas__legenda").TextContent.Should().Be("o próximo livre");

        c.Find("[data-acao=semana-anterior]").HasAttribute("disabled").Should().BeTrue("nunca antes de hoje");
        c.Find("[data-acao=semana-seguinte]").Click();
        c.Find("[data-dia-da-faixa]").GetAttribute("data-dia-da-faixa").Should().Be("2026-12-10");
        c.Find("[data-dia-da-faixa='2026-12-11']").Click();
        dia.Should().Be(new DateOnly(2026, 12, 11));
        c.Find("[data-hora-livre='11:40']").Click();
        hora.Should().Be("11:40");
    }
}
