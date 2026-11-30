using System.Net;
using CDML.Web;
using CDML.Web.Estaticos;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace CDML.Testes.Estaticos;

/// <summary>
/// v98 (plano "páginas grandes", item 8): CSS, JS, ícones e o modelo 3D com a versão no nome, comprimidos e guardados no
/// navegador. Prova negativa: o nome com a versão VELHA (a cor antiga durante a troca) nunca ganha o cache de um ano, e a
/// página com sessão nunca sai comprimida por este caminho.
/// </summary>
public sealed class EstaticosNoNavegadorTests : IAsyncDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "cdml-estaticos-" + Guid.NewGuid().ToString("N"));
    private WebApplication? _app;

    public EstaticosNoNavegadorTests()
    {
        Directory.CreateDirectory(Path.Combine(_raiz, "css"));
        Directory.CreateDirectory(Path.Combine(_raiz, "fontes"));
        File.WriteAllText(Path.Combine(_raiz, "css", "tokens.css"), string.Concat(Enumerable.Repeat(":root { --espaco-8: 8px; }\n", 200)));
        File.WriteAllText(Path.Combine(_raiz, "fontes", "inter.woff2"), "fonte");
    }

    private async Task<HttpClient> Subir()
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = _raiz, EnvironmentName = "Production" });
        b.WebHost.UseTestServer();
        b.Services.AddTelas();
        b.Services.AddEstaticosNoNavegador();
        _app = b.Build();
        var tipos = new FileExtensionContentTypeProvider();
        tipos.Mappings[".glb"] = "model/gltf-binary";
        _app.UseEstaticosNoNavegador(tipos);
        _app.MapGet("/recepcao", () => Results.Text(new string('x', 4000), "text/html"));
        await _app.StartAsync();
        return _app.GetTestClient();
    }

    private ArquivosComVersao Arquivos => _app!.Services.GetRequiredService<ArquivosComVersao>();

    [Fact]
    public void A_versao_muda_quando_o_conteudo_muda()
    {
        var arquivos = new ArquivosComVersao(new PhysicalFileProvider(_raiz));
        var antes = arquivos.Endereco("css/tokens.css");
        antes.Should().MatchRegex(@"^css/tokens\.[0-9a-f]{10}\.css$");
        File.AppendAllText(Path.Combine(_raiz, "css", "tokens.css"), ".novo { gap: 8px; }\n");
        File.SetLastWriteTimeUtc(Path.Combine(_raiz, "css", "tokens.css"), DateTime.UtcNow.AddMinutes(1));
        arquivos.Endereco("css/tokens.css").Should().NotBe(antes, "prova negativa: conteúdo novo nunca sai com o nome velho");
        arquivos.Endereco("css/nao-existe.css").Should().Be("css/nao-existe.css", "sem o arquivo, o 404 aparece");
    }

    [Theory]
    [InlineData("/css/tokens.0a1b2c3d4e.css", "/css/tokens.css")]
    [InlineData("/mapa3d/corpo-bp3d.0a1b2c3d4e.glb", "/mapa3d/corpo-bp3d.glb")]
    public void Separar_tira_a_versao_do_nome(string comVersao, string esperado) =>
        ArquivosComVersao.Separar(comVersao)!.Value.Caminho.Should().Be(esperado);

    [Theory]
    [InlineData("/css/tokens.css")]
    [InlineData("/css/tokens.0A1B2C3D4E.css")]
    [InlineData("/css/tokens.0a1b2c.css")]
    public void Nome_sem_versao_de_10_digitos_minusculos_nao_e_separado(string caminho) =>
        ArquivosComVersao.Separar(caminho).Should().BeNull();

    [Fact]
    public async Task Com_a_versao_certa_guarda_um_ano_e_sai_comprimido()
    {
        var cliente = await Subir();
        var pedido = new HttpRequestMessage(HttpMethod.Get, "/" + Arquivos.Endereco("css/tokens.css"));
        pedido.Headers.AcceptEncoding.ParseAdd("br, gzip");
        var r = await cliente.SendAsync(pedido);

        r.StatusCode.Should().Be(HttpStatusCode.OK);
        r.Headers.CacheControl!.ToString().Should().Contain("max-age=31536000").And.Contain("immutable");
        r.Content.Headers.ContentEncoding.Should().ContainSingle().Which.Should().Be("br");
        r.Headers.Vary.Should().Contain("Accept-Encoding");
    }

    [Fact]
    public async Task Versao_velha_e_arquivo_sem_versao_sempre_conferem()
    {
        var cliente = await Subir();
        var velha = await cliente.GetAsync("/css/tokens.ffffffffff.css");
        velha.StatusCode.Should().Be(HttpStatusCode.OK, "durante a troca de cor, o nome velho ainda abre");
        velha.Headers.CacheControl!.ToString().Should().Be("no-cache", "prova negativa: o nome velho nunca guarda o conteúdo novo por um ano");

        var semVersao = await cliente.GetAsync("/css/tokens.css");
        semVersao.Headers.CacheControl!.ToString().Should().Be("no-cache");
        var fonte = await cliente.GetAsync("/fontes/inter.woff2");
        fonte.Headers.CacheControl!.ToString().Should().Contain("max-age=604800");
    }

    [Fact]
    public async Task Pagina_com_sessao_nao_passa_pela_compressao_dos_estaticos()
    {
        var cliente = await Subir();
        var pedido = new HttpRequestMessage(HttpMethod.Get, "/recepcao");
        pedido.Headers.AcceptEncoding.ParseAdd("br, gzip");
        var r = await cliente.SendAsync(pedido);
        r.Content.Headers.ContentEncoding.Should().BeEmpty("prova negativa: só arquivo público sai comprimido (sem o risco do BREACH)");
        EstaticosNoNavegador.Comprimir("/_blazor/negotiate.js").Should().BeFalse();
        EstaticosNoNavegador.Comprimir("/mapa3d/corpo-bp3d.glb").Should().BeTrue();
        EstaticosNoNavegador.Comprimir("/marca/app-192.png").Should().BeFalse("PNG já vem comprimido");
    }

    [Fact]
    public void O_app_nao_tem_css_nem_js_sem_versao()
    {
        var app = File.ReadAllText(Path.Combine(RaizDoRepositorio(), "src", "CDML.Web", "Components", "App.razor"));
        app.Should().NotMatchRegex("(href|src)=\"(css|js|marca)/", "todo CSS, JS e ícone do App.razor passa por Arquivos.Endereco");
        app.Should().Contain("Arquivos.Endereco(\"css/tokens.css\")");
    }

    private static string RaizDoRepositorio()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CDML.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("CDML.sln não encontrado");
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        if (Directory.Exists(_raiz)) Directory.Delete(_raiz, true);
    }
}
