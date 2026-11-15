using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// As telas da recepção sobre a prévia (o motor de verdade sobre dados fictícios em memória; hoje é quinta, 12/11/2026, 10h).
/// A regra é do motor (RecepcaoNoBancoTests); aqui, o que a tela promete: o esqueleto da v6, nenhum valor em dinheiro, e o
/// caminho da chegada ao atendido com a guia enviada ao faturamento.
/// </summary>
public class RecepcaoTelaTests : ContextoDasTelas
{
    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto)
        where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void Recepcao_do_dia_tem_os_numeros_as_abas_e_a_fila_com_a_barra_de_passos_e_nenhum_valor()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.Find("h1").TextContent.Should().Be("Recepção");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("toda tela tem o ? que diz para que ela serve");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Agendados hoje", "Chegaram", "Aguardando", "Faltas");
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Split(' ')[0]).Should().StartWith("A");
        t.FindAll("tr[data-linha] [data-passos]").Should().NotBeEmpty("a fila com etapas é lista com a barra de passos (sem kanban)");
        t.Markup.Should().NotContain("R$", "a recepção não vê dinheiro");
        t.FindAll(".botao--principal").Should().BeEmpty("sem paciente escolhido não há ação principal");
    }

    [Fact]
    public void Chegada_confere_o_que_o_sistema_sabe_e_o_atendido_de_convenio_manda_a_guia_sem_mostrar_valor()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Lucas Henrique Barros", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("#ch-carteirinha").Count == 1);
        t.Find("#ch-telefone").GetAttribute("value").Should().Be("(00) 90009-1009", "o telefone vem do cadastro");
        t.Find("#ch-carteirinha").GetAttribute("value").Should().Be("AUR-0042-5523", "a carteirinha do convênio no dia vem do cadastro");
        t.FindAll(".detalhe__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar chegada");

        NaFila(t, () => t.Find("[data-acao=chegada]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.StartsWith("Chegada registrada", StringComparison.Ordinal)));

        NaFila(t, () => t.FindAll(".segmentado--abas [role=tab]").First(a => a.TextContent.StartsWith("Na clínica", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains("José Roberto Alves", StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("José Roberto Alves", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-acao=atendido]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=atendido]").Click());
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Guia enviada ao faturamento", StringComparison.Ordinal)));
        notificacoes.Itens.Should().NotContain(n => n.Texto.Contains("R$", StringComparison.Ordinal));
        t.Markup.Should().NotContain("R$");
    }

    [Fact]
    public void Agenda_mostra_o_dia_de_cada_profissional_o_livre_que_agenda_e_o_sem_grade()
    {
        var t = Abrir<Agenda>(x => x.FindAll("[data-coluna]").Count > 0);
        t.FindAll("[data-coluna] .agenda-col__nome").Select(c => c.TextContent).Should().Contain(["Dra. Lívia Moraes", "Psic. Rafael Queiroz"]);
        t.Find("[data-coluna]:last-child").TextContent.Should().Contain("Sem grade de atendimento");
        t.FindAll("button[data-livre]").Should().NotBeEmpty("um clique no horário livre agenda");
        t.FindAll(".pagina__cab .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Agendar");
        t.Markup.Should().NotContain("R$");

        NaFila(t, () => t.FindAll("button[data-livre]")[0].Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        t.Find("#ag-profissional").QuerySelector("option[selected]")!.TextContent.Should().NotBe("Escolha…", "o horário clicado já traz o profissional");
    }

    [Fact]
    public void Pacientes_busca_e_mostra_a_ficha_com_as_carteirinhas_sem_dado_de_dinheiro()
    {
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("tr[data-linha]").Should().HaveCountGreaterThan(10);
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Rui Valadares Neto", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-carteirinha]").Count == 1);
        t.Find("[data-carteirinha]").TextContent.Should().Contain("Costa Verde").And.Contain("Vencida");
        t.Markup.Should().NotContain("R$");
    }

    [Fact]
    public void Minha_agenda_mostra_os_pacientes_do_profissional_ligado_e_so_leitura()
    {
        var t = Abrir<MinhaAgenda>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.Find(".recepcao-data").TextContent.Should().StartWith("Dra. Lívia Moraes");
        t.FindAll("tr[data-situacao=chegou]").Should().NotBeEmpty("ela vê quem já chegou");
        t.FindAll(".botao--principal").Should().BeEmpty("a agenda do profissional é só leitura");
    }

    [Fact]
    public async Task O_sino_traz_o_que_pede_acao_da_recepcao_e_do_faturamento()
    {
        Services.GetRequiredService<IRelogio>();
        var central = Services.GetRequiredService<IAvisosDaCentral>();
        var avisos = await central.LerAsync();
        avisos.Itens.Should().Contain(a => a.Chave == "recepcao:confirmar:2026-11-13" && a.Href == "recepcao/agenda?visao=acao");
        avisos.Itens.Should().Contain(a => a.Chave == "recepcao:carteirinhas");
        avisos.Itens.Should().Contain(a => a.Chave == "faturamento:sem-guia" && a.Href == "faturamento/atendimentos-sem-guia");
        avisos.Itens.Where(a => a.Chave.StartsWith("recepcao:", StringComparison.Ordinal)).Should().OnlyContain(a => !(a.Apoio ?? string.Empty).Contains("R$", StringComparison.Ordinal));
    }
}
