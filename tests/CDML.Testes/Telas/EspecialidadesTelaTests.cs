using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Especialidades;

namespace CDML.Testes.Telas;

/// <summary>
/// Especialidades e exames sobre a prévia (o motor de verdade sobre dados em memória, semeados pelo catálogo inicial): as abas
/// com contagem, a lista, a recusa junto do campo, os tipos de atendimento (só na clínica), o catálogo que não duplica e
/// a porta, que é só da gerência ("gerência configura", 16/11/2026).
/// </summary>
public class EspecialidadesTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir(string? aba = null)
    {
        if (aba is not null) Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"configuracao/especialidades?aba={aba}");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && (t.FindAll("[data-especialidade]").Count > 0 || t.FindAll("[data-tipo]").Count > 0));
        return t;
    }

    private static string Aba(IRenderedFragment t, string id) => t.Find($"#aba-{id}").TextContent.Replace(' ', ' ');

    [Fact]
    public void Abre_nas_especialidades_do_catalogo_com_as_abas_contadas_e_quem_as_usa()
    {
        var t = Abrir();

        Aba(t, "especialidades").Should().Be("Especialidades 12");
        t.FindAll("#aba-parceria").Should().BeEmpty("os exames em parceria saíram do sistema (22/11/2026)");
        var nomes = DeTodasAsPaginas(t, f => f.FindAll("[data-especialidade]").Select(c => c.GetAttribute("data-especialidade")!));
        nomes.Should().Equal("Alergologia", "Angiologia", "Clínica geral", "Dermatologia", "Endocrinologia", "Fonoaudiologia", "Ginecologia", "Pediatria", "Psicologia",
            "Psiquiatria", "Urologia", "Coleta de exames");
        DeTodasAsPaginas(t, f => f.FindAll("[data-especialidade]").Select(c => c.TextContent))
            .Should().NotContain(x => x.Contains("Psicólogo(a)", StringComparison.Ordinal), "v90: o título livre saiu da lista; o apoio diz quem está ligado")
            .And.NotContain(x => x.Contains("infantil", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Formulario_recusa_junto_do_campo_e_a_nova_entra_na_lista()
    {
        var t = Abrir();
        t.Find("[data-acao=nova-especialidade]").Click();
        Esperar(t, () => t.FindAll("#es-nome").Count == 1);

        t.Find("[data-acao=salvar-especialidade]").Click();
        Esperar(t, () => t.FindAll("#es-nome-erro").Count == 1);
        t.Find("#es-nome-erro").TextContent.Should().Be("Dê o nome da especialidade (por exemplo: Pediatria).");

        t.Find("#es-nome").Input(" pediatria ");
        t.Find("[data-acao=salvar-especialidade]").Click();
        Esperar(t, () => t.Find("#es-nome-erro").TextContent.Contains("já está", StringComparison.Ordinal));
        t.Find("#es-nome-erro").TextContent.Should().Be("Pediatria já está no cadastro.");

        t.Find("#es-nome").Input("Nutrologia");
        t.Find("[data-acao=salvar-especialidade]").Click();
        Esperar(t, () => t.FindAll("#es-nome").Count == 0);
        Aba(t, "especialidades").Should().Be("Especialidades 13");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Nutrologia incluída nas especialidades.");
    }

    [Fact]
    public void Tipos_de_atendimento_so_na_clinica_e_o_tipo_novo_pede_a_duracao()
    {
        var t = Abrir("clinica");

        var tipos = DeTodasAsPaginas(t, f => f.FindAll("[data-tipo]").Select(c => c.GetAttribute("data-tipo")!));
        tipos.Should().Contain(["Ultrassonografia", "Eletrocardiograma", "Exame de sangue"]).And.NotContain(["Teste da orelhinha", "Mamografia"]);
        t.Markup.Should().NotContainEquivalentOf("parceria").And.NotContainEquivalentOf("convênios parceiros");

        t.Find("[data-acao=novo-tipo]").Click();
        Esperar(t, () => t.FindAll("#tp-nome").Count == 1);
        t.FindAll("[data-onde]").Should().BeEmpty("não há mais onde escolher: o tipo é feito na clínica");
        t.FindAll("[data-convenios-parceiros]").Should().BeEmpty();
        t.Find("#tp-nome").Input("Densitometria");
        t.Find("#tp-duracao").Input("20");
        t.Find("#tp-procedimento").Input("99990099");
        t.Find("[data-acao=salvar-tipo]").Click();
        Esperar(t, () => t.FindAll("#tp-nome").Count == 0);
        DeTodasAsPaginas(t, f => f.FindAll("[data-tipo]").Select(c => c.ParentElement!.TextContent))
            .Should().Contain(l => l.Contains("Densitometria", StringComparison.Ordinal) && l.Contains("TUSS 99990099", StringComparison.Ordinal) && l.Contains("20 min", StringComparison.Ordinal));
    }

    [Fact]
    public void Carregar_o_catalogo_pergunta_antes_e_resume_sem_duplicar()
    {
        var t = Abrir();
        t.Find("[data-acao=abrir-catalogo]").Click();
        Esperar(t, () => t.FindAll("[data-acao=carregar-catalogo]").Count == 1);
        t.Find("[data-flutuante=catalogo]").TextContent.Should().Contain("O que já existe, pelo nome, fica como está");

        t.Find("[data-acao=carregar-catalogo]").Click();
        Esperar(t, () => t.FindAll("[data-resumo-do-catalogo]").Count == 1);
        t.Find("[data-resumo-do-catalogo]").TextContent.Should().Contain("Catálogo carregado: 0 criados, 19 já existiam.");
        t.Find("[data-criados]").TextContent.Should().Be("Nenhum.");
        Aba(t, "especialidades").Should().Be("Especialidades 12", "nada duplicou");
    }

    [Fact]
    public void A_porta_e_da_gerencia_a_recepcao_que_configura_a_agenda_nao_abre_nem_ve_os_botoes()
    {
        var recepcao = new SoVe();
        CDML.Web.Moldura.PermissaoDasTelas.PodeAbrir(recepcao, "configuracao/especialidades").Should().BeFalse("\"gerência configura\" (16/11/2026)");
        CDML.Web.Moldura.PermissaoDasTelas.PodeAbrir(new UsuarioDeTeste(CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar), "configuracao/especialidades")
            .Should().BeTrue();

        // Mesmo desenhada fora da rota, sem a permissão de configurar a tela só lê.
        Services.AddScoped<IUsuarioAtual>(_ => recepcao);
        var t = Abrir();
        t.FindAll("[data-acao=nova-especialidade]").Should().BeEmpty();
        t.FindAll("[data-acao=abrir-catalogo]").Should().BeEmpty();
        t.FindAll("[data-acao=editar-especialidade]").Should().BeEmpty();
        t.FindAll("[data-especialidade]").Should().NotBeEmpty();
    }

    [Fact]
    public void Desativar_tipo_de_atendimento_pergunta_antes_e_voltar_nao_muda_nada()
    {
        var t = Abrir("clinica");
        var camada = RenderComponent<CamadaDeDialogos>();
        var nome = t.FindAll("[data-tipo]")[0].GetAttribute("data-tipo")!;
        IElement Linha() => t.FindAll("[data-tipo]").Single(c => c.GetAttribute("data-tipo") == nome).ParentElement!;

        NaFila(t, () => Linha().QuerySelector("[data-acao=ativar-tipo]")!.Click());
        camada.WaitForElement("[data-flutuante=confirmacao]").TextContent.Should().Contain($"Desativar {nome}?").And.Contain("os horários já marcados continuam");
        camada.Find("[data-nao]").Click();
        Esperar(t, () => camada.FindAll("[data-flutuante=confirmacao]").Count == 0);
        Linha().TextContent.Should().Contain("Ativo", "voltar não desativa");

        NaFila(t, () => Linha().QuerySelector("[data-acao=ativar-tipo]")!.Click());
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => t.FindAll("[data-tipo]").All(c => c.GetAttribute("data-tipo") != nome));
    }

    /// <summary>QA v89: "Quem atende" mostra os MESMOS profissionais que o Agendar (os da agenda da prévia: Lívia, Caio…).</summary>
    [Fact]
    public async Task Quem_atende_escolhe_entre_os_profissionais_que_o_Agendar_usa()
    {
        var daAgenda = (await Services.GetRequiredService<CDML.Web.Contratos.IAgendaNaTela>().ProfissionaisAsync()).Select(p => p.Nome).ToList();
        var t = Abrir();
        NaFila(t, () => t.FindAll("[data-acao=editar-especialidade]")[0].Click());
        Esperar(t, () => t.FindAll("[data-quem-atende] [data-quem]").Count > 0);
        var oferecidos = t.FindAll("[data-quem-atende] [data-quem]").Select(c => c.GetAttribute("data-quem")).ToList();
        oferecidos.Should().BeEquivalentTo(daAgenda, "uma fonte só: quem o Agendar oferece é quem se liga à especialidade");
        oferecidos.Should().Contain("Dra. Lívia Moraes");
    }

    /// <summary>
    /// v90 (dono, testando a v89): o "Título de quem atende" (texto livre, "Só para exibição") saiu do pop-out; "Quem atende" é só a
    /// escolha dos profissionais, e a linha de apoio da lista mostra os ligados ou "Ninguém ligado".
    /// </summary>
    [Fact]
    public void Quem_atende_e_so_a_escolha_e_a_lista_mostra_os_ligados_ou_ninguem()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=nova-especialidade]").Click());
        Esperar(t, () => t.FindAll("#es-nome").Count == 1);
        t.FindAll("#es-titulo").Should().BeEmpty("o campo de texto livre saiu");
        t.Markup.Should().NotContain("Título de quem atende").And.NotContain("Só para exibição");

        NaFila(t, () => t.Find("#es-nome").Input("Medicina do sono"));
        Esperar(t, () => t.FindAll("[data-quem-atende] [data-quem]").Count > 0);
        NaFila(t, () => t.Find("[data-quem-atende] [data-quem='Dra. Lívia Moraes']").Change(true));
        NaFila(t, () => t.Find("[data-acao=salvar-especialidade]").Click());
        Esperar(t, () => t.FindAll("#es-nome").Count == 0);

        var linhas = DeTodasAsPaginas(t, f => f.FindAll("[data-especialidade]").Select(c => (Nome: c.GetAttribute("data-especialidade")!, Apoio: c.QuerySelector(".celula__sub")?.TextContent)));
        linhas.Single(l => l.Nome == "Medicina do sono").Apoio.Should().Be("Dra. Lívia Moraes");
        linhas.Where(l => l.Nome != "Medicina do sono").Should().Contain(l => l.Apoio == "Ninguém ligado");
        linhas.Should().OnlyContain(l => l.Apoio != null, "toda linha diz quem atende");
        t.Markup.Should().NotContain("@if");
    }

    /// <summary>v90 (Chefe): uma fonte só. O editar vem marcado com quem o Agendar oferece; o apoio e a contagem dão os mesmos nomes e número.</summary>
    [Fact]
    public async Task O_editar_vem_marcado_e_o_apoio_e_a_contagem_batem_com_o_Agendar()
    {
        var daAgenda = await Services.GetRequiredService<CDML.Web.Contratos.IAgendaNaTela>().ProfissionaisAsync();
        var t = Abrir();
        var linhas = DeTodasAsPaginas(t, f => f.FindAll("tr").Where(tr => tr.QuerySelector("[data-especialidade]") is not null)
            .Select(tr => (Nome: tr.QuerySelector("[data-especialidade]")!.GetAttribute("data-especialidade")!,
                           Apoio: tr.QuerySelector(".celula__sub")!.TextContent,
                           Conta: int.Parse(tr.QuerySelectorAll("td.num")[0].TextContent.Trim(), System.Globalization.CultureInfo.InvariantCulture))).ToList());
        linhas.Should().Contain(l => l.Conta > 0, "a prévia tem especialidades com quem atende pelo cadastro");
        foreach (var l in linhas)
        {
            var nomes = daAgenda.Where(p => p.Atende(l.Nome)).Select(p => p.Nome).ToList();
            l.Conta.Should().Be(nomes.Count, $"a contagem de {l.Nome} é o número do Agendar");
            if (nomes.Count == 0) l.Apoio.Should().Be("Ninguém ligado");
            else l.Apoio.Split(", ").Should().BeEquivalentTo(nomes, $"o apoio de {l.Nome} dá os nomes do Agendar");
        }

        var comAlguem = linhas.First(l => l.Conta > 0);
        t = Abrir();
        NaFila(t, () => t.Find($"[data-especialidade='{comAlguem.Nome}']").ParentElement!.QuerySelector("[data-acao=editar-especialidade]")!.Click());
        Esperar(t, () => t.FindAll("[data-quem-atende] [data-quem]").Count > 0);
        t.FindAll("[data-quem-atende] [data-quem]").Where(c => c.HasAttribute("checked")).Select(c => c.GetAttribute("data-quem"))
            .Should().BeEquivalentTo(daAgenda.Where(p => p.Atende(comAlguem.Nome)).Select(p => p.Nome), "quem tem a especialidade no cadastro já vem marcado");
    }

    private sealed class UsuarioDeTeste(params string[] permissoes) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Gerente Exemplo";
        public bool Pode(string permissao) => permissoes.Contains(permissao);
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Ana Exemplo";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver or CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.ConfigurarAgenda;
    }
}
