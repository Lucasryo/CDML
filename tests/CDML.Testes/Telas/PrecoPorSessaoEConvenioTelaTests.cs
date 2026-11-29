using Bunit;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v91 (dono): o tipo Sessão no "Novo preço" (o 2º campo vira "Procedimento ou sessão" e lista só o cadastro novo), o cadastro
/// "Procedimentos e sessões" e a tabela de preços do convênio (por especialidade, exame e sessão). Sobre a prévia (dados fictícios).
/// </summary>
public class PrecoPorSessaoEConvenioTelaTests : ContextoDasTelas
{
    private IRenderedComponent<TelaDaTabelaDoParticular> Tabela()
    {
        var t = RenderComponent<TelaDaTabelaDoParticular>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=novo-preco]").Count > 0);
        return t;
    }

    private static List<string> OpcoesDo(IRenderedComponent<TelaDaTabelaDoParticular> t, string id)
    {
        t.Find(id).Click();
        return t.FindAll($"[data-escolha-popout='{id.TrimStart('#')}'] [role=option] .campo-escolha__rotulo").Select(o => o.TextContent.Trim()).ToList();
    }

    [Fact]
    public async Task Com_Sessao_o_segundo_campo_lista_so_os_procedimentos_e_sessoes()
    {
        var dados = await Services.GetRequiredService<ITabelaDoParticularNaTela>().LerAsync();
        var sessoes = dados.Sessoes.Select(s => s.Rotulo).ToList();
        sessoes.Should().Contain(["Infiltração", "Peeling químico"]);

        var t = Tabela();
        NaFila(t, () => t.Find("[data-acao=novo-preco]").Click());
        Esperar(t, () => t.FindAll("#np-especialidade").Count == 1);
        NaFila(t, () => t.Find("#np-tipo-Sessao").Click());
        Esperar(t, () => t.FindAll("#np-sessao").Count == 1);
        t.FindAll("#np-especialidade").Should().BeEmpty();
        t.FindAll("#np-exame").Should().BeEmpty();
        t.Find("label[for=np-sessao], #np-sessao-rotulo").TextContent.Should().Contain("Procedimento ou sessão");
        var opcoes = OpcoesDo(t, "#np-sessao");
        opcoes.Should().BeEquivalentTo(sessoes);
        opcoes.Should().NotIntersectWith(dados.Exames.Select(e => e.Rotulo)).And.NotIntersectWith(dados.Especialidades);
        t.FindAll("[data-foco]").Should().ContainSingle().Which.Id.Should().Be("np-sessao");

        // A linha do preço de sessão da prévia mostra o procedimento.
        t.Find("tr[data-preco='Infiltração'] [data-sessao]").TextContent.Trim().Should().Be("Infiltração");
    }

    [Fact]
    public async Task O_preco_de_sessao_fica_ligado_ao_procedimento()
    {
        var tabela = Services.GetRequiredService<ITabelaDoParticularNaTela>();
        var peeling = (await tabela.LerAsync()).Sessoes.Single(s => s.Rotulo == "Peeling químico");
        var t = Tabela();
        NaFila(t, () => t.Find("[data-acao=novo-preco]").Click());
        Esperar(t, () => t.FindAll("#np-especialidade").Count == 1);
        NaFila(t, () => t.Find("#np-tipo-Sessao").Click());
        Esperar(t, () => t.FindAll("#np-sessao").Count == 1);
        t.Find("#np-sessao").Click();
        NaFila(t, () => t.Find($"[data-escolha-popout=np-sessao] [data-opcao='{peeling.Id}']").Click());
        t.Find("#np-descricao").Input("Peeling de teste");
        t.Find("#np-valor").Change("313,00");
        NaFila(t, () => t.Find("[data-acao=confirmar-preco]").Click());
        Esperar(t, () => t.FindAll("tr[data-preco='Peeling de teste']").Count == 1);

        var gravado = (await tabela.LerAsync()).Precos.Single(p => p.Descricao == "Peeling de teste");
        (gravado.Tipo, gravado.TipoDeAtendimentoId, gravado.Especialidade).Should().Be((TipoDeAgendamento.Sessao, peeling.Id, (string?)null));
    }

    [Fact]
    public async Task A_tabela_do_convenio_mostra_so_os_precos_dele_sem_as_contas_do_balcao()
    {
        var particular = await Services.GetRequiredService<ITabelaDoParticularNaTela>().LerAsync();
        var convenio = particular.Convenios.Should().NotBeEmpty().And.Subject.First(c => c.Rotulo != "Cartão Fictício Mais"); // v92: o cartão sem ANS tem a tabela dele
        Services.GetRequiredService<NavigationManager>().NavigateTo($"configuracao/particular?convenio={convenio.Id}");

        var t = Tabela();
        t.Find("h1").TextContent.Should().Contain($"Preços do convênio {convenio.Rotulo}");
        t.FindAll("[data-preco]").Select(l => l.GetAttribute("data-preco")).Should().Contain(["Consulta (convênio)", "Infiltração (convênio)"])
            .And.NotContain(["Consulta em consultório", "Infiltração"], "o preço do particular fica na tabela do particular");
        t.Markup.Should().NotContain("Contas do balcão");
        t.FindAll("#tp-tabela-de").Should().ContainSingle("dá para trocar de tabela ali mesmo");
    }

    [Fact]
    public void Procedimentos_e_sessoes_lista_so_os_de_natureza_sessao()
    {
        var t = RenderComponent<ProcedimentosESessoes>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-procedimento]").Count > 0);
        t.FindAll("[data-procedimento]").Select(c => c.GetAttribute("data-procedimento")).Should().BeEquivalentTo(["Infiltração", "Peeling químico"]);
        t.Markup.Should().NotContain("Ultrassonografia", "exame fica em Especialidades e exames");

        NaFila(t, () => t.Find("[data-acao=novo-procedimento]").Click());
        Esperar(t, () => t.FindAll("#ps-nome").Count == 1);
        t.FindAll("#ps-especialidade").Should().ContainSingle();
        t.Find("#ps-duracao").GetAttribute("value").Should().Be("30");
    }

    [Fact]
    public void Procedimento_sem_nome_diz_procedimento_e_nao_tipo()
    {
        // QA de design v91: no cadastro "Procedimentos e sessões", o erro do nome vazio fala de procedimento ou sessão.
        var t = RenderComponent<ProcedimentosESessoes>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=novo-procedimento]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=novo-procedimento]").Click());
        Esperar(t, () => t.FindAll("#ps-nome").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-procedimento]").Click());
        Esperar(t, () => t.Markup.Contains("Dê um nome", StringComparison.Ordinal));
        t.Markup.Should().Contain("Dê um nome ao procedimento ou sessão (por exemplo: Infiltração).").And.NotContain("Dê um nome ao tipo");
        CDML.Dominio.Recepcao.TipoDeAtendimentoDaAgenda.FraseDoNomeVazio(TipoDeAgendamento.Consulta).Should().StartWith("Dê um nome ao tipo");
    }
}
