using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// As portas juntadas do Financeiro (v88, "Tudo até segunda"), no modelo do Chefe (PortasJuntasTests): toda visão é uma tela que
/// existe, ninguém vê sem permissão, nenhuma tela em duas portas; a porta Convênios sai do menu sem convênio em uso; e a conta
/// recorrente nasce no "Nova conta" com "Repete todo mês". Sobre a prévia (dados inventados).
/// </summary>
public class PortasDoFinanceiroTests : ContextoDasTelas
{
    private sealed class Pessoa(Func<string, bool> pode) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa de teste";
        public bool Pode(string permissao) => pode(permissao);
    }

    [Fact]
    public void Toda_visao_aponta_para_uma_tela_que_existe_e_ninguem_ve_sem_permissao()
    {
        var todos = new Pessoa(_ => true);
        var ninguem = new Pessoa(_ => false);
        foreach (var visao in PortasDoFinanceiro.Todos.SelectMany(g => g.Visoes))
        {
            PermissaoDasTelas.PodeAbrir(todos, visao.Endereco).Should().BeTrue($"a visão {visao.Id} ({visao.Endereco}) precisa ser uma tela do sistema");
            PermissaoDasTelas.PodeAbrir(ninguem, visao.Endereco).Should().BeFalse($"{visao.Endereco} sem permissão nenhuma");
        }
    }

    [Fact]
    public void Nenhuma_tela_esta_em_duas_portas_nem_nas_do_Chefe() =>
        PortasDoFinanceiro.Todos.Concat(PortasDaAnaliseEGestao.Todos).SelectMany(g => g.Visoes).GroupBy(v => v.Endereco.Split('?')[0])
            .Where(g => g.Count() > 1).Select(g => g.Key).Should().BeEmpty();

    [Theory]
    [InlineData("faturamento/glosas?situacao=aberta", true)]
    [InlineData("faturamento", true)]
    [InlineData("configuracao/convenios", true)]
    [InlineData("faturamento/atendimentos-sem-guia", true)] // v107: a aba "Sem guia"
    [InlineData("receber", false)]
    public void O_item_Convenios_acende_em_todas_as_visoes_do_faturamento(string endereco, bool esperado) =>
        PortasDoFinanceiro.Convenios.Contem(endereco).Should().Be(esperado);

    [Fact]
    public void Sem_convenio_em_uso_a_porta_Convenios_sai_do_menu_e_o_resto_fica()
    {
        PortasDoFinanceiro.UsaConvenio([]).Should().BeFalse("clínica só do particular");
        PortasDoFinanceiro.UsaConvenio([SituacaoDoConvenio.Encerrado]).Should().BeFalse();
        PortasDoFinanceiro.UsaConvenio([SituacaoDoConvenio.Encerrado, SituacaoDoConvenio.Pausado]).Should().BeTrue("o pausado ainda tem guias no ciclo");

        var menu = MenuDoSistema.VisiveisPara(_ => true);
        var sem = PortasDoFinanceiro.SemOsConvenios(menu);
        sem.SelectMany(g => g.Itens).Where(i => PortasDoFinanceiro.EDoConvenio(i.Href)).Should().BeEmpty();
        sem.SelectMany(g => g.Itens).Select(i => i.Href).Should().Contain(["pagar", "receber", "configuracao/servicos-e-precos"], "só a porta Convênios sai");
        // v93 (adendo B): o cadastro dos convênios é a aba Convênios da porta e fica no menu, para criar o primeiro convênio.
        sem.SelectMany(g => g.Itens).Should().Contain(i => i.Enderecos.Contains("configuracao/convenios"));
        sem.Should().NotContain(g => g.Itens.Count == 0, "setor vazio some");
    }

    [Fact]
    public void Vendas_virou_Pacotes_e_Servicos_e_precos_abre_as_especialidades()
    {
        var todos = new Pessoa(_ => true);
        PermissaoDasTelas.PodeAbrir(todos, "vendas").Should().BeTrue();
        PermissaoDasTelas.PodeAbrir(todos, "configuracao/servicos-e-precos").Should().BeTrue();
        RotasDosRecursos.ChaveDa("vendas").Should().Be(CDML.Dominio.Recursos.CatalogoDeRecursos.Pacotes, "v89: o endereço da v88 abre os Pacotes");
        RotasDosRecursos.ChaveDa("configuracao/servicos-e-precos").Should().Be(RotasDosRecursos.ChaveDa("configuracao/especialidades"));
    }

    [Fact]
    public void Orcamentos_sai_do_menu_e_das_portas_e_nasce_desligado_mas_a_rota_continua()
    {
        PortasDoFinanceiro.Pacotes.Nome.Should().Be("Pacotes");
        PortasDoFinanceiro.Pacotes.Visoes.Select(v => v.Endereco).Should().Equal("pacotes");
        PortasDoFinanceiro.Todos.Concat(PortasDaAnaliseEGestao.Todos).SelectMany(g => g.Visoes)
            .Should().NotContain(v => v.Endereco.StartsWith("recepcao/orcamentos", StringComparison.Ordinal) || v.Rotulo.Contains("Orçamento", StringComparison.Ordinal));

        var menu = MenuDoSistema.VisiveisPara(_ => true).SelectMany(g => g.Itens).ToList();
        menu.Should().NotContain(i => i.Rotulo.Contains("Vendas", StringComparison.Ordinal) || i.Rotulo.Contains("Orçamento", StringComparison.Ordinal));
        menu.SelectMany(i => (i.Outros ?? []).Prepend(i.Href)).Should().NotContain(h => h.StartsWith("recepcao/orcamentos", StringComparison.Ordinal));
        menu.Should().Contain(i => i.Rotulo == "Pacotes" && i.Href == "pacotes");

        CDML.Dominio.Recursos.CatalogoDeRecursos.Achar(CDML.Dominio.Recursos.CatalogoDeRecursos.Orcamentos)!.LigadoPorPadrao.Should().BeFalse();
        PermissaoDasTelas.PodeAbrir(new Pessoa(_ => true), "recepcao/orcamentos").Should().BeTrue("quem tem o link antigo ainda abre (com o recurso ligado)");
    }

    [Fact]
    public void Pacotes_busca_o_paciente_com_a_mesma_escolha_do_Agendar()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("pacotes");
        var t = RenderComponent<Pacotes>();
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        t.FindAll("#pac-busca").Should().BeEmpty("a busca própria (caixas cinzas) saiu");
        t.FindAll("[data-porta=pacotes] a").Should().BeEmpty("uma visão só: a porta não desenha abas");
        NaFila(t, () => t.Find("#ep-busca").Input("Be"));
        Esperar(t, () => t.FindAll("[data-achados] [data-achado]").Count > 0);
        NaFila(t, () => t.Find("[data-achados] [data-achado]").Click());
        Esperar(t, () => t.FindAll("[data-paciente-escolhido]").Count == 1);
        t.FindAll("#ep-busca").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=trocar-paciente]").Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        t.FindAll("[data-escolha-o-paciente]").Should().ContainSingle();
    }

    [Fact]
    public void Contas_a_pagar_mostra_a_porta_com_Contas_e_Recorrentes()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("pagar");
        var t = RenderComponent<ContasAPagar>();
        Esperar(t, () => t.FindAll("[data-porta=pagar] a").Count == 2);
        t.FindAll("[data-porta=pagar] a").Select(a => (a.TextContent, a.GetAttribute("href"), a.GetAttribute("aria-current")))
            .Should().Equal(("Contas", "pagar", "page"), ("Recorrentes", "recorrentes", null));
    }

    [Fact]
    public void Repete_todo_mes_cria_a_recorrente_com_o_dia_do_vencimento_e_some_com_as_parcelas()
    {
        var pedidos = new List<ComandoDeRecorrente>();
        Services.AddScoped<IContasAPagar>(sp => Espia.De<IContasAPagar>(ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAPagarDaPrevia>(sp),
            nameof(IContasAPagar.CriarRecorrenteAsync), a => pedidos.Add((ComandoDeRecorrente)a[0]!),
            _ => Task.FromResult(ResultadoDaAcao.Feito("Conta recorrente criada."))));
        Services.GetRequiredService<NavigationManager>().NavigateTo("pagar");
        var t = RenderComponent<ContasAPagar>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0);
        NaFila(t, () => t.Find("[data-acao=lancar]").Click());
        Esperar(t, () => t.FindAll("#nc-quem").Count == 1);

        EscolherNoChip(t, "nc-quem", "Distribuidora Medilar");
        NaFila(t, () => t.Find("#nc-valor").Change("890,00"));
        NaFila(t, () => t.Find("#nc-venc").Change("15/12/2026"));
        NaFila(t, () => t.Find("[data-acao=repete-todo-mes]").Click());
        Esperar(t, () => t.FindAll("#nc-parcelas").Count == 0);
        t.Find("[data-repete]").TextContent.Should().Contain("todo dia 15");
        t.Find("[data-acao=confirmar-nova-conta]").TextContent.Trim().Should().Be("Lançar todo mês");

        // Sem categoria: a recorrente precisa dela (vale para todo mês); nada é pedido ao serviço.
        if (t.Find("#nc-cat").TextContent.Contains("Escolha a categoria", StringComparison.Ordinal))
        {
            NaFila(t, () => t.Find("[data-acao=confirmar-nova-conta]").Click());
            Esperar(t, () => t.Markup.Contains("ela vale para todo mês", StringComparison.Ordinal));
            pedidos.Should().BeEmpty();
            EscolherNoChip(t, "nc-cat", "Equipamentos");
        }

        NaFila(t, () => t.Find("[data-acao=confirmar-nova-conta]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=nova-conta]").Count == 0);
        pedidos.Should().ContainSingle().Which.Should().Match<ComandoDeRecorrente>(c =>
            c.Valor == 890m && c.DiaDoVencimento == 15 && c.Frequencia == FrequenciaDaRecorrencia.Mensal && c.CredorId != null && c.CategoriaId != null
            && c.Descricao!.Contains("Distribuidora Medilar"));
    }
}
