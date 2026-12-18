using Bunit;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recursos;
using CDML.Web.Components.Layout;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, "O que há de novo" na tela (bUnit, sobre a prévia): o aviso discreto, o pop-out com as novidades da área da pessoa, o
/// "Ver agora", a marca de visto (por pessoa, no serviço de verdade sobre os dados em memória) e o que NÃO pode acontecer:
/// aviso para quem já viu, para o navegador automatizado, sem resposta do navegador ou com o recurso desligado.
/// </summary>
public class OQueHaDeNovoTelaTests : ContextoDasTelas
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema()
        .Concat([typeof(PerfisDoSistema).Assembly, typeof(Perfil).Assembly, typeof(CDML.Web.RegistroDasTelas).Assembly]).Distinct());

    /// <summary>Quem entrou com o perfil: só as permissões de partida dele.</summary>
    private sealed class PessoaDoPerfil(string perfil) : IUsuarioAtual
    {
        private readonly HashSet<string> _permissoes =
            PerfisDoSistema.PermissoesDePartida(PerfisDoSistema.DePartida.Single(p => p.Nome == perfil).Partida, Catalogo).ToHashSet(StringComparer.Ordinal);

        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa Fictícia";
        public bool Pode(string permissao) => _permissoes.Contains(permissao);
    }

    private const string Aviso = "[data-o-que-ha-de-novo]";
    private const string Lista = "[data-flutuante='o-que-ha-de-novo']";

    private void ONavegadorResponde(params string[] vistas) => JSInterop.Setup<string[]>("cdml.novidades.vistas", _ => true).SetResult(vistas);

    private IRenderedComponent<OQueHaDeNovo> Tela(IReadOnlySet<string>? desligados = null)
    {
        var usuario = Services.GetRequiredService<IUsuarioAtual>();
        // As novidades como eram na v111 (o catálogo até ela): a rodada seguinte traz as dela, e estas provas são do aviso e da lista.
        var grupos = MenuDoSistema.VisiveisPara(usuario);
        var semEstes = desligados ?? new HashSet<string>();
        var ateV111 = CatalogoDeRecursos.Todos.Where(d => NovidadesDaVersao.Numero(d.NovoDesde) is not > 111).ToList();
        var itens = NovidadesDaVersao.Para(ateV111, semEstes, grupos, e => PermissaoDasTelas.PodeAbrir(usuario, e) && RotasDosRecursos.Abre(e, semEstes));
        return RenderComponent<OQueHaDeNovo>(p => p.Add(x => x.Grupos, grupos).Add(x => x.Desligados, semEstes).Add(x => x.Itens, itens));
    }

    private Task<bool> JaViuAsync() => Services.GetRequiredService<IServicoDeNovidades>().JaViuAsync(NovidadesDaVersao.VersaoAtual()!);

    [Fact]
    public async Task O_aviso_abre_a_lista_com_ver_agora_e_depois_de_vista_nao_volta()
    {
        ONavegadorResponde();
        var t = Tela();
        Esperar(t, () => t.FindAll(Aviso).Count == 1);
        t.Find(Aviso).TextContent.Should().Contain("O que há de novo:").And.NotContain("Novo na v").And.Contain("para você").And.NotContain("{");
        t.FindAll(Lista).Should().BeEmpty("o pop-out só abre quando a pessoa pede");
        (await JaViuAsync()).Should().BeFalse("só ver o aviso não marca");

        t.Find("[data-acao=ver-novidades]").Click();
        Esperar(t, () => t.FindAll(Lista).Count == 1);
        t.FindAll(Aviso).Should().BeEmpty("com a lista aberta, o aviso sai");
        var chamar = t.Find($"[data-novidade-da-versao='{RecursosDaGestaoV111.QuemChamarDeVolta}']");
        chamar.TextContent.Should().Contain(CatalogoDeRecursos.Achar(RecursosDaGestaoV111.QuemChamarDeVolta)!.Descricao);
        chamar.QuerySelector("a[data-acao=ver-agora]")!.GetAttribute("href").Should().Be("recepcao/retencao", "leva à tela onde a função mora");
        t.Find($"[data-novidade-da-versao='{RecursosDaGestaoV111.FolhaDeAtalhos}']").QuerySelector("[data-acao=ver-agora]").Should().BeNull("sem tela para abrir, sem botão");
        t.FindAll($"[data-novidade-da-versao='{RecursosDaGestaoV111.OQueHaDeNovo}']").Should().BeEmpty("o aviso não anuncia a si mesmo");
        (await JaViuAsync()).Should().BeTrue("abrir a lista marca a versão como vista");

        // "Ver agora" troca de tela: a lista fecha.
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao/retencao");
        Esperar(t, () => t.FindAll(Lista).Count == 0);

        // Prova negativa: quem já viu não recebe o aviso de novo (outra visita, a mesma pessoa).
        var outraVisita = Tela();
        outraVisita.FindAll(Aviso).Should().BeEmpty();
    }

    [Fact]
    public async Task Entendi_marca_como_visto_sem_abrir_a_lista()
    {
        ONavegadorResponde();
        var t = Tela();
        Esperar(t, () => t.FindAll(Aviso).Count == 1);
        t.Find("[data-acao=entendi-novidades]").Click();
        Esperar(t, () => t.FindAll(Aviso).Count == 0);
        t.FindAll(Lista).Should().BeEmpty();
        (await JaViuAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task O_navegador_automatizado_nao_recebe_o_aviso_mas_o_menu_da_conta_abre_a_lista()
    {
        ONavegadorResponde(Novidades.TodasVistas);
        var t = Tela();
        t.FindAll(Aviso).Should().BeEmpty("robôs e vídeos mandam \"*\": nada aparece sozinho por cima da tela");
        (await JaViuAsync()).Should().BeFalse("prova negativa: a pessoa não tinha visto; quem segurou o aviso foi o \"*\"");
        await t.InvokeAsync(() => t.Instance.AbrirAsync());
        Esperar(t, () => t.FindAll(Lista).Count == 1);
        t.FindAll("[data-novidade-da-versao]").Should().NotBeEmpty();
    }

    [Fact]
    public void Sem_resposta_do_navegador_nada_aparece()
    {
        // JS solto (sem o cdml.js): a leitura das vistas volta vazia, como na pré-renderização.
        var t = Tela();
        t.FindAll(Aviso).Should().BeEmpty();
        t.FindAll(Lista).Should().BeEmpty();
    }

    [Fact]
    public void Com_o_recurso_desligado_nao_ha_aviso_nem_item_no_menu_da_conta()
    {
        ONavegadorResponde();
        var t = Tela(new HashSet<string> { RecursosDaGestaoV111.OQueHaDeNovo });
        t.FindAll(Aviso).Should().BeEmpty("prova negativa: ligado, o mesmo desenho mostra o aviso (primeiro teste)");
        var usuario = Services.GetRequiredService<IUsuarioAtual>();
        NovidadesDaVersao.ParaAPessoa(usuario, MenuDoSistema.VisiveisPara(usuario), new HashSet<string> { RecursosDaGestaoV111.OQueHaDeNovo }).Should().BeEmpty();
        // Sem novidade para mostrar, nada é perguntado: nem ao navegador, nem (depois dele) ao banco.
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdml.novidades.vistas");
    }

    [Fact]
    public void Com_novidade_para_mostrar_o_navegador_e_perguntado_uma_vez()
    {
        ONavegadorResponde();
        var t = Tela();
        Esperar(t, () => t.FindAll(Aviso).Count == 1);
        t.Render();
        JSInterop.Invocations.Count(i => i.Identifier == "cdml.novidades.vistas").Should().Be(1, "prova negativa do teste de cima: com item, a pergunta é feita (e uma vez só)");
    }

    [Theory]
    [InlineData("Recepção", true)]
    [InlineData("Enfermagem", false)]
    public async Task Cada_perfil_ve_as_novidades_da_area_dele(string perfil, bool veAsDaRecepcao)
    {
        var pessoa = new PessoaDoPerfil(perfil);
        Services.AddScoped<IUsuarioAtual>(_ => pessoa);
        ONavegadorResponde();
        var t = Tela();
        await t.InvokeAsync(() => t.Instance.AbrirAsync());
        Esperar(t, () => t.FindAll(Lista).Count == 1);
        var chaves = t.FindAll("[data-novidade-da-versao]").Select(e => e.GetAttribute("data-novidade-da-versao")).ToList();
        chaves.Should().Contain(RecursosDaGestaoV111.FolhaDeAtalhos, "o que é da equipe inteira aparece para todos");
        chaves.Contains(RecursosDaGestaoV111.QuemChamarDeVolta).Should().Be(veAsDaRecepcao, "a novidade da Recepção é só de quem tem a Recepção no menu");
        // Todo "Ver agora" leva a uma tela que a pessoa abre.
        foreach (var link in t.FindAll("a[data-acao=ver-agora]"))
            PermissaoDasTelas.PodeAbrir(pessoa, link.GetAttribute("href")!).Should().BeTrue($"{link.GetAttribute("href")} tem de abrir para {perfil}");
    }

    [Fact]
    public void O_menu_da_conta_tem_o_item_que_reabre_a_lista()
    {
        var m = RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));
        // O item entra quando a moldura termina de ler (os desligados): a lista é calculada uma vez, ali.
        Esperar(m, () => m.FindAll("[data-conta-pessoa] [data-acao=o-que-ha-de-novo]").Count == 1);
        m.Find("[data-conta-pessoa] [data-acao=o-que-ha-de-novo]").Click();
        Esperar(m, () => m.FindAll(Lista).Count == 1);
    }
}
