using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Treinamento;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recursos;
using CDML.Infraestrutura.Treinamento;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace CDML.Testes.Treinamento;

/// <summary>
/// Treinamento (dono, 21/11/2026): o catálogo da pasta do servidor, quem vê o quê, o arquivo só para quem pode, e a aba.
/// Dados fictícios.
/// </summary>
public sealed class TreinamentoTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("cdml-treinamento-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private const string Catalogo = """
        [
          { "id": "recepcao-01", "titulo": "Agendar uma consulta", "resumo": "Marcar e confirmar.", "perfis": ["Recepção", "Gerente"],
            "categoria": "Agenda", "ordem": 2, "duracaoEmSegundos": 80, "video": "recepcao-01.mp4", "poster": "recepcao-01.jpg", "legendas": "recepcao-01.vtt" },
          { "id": "medico-01", "titulo": "Atender o paciente", "perfis": ["Profissional"], "categoria": "Consultório", "ordem": 1,
            "duracaoEmSegundos": 45, "video": "medico-01.mp4" },
          { "id": "geral-01", "titulo": "Primeiros passos", "perfis": [], "ordem": 0, "duracaoEmSegundos": 60, "video": "geral-01.mp4" },
          { "id": "fora", "titulo": "Fora da pasta", "perfis": [], "ordem": 9, "video": "../segredo.mp4" },
          { "id": "", "titulo": "Sem id", "video": "x.mp4" }
        ]
        """;

    private CatalogoDoTreinamentoEmPasta Instalar(string? catalogo = Catalogo)
    {
        if (catalogo is not null) File.WriteAllText(Path.Combine(_pasta, "catalogo.json"), catalogo);
        foreach (var f in new[] { "recepcao-01.mp4", "recepcao-01.jpg", "recepcao-01.vtt", "medico-01.mp4", "geral-01.mp4" })
            File.WriteAllText(Path.Combine(_pasta, f), "conteúdo fictício");
        return new CatalogoDoTreinamentoEmPasta(_pasta);
    }

    [Fact]
    public void Catalogo_valido_le_os_videos_e_ignora_os_sem_id()
    {
        var c = Instalar();
        c.Instalado.Should().BeTrue();
        c.Videos().Select(v => v.Id).Should().Equal("recepcao-01", "medico-01", "geral-01", "fora");
        c.Videos()[0].Perfis.Should().Equal("Recepção", "Gerente");
        c.Videos()[1].Poster.Should().BeNull();
    }

    [Fact]
    public void Sem_catalogo_ou_com_catalogo_invalido_a_lista_fica_vazia_sem_quebrar()
    {
        new CatalogoDoTreinamentoEmPasta(Path.Combine(_pasta, "nao-existe")).Instalado.Should().BeFalse();
        var c = Instalar(catalogo: null);
        c.Instalado.Should().BeFalse();
        c.Videos().Should().BeEmpty();

        File.WriteAllText(Path.Combine(_pasta, "catalogo.json"), "{ isto não é json");
        var invalido = new CatalogoDoTreinamentoEmPasta(_pasta);
        invalido.Instalado.Should().BeFalse();
        invalido.Videos().Should().BeEmpty();
    }

    [Fact]
    public void O_catalogo_e_relido_quando_o_arquivo_muda()
    {
        var c = Instalar();
        c.Videos().Should().HaveCount(4);
        var arquivo = Path.Combine(_pasta, "catalogo.json");
        File.WriteAllText(arquivo, """[{ "id": "novo", "titulo": "Novo", "video": "geral-01.mp4" }]""");
        File.SetLastWriteTimeUtc(arquivo, DateTime.UtcNow.AddMinutes(1));
        c.Videos().Select(v => v.Id).Should().Equal("novo");
    }

    [Fact]
    public void Arquivo_so_dentro_da_pasta_e_so_o_que_o_catalogo_cita()
    {
        var c = Instalar();
        File.WriteAllText(Path.Combine(Directory.GetParent(_pasta)!.FullName, "segredo.mp4"), "não");
        c.Caminho("recepcao-01", ArquivoDoTreinamento.Video).Should().Be(Path.Combine(_pasta, "recepcao-01.mp4"));
        c.Caminho("recepcao-01", ArquivoDoTreinamento.Legendas).Should().EndWith("recepcao-01.vtt");
        c.Caminho("medico-01", ArquivoDoTreinamento.Poster).Should().BeNull("o catálogo não cita pôster");
        c.Caminho("fora", ArquivoDoTreinamento.Video).Should().BeNull("\"..\" sai da pasta");
        c.Caminho("nao-existe", ArquivoDoTreinamento.Video).Should().BeNull();
        c.DentroDaPasta("/etc/passwd").Should().BeNull("caminho absoluto");
        c.DentroDaPasta("sub/../../x").Should().BeNull();
        c.DentroDaPasta("faltando.mp4").Should().BeNull("arquivo que não existe");
        File.Delete(Path.Combine(Directory.GetParent(_pasta)!.FullName, "segredo.mp4"));
    }

    [Fact]
    public void Atalho_que_aponta_para_fora_da_pasta_e_recusado()
    {
        var c = Instalar();
        var fora = Path.Combine(Path.GetTempPath(), $"cdml-fora-{Guid.NewGuid():N}.mp4");
        File.WriteAllText(fora, "fora");
        try
        {
            File.CreateSymbolicLink(Path.Combine(_pasta, "atalho.mp4"), fora);
            c.DentroDaPasta("atalho.mp4").Should().BeNull();
        }
        finally
        {
            File.Delete(fora);
        }
    }

    private static VideoDoTreinamento Video(string id, int ordem, params string[] perfis) => new(id, id, null, perfis, null, ordem, 30, id + ".mp4", null, null);

    [Fact]
    public void Cada_perfil_ve_os_seus_e_Master_e_Gerente_veem_todos()
    {
        var videos = new[] { Video("r", 2, "Recepção"), Video("m", 1, "Profissional"), Video("g", 0) };
        RegrasDoTreinamento.VeTodos("Recepção", false, videos).Should().BeFalse();
        RegrasDoTreinamento.Visiveis(videos, "Recepção", false).Select(v => v.Id).Should().Equal("g", "r");
        RegrasDoTreinamento.Visiveis(videos, "recepção", false).Select(v => v.Id).Should().Equal(["g", "r"], "o nome do perfil não depende de maiúsculas");
        RegrasDoTreinamento.VeTodos("Gerente", false, videos).Should().BeTrue();
        RegrasDoTreinamento.VeTodos("Qualquer", true, videos).Should().BeTrue("o Master tem todas as permissões");
        RegrasDoTreinamento.VeTodos("Perfil criado pela clínica", false, videos).Should().BeTrue("melhor que a aba vazia");
        RegrasDoTreinamento.VeTodos(null, false, videos).Should().BeTrue();
        RegrasDoTreinamento.Duracao(80).Should().Be("1 min 20 s");
        RegrasDoTreinamento.Duracao(45).Should().Be("45 s");
        RegrasDoTreinamento.Duracao(120).Should().Be("2 min");
        RegrasDoTreinamento.Duracao(0).Should().BeEmpty();
    }

    private sealed class Pessoa(Guid id, params string[] permissoes) : IUsuarioAtual
    {
        public Guid? Id { get; } = id;
        public string Nome => "Pessoa Fictícia";
        public bool Pode(string permissao) => permissoes.Contains(permissao);
    }

    private (ServicoDoTreinamento Servico, CatalogoDoTreinamentoEmPasta Catalogo) Servico(string perfil, bool todas = false, bool podeVer = true)
    {
        var dados = new DadosEmMemoria();
        var p = new Perfil(perfil, todas, PerfilDePartida.Nenhum, []);
        var u = new Usuario("Pessoa Fictícia", "pessoa@exemplo.invalid", p.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        dados.Adicionar(p);
        dados.Adicionar(u);
        dados.SalvarAsync().GetAwaiter().GetResult();
        var catalogo = Instalar();
        var usuario = new Pessoa(u.Id, podeVer ? [PermissoesDoTreinamento.Ver] : []);
        return (new ServicoDoTreinamento(dados, usuario, new RelogioParado(), catalogo), catalogo);
    }

    [Fact]
    public async Task O_servico_filtra_pelo_perfil_da_pessoa_e_so_entrega_arquivo_de_video_que_ela_ve()
    {
        var (recepcao, _) = Servico(Perfil.NomeRecepcao);
        var r = await recepcao.ParaQuemEstaAquiAsync();
        r.VeTodos.Should().BeFalse();
        r.Perfil.Should().Be("Recepção");
        r.Videos.Select(v => v.Id).Should().Equal("geral-01", "recepcao-01", "fora");
        (await recepcao.ArquivoAsync("recepcao-01", ArquivoDoTreinamento.Video)).Should().EndWith("recepcao-01.mp4");
        (await recepcao.ArquivoAsync("medico-01", ArquivoDoTreinamento.Video)).Should().BeNull("o vídeo do médico não é da recepção");
        (await recepcao.ArquivoAsync("fora", ArquivoDoTreinamento.Video)).Should().BeNull("o catálogo aponta para fora da pasta");

        var (master, _) = Servico(Perfil.NomeMaster, todas: true);
        var m = await master.ParaQuemEstaAquiAsync();
        m.VeTodos.Should().BeTrue();
        (await master.ArquivoAsync("medico-01", ArquivoDoTreinamento.Video)).Should().EndWith("medico-01.mp4");
    }

    [Fact]
    public async Task Sem_a_permissao_como_o_Painel_de_chamada_nao_ve_nem_baixa_nada()
    {
        var (painel, _) = Servico(Perfil.NomePainelDeChamada, podeVer: false);
        (await painel.ParaQuemEstaAquiAsync()).Videos.Should().BeEmpty();
        (await painel.ArquivoAsync("geral-01", ArquivoDoTreinamento.Video)).Should().BeNull();
    }

    [Fact]
    public void A_permissao_nasce_em_todo_perfil_da_equipe_menos_no_Painel_de_chamada()
    {
        var atributo = typeof(PermissoesDoTreinamento).GetField(nameof(PermissoesDoTreinamento.Ver))!
            .GetCustomAttributes(typeof(PermissaoAttribute), false).Cast<PermissaoAttribute>().Single();
        atributo.PerfisDePartida.Should().HaveFlag(PerfilDePartida.Recepcao).And.HaveFlag(PerfilDePartida.Profissional)
            .And.HaveFlag(PerfilDePartida.Enfermagem).And.HaveFlag(PerfilDePartida.Financeiro);
        atributo.PerfisDePartida.HasFlag(PerfilDePartida.PainelDeChamada).Should().BeFalse();
    }

    private sealed class ServicoFalso(string? caminho) : IServicoDoTreinamento
    {
        public Task<TreinamentoDaPessoa> ParaQuemEstaAquiAsync(CancellationToken ct = default) => Task.FromResult(new TreinamentoDaPessoa(true, false, null, []));
        public Task<string?> ArquivoAsync(string id, ArquivoDoTreinamento arquivo, CancellationToken ct = default) => Task.FromResult(caminho);
    }

    [Fact]
    public async Task O_endereco_do_arquivo_entrega_com_range_tipo_certo_e_cache_privado_ou_404()
    {
        var caminho = Path.Combine(_pasta, "v.mp4");
        File.WriteAllText(caminho, "fictício");
        var http = new DefaultHttpContext();
        var r = await TreinamentoNaWeb.ArquivoAsync("v", "video", new ServicoFalso(caminho), http, default);
        var arquivo = r.Should().BeOfType<PhysicalFileHttpResult>().Subject;
        arquivo.EnableRangeProcessing.Should().BeTrue("o player pula para o meio sem baixar tudo");
        arquivo.ContentType.Should().Be("video/mp4");
        http.Response.Headers.CacheControl.ToString().Should().Be("private, max-age=86400");

        (await TreinamentoNaWeb.ArquivoAsync("v", "legendas", new ServicoFalso(caminho), new DefaultHttpContext(), default))
            .Should().BeOfType<PhysicalFileHttpResult>().Which.ContentType.Should().StartWith("text/vtt");
        (await TreinamentoNaWeb.ArquivoAsync("v", "video", new ServicoFalso(null), new DefaultHttpContext(), default)).Should().BeOfType<NotFound>();
        (await TreinamentoNaWeb.ArquivoAsync("v", "../../etc", new ServicoFalso(caminho), new DefaultHttpContext(), default)).Should().BeOfType<NotFound>();
        (await TreinamentoNaWeb.ArquivoAsync("v", "99", new ServicoFalso(caminho), new DefaultHttpContext(), default)).Should().BeOfType<NotFound>("número que não é tipo");
        TreinamentoNaWeb.EnderecoDe("a b", ArquivoDoTreinamento.Poster).Should().Be("/treinamento/arquivo/a%20b/poster");
    }

    [Fact]
    public void A_rota_e_o_menu_seguem_o_recurso_treinamento()
    {
        CatalogoDeRecursos.Achar(CatalogoDeRecursos.Treinamento)!.LigadoPorPadrao.Should().BeTrue();
        RotasDosRecursos.ChaveDa("treinamento").Should().Be(CatalogoDeRecursos.Treinamento);
        var desligado = new HashSet<string> { CatalogoDeRecursos.Treinamento };
        RotasDosRecursos.SemDesligados(MenuDoSistema.Grupos, desligado).SelectMany(g => g.Itens).Should().NotContain(i => i.Href == "treinamento");
        MenuDoSistema.Grupos.SelectMany(g => g.Itens).Should().Contain(i => i.Href == "treinamento");
    }
}

/// <summary>A aba Treinamento na tela (bUnit), sobre um contrato falso: a grade, os filtros, o vazio e o player.</summary>
public sealed class TelaDoTreinamentoTests : ContextoDasTelas
{
    private sealed class TreinamentoFalso(TreinamentoDaPessoa pessoa) : ITreinamentoNaTela
    {
        public Task<TreinamentoDaPessoa> CarregarAsync(CancellationToken ct = default) => Task.FromResult(pessoa);
    }

    private static VideoDoTreinamento Video(string id, string categoria, int ordem, params string[] perfis) =>
        new(id, "Vídeo " + id, "Resumo de " + id, perfis, categoria, ordem, 80, id + ".mp4", id + ".jpg", id + ".vtt");

    private IRenderedComponent<CDML.Web.Telas.Equipe.TelaDoTreinamento> Abrir(TreinamentoDaPessoa pessoa)
    {
        Services.Replace(ServiceDescriptor.Scoped<ITreinamentoNaTela>(_ => new TreinamentoFalso(pessoa)));
        return RenderComponent<CDML.Web.Telas.Equipe.TelaDoTreinamento>();
    }

    [Fact]
    public void Mostra_a_grade_na_ordem_e_abre_o_video_com_legendas_no_pop_out_grande()
    {
        var t = Abrir(new TreinamentoDaPessoa(true, false, "Recepção",
            [Video("a", "Agenda", 1, "Recepção"), Video("b", "Caixa", 2, "Recepção")]));
        Esperar(t, () => t.FindAll("[data-video]").Count == 2);
        t.FindAll("[data-video]").Select(b => b.GetAttribute("data-video")).Should().Equal("a", "b");
        t.Markup.Should().Contain("1 min 20 s");
        t.FindAll("[data-filtro-perfil]").Should().BeEmpty("só Master e Gerente filtram por perfil");

        t.Find("[data-video=a]").Click();
        var video = t.Find("video[data-player=a]");
        video.HasAttribute("autoplay").Should().BeFalse();
        t.Find("video source").GetAttribute("src").Should().Be("/treinamento/arquivo/a/video");
        t.Find("video track").GetAttribute("srclang").Should().Be("pt-BR");
        t.Find("video track").HasAttribute("default").Should().BeFalse("a legenda já vem queimada no vídeo: ligada, o texto sairia duas vezes");
        t.Find(".modal--largo").Should().NotBeNull();

        t.Find("[data-acao=proximo-video]").Click();
        t.Find("video").GetAttribute("data-player").Should().Be("b");
        t.FindAll("[data-acao=proximo-video]").Should().BeEmpty("é o último da lista");
    }

    [Fact]
    public void Filtra_por_assunto_e_Master_filtra_por_perfil()
    {
        var t = Abrir(new TreinamentoDaPessoa(true, true, "Master",
            [Video("a", "Agenda", 1, "Recepção"), Video("b", "Caixa", 2, "Financeiro"), Video("c", "Agenda", 3, "Profissional")]));
        Esperar(t, () => t.FindAll("[data-video]").Count == 3);
        t.FindAll("[data-filtro-perfil] .filtro").Select(f => f.TextContent).Should().StartWith("Todos os perfis");

        t.FindAll("[data-filtro-categoria] .filtro").Single(f => f.TextContent.StartsWith("Agenda", StringComparison.Ordinal)).Click();
        t.FindAll("[data-video]").Select(b => b.GetAttribute("data-video")).Should().Equal("a", "c");

        t.FindAll("[data-filtro-categoria] .filtro")[0].Click();
        t.FindAll("[data-filtro-perfil] .filtro").Single(f => f.TextContent.StartsWith("Financeiro", StringComparison.Ordinal)).Click();
        t.FindAll("[data-video]").Select(b => b.GetAttribute("data-video")).Should().Equal("b");
    }

    [Fact]
    public void Sem_videos_instalados_diz_isso_em_vez_de_uma_tela_vazia()
    {
        var t = Abrir(new TreinamentoDaPessoa(false, false, null, []));
        Esperar(t, () => t.Markup.Contains("ainda não foram instalados", StringComparison.Ordinal));
        t.FindAll("[data-video]").Should().BeEmpty();
    }
}
