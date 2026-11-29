using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Web.Design;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Convenios;

namespace CDML.Testes.Telas;

/// <summary>Convênios e preços sobre a prévia (dados fictícios, hoje = 12/11/2026): lista, novo convênio, preço retroativo e encerrar.</summary>
public class ConveniosTelaTests : ContextoDasTelas
{
    private Guid IdDe(string nome) => Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.Single(c => c.Nome == nome).ConvenioId;

    private IRenderedComponent<Tela> Abrir(string endereco = "configuracao/convenios")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(endereco);
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && !t.Markup.Contains("Carregando", StringComparison.Ordinal));
        return t;
    }

    private IRenderedComponent<Tela> AbrirConvenio(string nome) => Abrir($"configuracao/convenios?convenio={IdDe(nome)}");

    [Fact]
    public void Abre_com_uma_linha_por_convenio_numa_caixa_so_ativo_pausado_e_encerrado_no_fim()
    {
        var t = Abrir();

        // Lista com fio, não cartões: uma tabela numa caixa só, uma linha por convênio.
        t.FindAll(".tabela-caixa").Should().ContainSingle().Which.QuerySelectorAll("table.tabela").Should().ContainSingle();
        t.FindAll(".cartao-convenio, .lista-convenios, .grade--2").Should().BeEmpty("os cartões em grade saíram");
        t.FindAll("thead th").Select(h => h.TextContent).Should().Equal("Convênio", "Tipo", "Envio e pagamento", "Autorização", "Preços e guias", "Situação");

        var linhas = t.FindAll("tbody tr[data-cartao-convenio]");
        linhas.Should().HaveCount(6);
        // v92: o cartão sem ANS diz que cobra como particular, sem prazos de guia nem autorização.
        var cartao = linhas.Single(c => c.TextContent.Contains("Cartão Fictício Mais", StringComparison.Ordinal));
        cartao.TextContent.Should().Contain("Sem ANS · cobra como particular").And.Contain("Sem guia TISS").And.NotContain("Envio em");
        linhas[^1].TextContent.Should().Contain("Convênio Fictício D");
        linhas[^1].QuerySelector("[data-situacao-da-linha] .chip")!.TextContent.Should().Be("Encerrado");
        linhas[^1].QuerySelector("[data-situacao-da-linha] .celula__sub")!.TextContent.Should().Be("em 30/06", "a data do encerramento fica no apoio, embaixo do selo");
        linhas[^1].GetAttribute("data-convenio").Should().Be("encerrado");
        var a = linhas.Single(c => c.TextContent.Contains("Convênio Fictício A", StringComparison.Ordinal));
        a.GetAttribute("data-convenio").Should().Be("ativo");
        a.GetAttribute("data-cartao-convenio").Should().Be(IdDe("Convênio Fictício A").ToString());
        a.TextContent.Should().Contain("ANS 999981").And.Contain("Envio em 60 dias").And.Contain("Pagamento em 30 dias");
        a.QuerySelector("[data-autorizacao]")!.TextContent.Should().Be("Em 2 procedimentos");
        a.QuerySelector("[data-precos-e-guias]")!.TextContent.Should().MatchRegex(@"^\d+ preços? valendo(\d+ guias? não registradas?)?$");
        a.QuerySelector(".chip")!.TextContent.Should().Be("Ativo");
        a.QuerySelectorAll("[data-situacao-da-linha] .celula__sub").Should().BeEmpty("só o encerrado tem data");
        linhas.Single(c => c.TextContent.Contains("Convênio Fictício C", StringComparison.Ordinal)).QuerySelector(".chip")!.TextContent.Should().Be("Pausado");
        t.FindAll("[data-acao=novo-convenio]").Should().ContainSingle();
    }

    [Fact]
    public void Juntar_mostra_as_contagens_sugere_o_ANS_do_que_sai_e_so_grava_ao_confirmar()
    {
        // v95 (dono): "Juntar com outro convênio…" no convênio aberto. Sai o Convênio Fictício A (operadora ANS, com preços); fica o Cartão.
        var t = AbrirConvenio("Convênio Fictício A");
        NaFila(t, () => t.Find("[data-acao=juntar]").Click());
        Esperar(t, () => t.FindAll("#jc-fica").Count == 1);
        t.Find("[data-acao=confirmar-juntar]").HasAttribute("disabled").Should().BeTrue("sem o convênio que fica, não há o que confirmar");
        t.Find("#jc-ans-sim").GetAttribute("aria-checked").Should().Be("true", "a sugestão é o valor do que sai");
        t.FindAll("#jc-fica option").Select(o => o.TextContent).Should().NotContain(x => x.Contains("Convênio Fictício A", StringComparison.Ordinal) || x.Contains("Convênio Fictício D", StringComparison.Ordinal),
            "nem ele mesmo nem o encerrado");

        var precosAntes = Services.GetRequiredService<FaturamentoDaPrevia>().Precos.Count(p => p.ConvenioId == IdDe("Convênio Fictício A"));
        NaFila(t, () => t.Find("#jc-fica").Change(IdDe("Cartão Fictício Mais").ToString()));
        Esperar(t, () => t.FindAll("[data-previa-da-juncao]").Count == 1);
        t.Find("[data-conta=precos]").TextContent.Should().Contain($"{precosAntes} preço");
        t.Find("[data-acao=confirmar-juntar]").HasAttribute("disabled").Should().BeFalse();
        // Prova negativa: escolher e ver a prévia não grava nada.
        Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.Single(c => c.Nome == "Convênio Fictício A").Situacao.Should().Be(SituacaoDoConvenio.Ativo);

        NaFila(t, () => t.Find("[data-acao=confirmar-juntar]").Click());
        Esperar(t, () => Services.GetRequiredService<NavigationManager>().Uri.EndsWith($"configuracao/convenios?convenio={IdDe("Cartão Fictício Mais")}", StringComparison.Ordinal));
        var previa = Services.GetRequiredService<FaturamentoDaPrevia>();
        var saiu = previa.Convenios.Single(c => c.Nome.StartsWith("Convênio Fictício A", StringComparison.Ordinal));
        (saiu.Situacao, saiu.Nome).Should().Be((SituacaoDoConvenio.Encerrado, "Convênio Fictício A (juntado em Cartão Fictício Mais)"));
        previa.Precos.Count(p => p.ConvenioId == IdDe("Cartão Fictício Mais")).Should().Be(precosAntes, "os preços passaram ao que fica");
    }

    [Fact]
    public void A_linha_inteira_abre_o_convenio_e_o_nome_e_o_link_para_o_teclado()
    {
        var t = Abrir();
        var id = IdDe("Convênio Fictício B");
        var linha = t.Find($"tr[data-cartao-convenio='{id}']");

        linha.ClassList.Should().Contain("clicavel");
        linha.QuerySelector("a[data-abrir-convenio]")!.GetAttribute("href").Should().Be($"configuracao/convenios?convenio={id}");
        linha.QuerySelector("a[data-abrir-convenio]")!.TextContent.Should().Be("Convênio Fictício B");

        // Achar e clicar no mesmo passo da fila do renderizador, e esperar a navegação: a linha pode ser redesenhada entre um e outro.
        NaFila(t, () => t.Find($"tr[data-cartao-convenio='{id}']").Click());

        Esperar(t, () => Services.GetRequiredService<NavigationManager>().Uri.EndsWith($"configuracao/convenios?convenio={id}", StringComparison.Ordinal));
    }

    [Fact]
    public void Convenio_aberto_mostra_a_tabela_com_a_vigencia_e_o_historico_na_linha_do_tempo()
    {
        var t = AbrirConvenio("Convênio Fictício A");

        var consulta = t.Find("[data-preco='10101012']");
        consulta.TextContent.Should().Contain("Consulta em consultório").And.Contain(Formato.Dinheiro(120.00m)).And.Contain("01/09/2026");
        t.Find("[data-preco='20104219']").TextContent.Should().Contain("exige autorização");

        consulta.QuerySelector("[data-acao=historico]")!.Click();
        // O histórico carrega depois do clique (leitura assíncrona): espera os itens antes de conferir.
        Esperar(t, () => t.FindAll("[data-popout-historico] .preco-item").Count > 0);
        var itens = t.FindAll("[data-popout-historico] .preco-item");
        itens.Select(i => i.QuerySelector(".preco-item__valor")!.TextContent).Should().Equal(Formato.Dinheiro(120.00m), Formato.Dinheiro(112.75m), Formato.Dinheiro(98.40m));
        itens[0].GetAttribute("data-vigencia").Should().Be("vigente");
        itens[1].QuerySelector(".preco-item__periodo")!.TextContent.Should().Be("01/04/2026 a 31/08/2026");
    }

    [Fact]
    public void Cria_um_convenio_e_ele_aparece_na_lista()
    {
        var t = Abrir();

        t.Find("[data-acao=novo-convenio]").Click();
        Esperar(t, () => t.FindAll("#nc-cadastro").Count == 1);
        var cadastro = t.Find("#nc-cadastro");
        cadastro.Change(cadastro.QuerySelectorAll("option").First(o => o.TextContent.Contains("Plano Saúde Exemplo", StringComparison.Ordinal)).GetAttribute("value"));
        t.Find("#nc-ans").Input("123");
        t.Find("[data-acao=criar-convenio]").Click();
        Esperar(t, () => t.FindAll("#nc-ans-erro").Count == 1);
        t.Find("#nc-ans-erro").TextContent.Should().Contain("6 números");

        t.Find("#nc-ans").Input("999986");
        t.Find("#nc-envio").Input("45");
        t.Find("[data-acao=criar-convenio]").Click();

        Esperar(t, () => t.FindAll("[data-cartao-convenio]").Count == 7); // v92: os 5 da prévia, o cartão sem ANS e o novo
        t.FindAll("tr[data-cartao-convenio]").Should().Contain(c => c.TextContent.Contains("Plano Saúde Exemplo", StringComparison.Ordinal) && c.TextContent.Contains("Envio em 45 dias", StringComparison.Ordinal));
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.StartsWith("Convênio configurado", StringComparison.Ordinal));
    }

    [Fact]
    public void Cadastra_um_convenio_novo_no_proprio_pop_out_sem_ir_a_Cadastros()
    {
        // B45: o "Novo convênio" só mandava a Cadastros, que não tem o tipo Convênio; a gerência não cadastrava convênio nenhum.
        var t = Abrir();

        t.Find("[data-acao=novo-convenio]").Click();
        Esperar(t, () => t.FindAll("#nc-cadastro").Count == 1);
        t.Find("#nc-cadastro").Change("novo");
        Esperar(t, () => t.FindAll("[data-convenio-novo]").Count == 1);
        t.Find("[data-acao=criar-convenio]").TextContent.Should().Contain("Cadastrar convênio");
        t.Find("#nc-ans").Input("999985");
        t.Find("[data-acao=criar-convenio]").Click();
        Esperar(t, () => t.FindAll("#nc-nome-erro").Count == 1);
        t.Find("#nc-nome-erro").TextContent.Should().Contain("nome do convênio");

        t.Find("#nc-nome").Input("Saúde Fictícia Mais");
        t.Find("[data-acao=criar-convenio]").Click();

        Esperar(t, () => t.FindAll("tr[data-cartao-convenio]").Any(c => c.TextContent.Contains("Saúde Fictícia Mais", StringComparison.Ordinal)));
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.StartsWith("Convênio cadastrado", StringComparison.Ordinal));
    }

    [Fact]
    public void Novo_preco_com_data_passada_avisa_que_guias_baixadas_nao_mudam_e_salva()
    {
        var t = AbrirConvenio("Convênio Fictício A");

        t.Find("[data-preco='40101010'] [data-acao=novo-preco]").Click();
        Esperar(t, () => t.FindAll("#np-valor").Count == 1);
        t.Find("#np-desde").GetAttribute("value").Should().Be("01/12/2026", "o início vem com o 1º dia do mês seguinte");
        t.FindAll("[data-aviso-retroativo]").Should().BeEmpty();

        t.Find("#np-desde").Change("01/11/2026");
        // O aviso só aparece no redesenho que a troca da data provoca: espera, em vez de procurar na hora.
        Esperar(t, () => t.FindAll("[data-aviso-retroativo]").Count == 1);
        var aviso = t.Find("[data-aviso-retroativo]");
        aviso.TextContent.Should().Contain("Vale desde uma data passada, 01/11/2026").And.Contain("Guias já registradas não mudam de valor");
        t.Find("[data-aviso-anterior]").TextContent.Should().Contain(Formato.Dinheiro(38.90m)).And.Contain("termina em 31/10/2026");

        t.Find("#np-valor").Change("42,50");
        t.Find("[data-acao=salvar-preco]").Click();

        Esperar(t, () => t.Find("[data-preco='40101010']").TextContent.Contains(Formato.Dinheiro(42.50m), StringComparison.Ordinal));
        t.Find("[data-preco='40101010']").TextContent.Should().Contain("01/11/2026");
        t.Find("[data-preco='40101010'] [data-acao=historico]").Click();
        // O histórico carrega depois do clique (leitura assíncrona): espera os itens antes de conferir.
        Esperar(t, () => t.FindAll("[data-popout-historico] .preco-item__periodo").Count == 2);
        t.FindAll("[data-popout-historico] .preco-item__periodo").Select(p => p.TextContent).Should().Equal("desde 01/11/2026 · valendo", "01/01/2026 a 31/10/2026");
    }

    [Fact]
    public void Preco_que_comeca_antes_do_anterior_e_recusado_no_campo_da_data()
    {
        var t = AbrirConvenio("Convênio Fictício A");

        t.Find("[data-preco='10101012'] [data-acao=novo-preco]").Click();
        Esperar(t, () => t.FindAll("#np-valor").Count == 1);
        t.Find("#np-desde").Change("01/08/2026");
        t.Find("#np-valor").Change("125,00");
        t.Find("[data-acao=salvar-preco]").Click();

        Esperar(t, () => t.FindAll("#np-desde-erro").Count == 1);
        t.Find("#np-desde-erro").TextContent.Should().Contain("Já existe preço para este procedimento desde 01/09/2026");
    }

    [Fact]
    public void Encerrar_pede_confirmacao_clara_de_que_e_definitivo_e_so_encerra_ao_confirmar()
    {
        var t = AbrirConvenio("Convênio Fictício B");

        t.Find("[data-acao=encerrar]").Click();
        Esperar(t, () => t.FindAll("[data-aviso-encerrar]").Count == 1);
        t.Markup.Should().Contain("Encerrar é definitivo: convênio encerrado não volta.");
        t.Find("[data-aviso-encerrar]").TextContent.Should().Contain("não pode ser reativado").And.Contain("Pausar");
        t.Find("#enc-data").GetAttribute("value").Should().Be("12/11/2026");
        Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.Single(c => c.Nome == "Convênio Fictício B").Situacao.Should().Be(SituacaoDoConvenio.Ativo, "nada muda antes de confirmar");

        t.Find("[data-acao=confirmar-encerrar]").Click();

        Esperar(t, () => t.Find("[data-situacao-convenio]").TextContent == "Encerrado em 12/11");
        t.FindAll("[data-acao=pausar]").Should().BeEmpty("encerrado não pausa nem reativa");
        t.FindAll("[data-acao=novo-preco]").Should().BeEmpty("encerrado não recebe preço novo");
    }

    [Fact]
    public void Pausar_pergunta_antes_e_o_pausado_ganha_Reativar()
    {
        var t = AbrirConvenio("Operadora Exemplo");
        var camada = RenderComponent<CamadaDeDialogos>();

        t.Find("[data-acao=pausar]").Click();
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-acao=reativar]").Count == 1);
        t.Find("[data-situacao-convenio]").TextContent.Should().Be("Pausado");
    }

    [Fact]
    public void Sem_a_permissao_de_configurar_so_le()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = AbrirConvenio("Convênio Fictício A");

        t.FindAll("[data-acao=novo-preco]").Should().BeEmpty();
        t.FindAll("[data-acao=pausar]").Should().BeEmpty();
        t.FindAll("[data-acao=historico]").Should().NotBeEmpty("o histórico é leitura");
    }

    [Fact]
    public void Historico_mostra_quem_incluiu_e_quem_encerrou_cada_preco_e_quando()
    {
        var t = AbrirConvenio("Convênio Fictício A");
        t.Find("[data-preco='10101012'] [data-acao=historico]").Click();
        Esperar(t, () => t.FindAll("[data-popout-historico] .preco-item").Count > 0);

        var itens = t.FindAll("[data-popout-historico] .preco-item");
        itens[0].QuerySelector("[data-autoria]")!.TextContent.Should().Be("Incluído por Camila Rodrigues em 01/08/2026");
        itens[1].QuerySelector("[data-autoria]")!.TextContent.Should().Be("Incluído por Camila Rodrigues em 01/03/2026 · encerrado por Renata Gestora em 01/08/2026");
    }

    [Fact]
    public void Procedimento_na_url_marca_a_linha_e_abre_o_novo_preco()
    {
        var t = Abrir($"configuracao/convenios?convenio={IdDe("Convênio Fictício A")}&procedimento=40304361");

        t.Find("[data-preco='40304361']").GetAttribute("aria-current").Should().Be("true");
        t.Find("[data-flutuante=novo-preco]").TextContent.Should().Contain("Novo preço").And.Contain("40304361 · Hemograma");
    }

    [Fact]
    public void Procedimento_fora_da_tabela_abre_incluir_com_o_codigo_e_avisa_ao_fechar()
    {
        var t = Abrir($"configuracao/convenios?convenio={IdDe("Convênio Fictício A")}&procedimento=40302040");

        t.Find("#np-codigo").GetAttribute("value").Should().Be("40302040");
        t.Find("[data-flutuante=novo-preco]").TextContent.Should().Contain("Incluir procedimento");
        t.Find("[data-flutuante=novo-preco]").QuerySelectorAll("footer button").Single(b => b.TextContent.Trim() == "Cancelar").Click();
        Esperar(t, () => t.FindAll("[data-procedimento-sem-preco]").Count == 1);

        t.Find("[data-procedimento-sem-preco]").TextContent.Should().Contain("O procedimento 40302040 não está na tabela deste convênio");
        t.Find("[data-procedimento-sem-preco] button").Click();
        Esperar(t, () => t.FindAll("#np-codigo").Count == 1);
        t.Find("#np-codigo").GetAttribute("value").Should().Be("40302040");
    }

    [Fact]
    public void Procedimento_na_url_sem_permissao_so_marca_a_linha()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Abrir($"configuracao/convenios?convenio={IdDe("Convênio Fictício A")}&procedimento=40304361");

        t.Find("[data-preco='40304361']").GetAttribute("aria-current").Should().Be("true");
        t.FindAll("#np-valor").Should().BeEmpty();
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Ana Faturamento";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver or CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver;
    }
}
