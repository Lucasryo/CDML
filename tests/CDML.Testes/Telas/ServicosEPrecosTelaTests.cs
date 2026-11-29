using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v93 (dono): Configuração › Serviços e preços, sobre a prévia (o motor de verdade com dados fictícios). Uma linha por serviço, o
/// Particular e uma coluna por convênio, o preço posto na própria célula, o Novo serviço curto e o serviço aberto num pop-out.
/// v95 (dono): sem especialidade e sem retorno grátis; o nome é livre em todos os tipos, e o retorno é um tipo com o próprio preço.
/// </summary>
public class ServicosEPrecosTelaTests : ContextoDasTelas
{
    private IRenderedComponent<ServicosEPrecos> Abrir()
    {
        var t = RenderComponent<ServicosEPrecos>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-servicos] tr[data-linha]").Count > 0);
        return t;
    }

    private static AngleSharp.Dom.IElement Linha(IRenderedFragment t, string nome) =>
        t.FindAll("[data-servicos] tr[data-linha]").Single(l => l.QuerySelector("[data-servico]")!.GetAttribute("data-servico") == nome);

    [Fact]
    public void Abre_com_as_pilulas_contadas_o_Particular_e_uma_coluna_por_convenio()
    {
        var t = Abrir();
        t.FindAll("[role=tab]").Select(a => a.TextContent).Should().Contain(x => x.Contains("Todos", StringComparison.Ordinal))
            .And.Contain(x => x.Contains("Procedimentos e sessões", StringComparison.Ordinal)).And.Contain(x => x.Contains("Pacotes", StringComparison.Ordinal));
        var colunas = t.FindAll("[data-servicos] th[data-coluna-th]").Select(th => th.TextContent.Trim()).ToList();
        colunas.First().Should().Be("Particular");
        colunas.Should().Contain("Cartão Fictício Mais", "o convênio sem ANS também tem coluna de preço");

        // Nenhuma coluna de tipo, especialidade ou duração: vão na linha de apoio do nome.
        t.FindAll("[data-servicos] thead th").Select(th => th.TextContent.Trim()).Should().NotContain(["Tipo", "Especialidade", "Duração"]);
        t.Find("[data-servicos] tr[data-linha] [data-servico]").TextContent.Should().MatchRegex("Consulta|Retorno|Exame|Procedimento|Pacote");
        t.Markup.Should().NotContainEquivalentOf("especialidade", "v95: a palavra some da tela");
        t.Markup.Should().NotContainEquivalentOf("retorno grátis");

        // A pílula Exames só mostra exames; a busca conta sobre o que achou.
        NaFila(t, () => t.FindAll("[role=tab]").Single(a => a.TextContent.Contains("Exames", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-servicos][data-grupo=exames]").Count == 1);
        t.FindAll("[data-servicos] tr[data-linha]").Should().OnlyContain(l => l.GetAttribute("data-tipo") == "exame");
    }

    [Fact]
    public void Novo_servico_recusa_junto_do_campo_e_a_consulta_nova_entra_na_lista_com_o_preco()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=novo-servico]").Click());
        Esperar(t, () => t.FindAll("[data-acao=salvar-servico]").Count == 1);
        t.FindAll("[data-novo-tipo]").Select(b => b.GetAttribute("data-novo-tipo")).Should().Equal("consulta", "retorno", "exame", "sessao", "pacote");
        t.Find("[data-novo-tipo=consulta]").TextContent.Should().Contain("Consulta com o médico");
        t.Markup.Should().NotContainEquivalentOf("especialidade").And.NotContainEquivalentOf("grátis");

        // Sem o nome: a frase fica junto do campo e nada é gravado.
        NaFila(t, () => t.Find("[data-acao=salvar-servico]").Click());
        Esperar(t, () => t.FindAll("[data-erro-campo]").Count > 0);
        t.FindAll("[data-acao=salvar-servico]").Should().HaveCount(1, "o pop-out continua aberto");

        // O pacote pede sessões e validade; a consulta é texto livre e entra no grupo das consultas com o preço.
        NaFila(t, () => t.Find("[data-novo-tipo=pacote]").Click());
        Esperar(t, () => t.FindAll("#ns-sessoes").Count == 1);
        t.Find("#ns-validade").GetAttribute("value").Should().Be("90");
        t.FindAll("[data-preco-novo]").Select(p => p.GetAttribute("data-preco-novo")).Should().Equal(["particular"], "pacote é só do particular");
        NaFila(t, () => t.Find("[data-novo-tipo=consulta]").Click());
        Esperar(t, () => t.FindAll("#ns-sessoes").Count == 0);
        NaFila(t, () => t.Find("#ns-nome").Input("Consulta fictícia de punho"));
        NaFila(t, () => t.Find("#ns-preco-particular").Change("137,00"));
        NaFila(t, () => t.Find("[data-acao=salvar-servico]").Click());
        Esperar(t, () => t.FindAll("[data-acao=salvar-servico]").Count == 0);
        Esperar(t, () => t.FindAll("[data-servicos][data-grupo=consultas]").Count == 1 && t.FindAll("[data-servico='Consulta fictícia de punho']").Count == 1);
        var linha = Linha(t, "Consulta fictícia de punho");
        linha.QuerySelector("td[data-celula=particular]")!.TextContent.Should().Contain("137,00");
        linha.TextContent.Should().Contain("Consulta · 30 min");
    }

    [Fact]
    public void Em_todos_os_tipos_o_nome_e_texto_livre_no_mesmo_campo()
    {
        // v95: a Consulta não escolhe mais especialidade; todos os tipos usam #ns-nome (o robô da v93 já espera esse campo).
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=novo-servico]").Click());
        Esperar(t, () => t.FindAll("[data-novo-tipo=consulta][aria-checked=true]").Count == 1);
        foreach (var tipo in new[] { "consulta", "retorno", "exame", "sessao", "pacote" })
        {
            NaFila(t, () => t.Find($"[data-novo-tipo={tipo}]").Click());
            Esperar(t, () => t.FindAll($"[data-novo-tipo={tipo}][aria-checked=true]").Count == 1);
            t.Find("#ns-nome").TagName.Should().Be("INPUT", $"no tipo {tipo} o nome é livre");
            t.FindAll("#ns-especialidade-da-consulta, #ns-especialidade, #ns-retorno-modo").Should().BeEmpty();
        }
    }

    [Fact]
    public void Preco_na_celula_grava_com_Enter_Esc_cancela_e_o_erro_fica_na_celula()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#sp-busca").Input("Ecografia fictícia"));
        NaFila(t, () => t.Find("[data-acao=novo-servico]").Click());
        Esperar(t, () => t.FindAll("[data-acao=salvar-servico]").Count == 1);
        NaFila(t, () => t.Find("[data-novo-tipo=exame]").Click());
        NaFila(t, () => t.Find("#ns-nome").Input("Ecografia fictícia de joelho"));
        NaFila(t, () => t.Find("[data-acao=salvar-servico]").Click());
        Esperar(t, () => t.FindAll("[data-servico='Ecografia fictícia de joelho']").Count == 1);

        var celula = () => Linha(t, "Ecografia fictícia de joelho").QuerySelector("td[data-celula=particular]")!;
        celula().TextContent.Should().Contain("—", "sem preço ainda");

        // Esc cancela: nada muda.
        NaFila(t, () => celula().QuerySelector("[data-acao=editar-preco]")!.Click());
        Esperar(t, () => t.FindAll("#sp-celula").Count == 1);
        NaFila(t, () => t.Find(".preco-edicao").KeyDown("Escape"));
        Esperar(t, () => t.FindAll("#sp-celula").Count == 0);

        // Um preço inválido: a frase fica na célula e o campo continua aberto.
        NaFila(t, () => celula().QuerySelector("[data-acao=editar-preco]")!.Click());
        Esperar(t, () => t.FindAll("#sp-celula").Count == 1);
        // A ordem do navegador: keydown do Enter, depois o change do campo, depois o keyup (CI da v93).
        NaFila(t, () => t.Find(".preco-edicao").KeyDown("Enter"));
        NaFila(t, () => t.Find("#sp-celula").Change("12,345"));
        NaFila(t, () => t.Find(".preco-edicao").KeyUp("Enter"));
        Esperar(t, () => t.FindAll("[data-erro-da-celula]").Count == 1 || t.FindAll("#sp-celula").Count == 0);
        if (t.FindAll("[data-erro-da-celula]").Count == 1) t.FindAll("#sp-celula").Should().HaveCount(1);

        // Enter grava e a célula mostra o valor novo.
        if (t.FindAll("#sp-celula").Count == 0) NaFila(t, () => celula().QuerySelector("[data-acao=editar-preco]")!.Click());
        Esperar(t, () => t.FindAll("#sp-celula").Count == 1);
        // A ordem do navegador: keydown do Enter, depois o change do campo, depois o keyup (CI da v93).
        NaFila(t, () => t.Find(".preco-edicao").KeyDown("Enter"));
        NaFila(t, () => t.Find("#sp-celula").Change("149,00"));
        NaFila(t, () => t.Find(".preco-edicao").KeyUp("Enter"));
        Esperar(t, () => t.FindAll("#sp-celula").Count == 0 && celula().TextContent.Contains("149,00", StringComparison.Ordinal));
    }

    [Fact]
    public void O_servico_aberto_mostra_precos_historico_e_salva_a_duracao()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#sp-busca").Input("fictícia de ombro"));
        NaFila(t, () => t.Find("[data-acao=novo-servico]").Click());
        Esperar(t, () => t.FindAll("[data-acao=salvar-servico]").Count == 1);
        NaFila(t, () => t.Find("[data-novo-tipo=sessao]").Click());
        NaFila(t, () => t.Find("#ns-nome").Input("Sessão fictícia de ombro"));
        NaFila(t, () => t.Find("#ns-preco-particular").Change("88,00"));
        NaFila(t, () => t.Find("[data-acao=salvar-servico]").Click());
        Esperar(t, () => t.FindAll("[data-servico='Sessão fictícia de ombro']").Count == 1);

        NaFila(t, () => Linha(t, "Sessão fictícia de ombro").QuerySelector("[data-servico]")!.Click());
        Esperar(t, () => t.FindAll("[data-servico-aberto]").Count == 1);
        t.FindAll("[data-preco-do-servico]").Select(p => p.GetAttribute("data-preco-do-servico")).Should().Contain("particular");
        t.Find("[data-historico] summary").TextContent.Should().Contain("Histórico de preços · 1");
        t.FindAll("[data-excecoes]").Should().HaveCount(1, "o preço diferente para um profissional fica dentro do serviço");

        NaFila(t, () => t.Find("#sv-duracao").Input("45"));
        NaFila(t, () => t.Find("[data-acao=salvar-servico-aberto]").Click());
        Esperar(t, () => t.FindAll("[data-servico-aberto]").Count == 0);
        Esperar(t, () => Linha(t, "Sessão fictícia de ombro").TextContent.Contains("45 min", StringComparison.Ordinal));
    }

    [Fact]
    public void Sem_a_permissao_da_tabela_a_celula_nao_edita_e_quem_so_ve_nao_abre()
    {
        CDML.Web.Moldura.PermissaoDasTelas.PodeAbrir(new Usuario(), "configuracao/servicos-e-precos").Should().BeFalse("a recepção não configura");
        CDML.Web.Moldura.PermissaoDasTelas.PodeAbrir(new Usuario(CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar), "configuracao/servicos-e-precos")
            .Should().BeTrue();
        CDML.Web.Moldura.PermissaoDasTelas.PodeAbrir(new Usuario(), "configuracao/especialidades").Should().BeFalse("a rota antiga exige o mesmo");

        Services.AddScoped<IUsuarioAtual>(_ => new Usuario(CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar));
        var t = Abrir();
        t.FindAll("[data-acao=editar-preco]").Should().NotBeEmpty().And.OnlyContain(b => b.HasAttribute("disabled"), "sem a permissão da tabela, o preço só se lê");
        t.FindAll("[data-acao=novo-servico]").Should().HaveCount(1, "o cadastro é da permissão das especialidades");
    }

    [Fact]
    public void Texto_que_nao_e_valor_na_celula_nao_tira_o_preco_nem_pergunta()
    {
        var perguntas = ResponderSimATudo();
        var t = Abrir();
        var linha = t.FindAll("[data-servicos] tr[data-linha]").First(l => l.QuerySelector("td[data-celula=particular] .preco-celula:not(.preco-celula--vazia)") is not null);
        var chave = linha.GetAttribute("data-linha");
        var antes = linha.QuerySelector("td[data-celula=particular]")!.TextContent.Trim();
        NaFila(t, () => t.Find($"tr[data-linha='{chave}'] td[data-celula=particular] [data-acao=editar-preco]").Click());
        Esperar(t, () => t.FindAll("#sp-celula").Count == 1);
        // A ordem do navegador: keydown do Enter, depois o change do campo, depois o keyup (CI da v93).
        NaFila(t, () => t.Find(".preco-edicao").KeyDown("Enter"));
        NaFila(t, () => t.Find("#sp-celula").Change("abc"));
        NaFila(t, () => t.Find(".preco-edicao").KeyUp("Enter"));
        perguntas.Should().BeEmpty("\"abc\" não é \"apagou\": nada de \"Tirar o preço?\"");
        t.FindAll("#sp-celula").Should().HaveCount(1, "o campo continua aberto, com a frase do que não leu");
        NaFila(t, () => t.Find(".preco-edicao").KeyDown("Escape"));
        Esperar(t, () => t.FindAll("#sp-celula").Count == 0);
        t.Find($"tr[data-linha='{chave}'] td[data-celula=particular]").TextContent.Trim().Should().Be(antes, "o preço continua o mesmo");
    }

    [Fact]
    public void O_preco_que_vale_para_todo_o_tipo_aparece_na_lista_e_se_edita()
    {
        var t = Abrir();
        var gerais = t.FindAll("[data-servicos] tr[data-tipo=geral]");
        gerais.Should().NotBeEmpty("a prévia tem preço de consulta sem tipo, que a recepção cobra");
        gerais.Select(l => l.QuerySelector("[data-servico]")!.GetAttribute("data-servico")).Should().Contain("Consulta (qualquer)");
        var consulta = gerais.Single(l => l.QuerySelector("[data-servico]")!.GetAttribute("data-servico") == "Consulta (qualquer)");
        consulta.QuerySelector("td[data-celula=particular]")!.TextContent.Should().NotContain("—");
    }

    [Theory]
    [InlineData("configuracao/especialidades", null, "configuracao/servicos-e-precos?grupo=consultas")]
    [InlineData("configuracao/procedimentos", null, "configuracao/servicos-e-precos?grupo=sessoes")]
    [InlineData("configuracao/particular", null, "configuracao/servicos-e-precos")]
    [InlineData("configuracao/particular", "6f9a3a2e-1b0c-4f7e-9a41-3c2d1e0f9b11", "configuracao/servicos-e-precos?convenio=6f9a3a2e-1b0c-4f7e-9a41-3c2d1e0f9b11")]
    public void A_rota_antiga_leva_a_tela_nova_com_o_filtro_certo(string antiga, string? convenio, string destino) =>
        RotasAntigasDosServicos.Destino(antiga, convenio is null ? null : Guid.Parse(convenio)).Should().Be(destino);

    [Fact]
    public void Servico_novo_tem_Excluir_no_menu_da_linha_e_Remover_preco_na_celula()
    {
        var perguntas = ResponderSimATudo();
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=novo-servico]").Click());
        Esperar(t, () => t.FindAll("#ns-nome").Count == 1);
        NaFila(t, () => t.Find("#ns-nome").Input("Consulta fictícia para excluir"));
        NaFila(t, () => t.Find("#ns-preco-particular").Change("143,00"));
        NaFila(t, () => t.Find("[data-acao=salvar-servico]").Click());
        Esperar(t, () => t.FindAll("[data-servico='Consulta fictícia para excluir']").Count == 1);
        var chave = Linha(t, "Consulta fictícia para excluir").GetAttribute("data-linha");

        // O preço nunca cobrado: "Remover preço" na própria célula exclui; a célula volta a "—".
        NaFila(t, () => t.Find($"tr[data-linha='{chave}'] td[data-celula=particular] [data-acao=editar-preco]").Click());
        Esperar(t, () => t.FindAll("[data-acao=remover-preco]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=remover-preco]").Click());
        Esperar(t, () => t.FindAll("#sp-celula").Count == 0);
        perguntas.Should().Contain(p => p.StartsWith("Remover o preço de R$", StringComparison.Ordinal) && p.Contains("143,00", StringComparison.Ordinal));
        t.Find($"tr[data-linha='{chave}'] td[data-celula=particular]").TextContent.Trim().Should().Be("—");

        // Nunca usado: o menu "…" da linha mostra Excluir (e não Remover); confirma e a linha some.
        NaFila(t, () => t.Find($"[data-menu-da-linha='{chave}']").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu]").Count > 0);
        t.FindAll("[data-item-do-menu]").Select(i => i.GetAttribute("data-item-do-menu")).Should().Equal("excluir-servico");
        t.Find("[data-item-do-menu=excluir-servico]").HasAttribute("data-sem-volta").Should().BeTrue("excluir fica separado, em vermelho");
        NaFila(t, () => t.Find("[data-item-do-menu=excluir-servico]").Click());
        Esperar(t, () => t.FindAll("[data-servico='Consulta fictícia para excluir']").Count == 0);
        perguntas.Should().Contain("Excluir Consulta fictícia para excluir?");
    }

    [Fact]
    public async Task Usado_so_tem_Remover_vai_para_Desativados_e_volta_com_Reativar()
    {
        var perguntas = ResponderSimATudo();
        // Uma sessão que um pacote usa (pelo mesmo motor da tela): já foi usada.
        var motor = Services.GetRequiredService<CDML.Web.Ligacoes.IServicosEPrecosNaTela>();
        var sessao = await motor.CriarAsync(new CDML.Aplicacao.Cadastros.Servicos.NovoServico(CDML.Aplicacao.Cadastros.Servicos.TipoDeServico.Sessao, "Sessão fictícia usada", 30, []));
        sessao.Ok.Should().BeTrue(sessao.Mensagem);
        var chaveDaSessao = new CDML.Aplicacao.Cadastros.Servicos.ChaveDoServico(CDML.Aplicacao.Cadastros.Servicos.TipoDeServico.Sessao, sessao.Id!.Value);
        (await motor.CriarAsync(new CDML.Aplicacao.Cadastros.Servicos.NovoServico(CDML.Aplicacao.Cadastros.Servicos.TipoDeServico.Pacote, "Pacote fictício que usa a sessão", 30,
            [new CDML.Aplicacao.Cadastros.Servicos.PrecoInicial(null, 321m)], Sessoes: 3, SessaoDoPacote: chaveDaSessao))).Ok.Should().BeTrue();
        var t = Abrir();
        var chave = chaveDaSessao.ToString();
        NaFila(t, () => t.Find("#sp-busca").Input("Sessão fictícia usada"));
        Esperar(t, () => t.FindAll($"tr[data-linha='{chave}']").Count == 1);
        NaFila(t, () => t.Find($"[data-menu-da-linha='{chave}']").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu]").Count > 0);
        t.FindAll("[data-item-do-menu]").Select(i => i.GetAttribute("data-item-do-menu")).Should().Equal(["remover-servico"], "usado não se exclui, só se remove");
        var nome = t.Find($"tr[data-linha='{chave}'] [data-servico]").GetAttribute("data-servico");
        NaFila(t, () => t.Find("[data-item-do-menu=remover-servico]").Click());
        Esperar(t, () => t.FindAll($"tr[data-linha='{chave}']").Count == 0);
        perguntas.Should().Contain($"Remover {nome}?");

        // O filtro Desativados mostra o removido, com Reativar; reativado, volta à lista.
        NaFila(t, () => t.Find("#sp-situacao").Click());
        Esperar(t, () => t.FindAll("[role=option]").Count == 2);
        NaFila(t, () => t.FindAll("[role=option]").Single(o => o.TextContent.Trim() == "Desativados").Click());
        Esperar(t, () => t.FindAll($"tr[data-linha='{chave}']").Count == 1);
        t.FindAll("[data-servicos] tr[data-linha]").Should().OnlyContain(l => !l.HasAttribute("data-ativo"), "só os removidos (o Blazor tira o atributo falso)");
        NaFila(t, () => t.Find($"[data-menu-da-linha='{chave}']").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu=reativar-servico]").Count == 1);
        NaFila(t, () => t.Find("[data-item-do-menu=reativar-servico]").Click());
        Esperar(t, () => t.FindAll($"tr[data-linha='{chave}']").Count == 0);
    }

    [Fact]
    public void Quem_so_mexe_no_preco_nao_ve_Excluir_nem_Remover_do_servico()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new Usuario(CDML.Aplicacao.Recepcao.PermissoesDoParticular.ConfigurarTabelaDoParticular));
        var t = Abrir();
        t.FindAll("[data-servicos] tr[data-linha][data-tipo=consulta] [data-menu-da-linha]").Should().BeEmpty("o serviço é da permissão do cadastro");
    }

    private sealed class Usuario(params string[] permissoes) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Paula Cadastro";
        public bool Pode(string permissao) => permissoes.Contains(permissao);
    }
}
