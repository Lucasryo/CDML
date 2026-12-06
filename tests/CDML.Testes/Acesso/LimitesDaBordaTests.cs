using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace CDML.Testes.Acesso;

/// <summary>
/// A borda HTTP (docs/decisoes/borda-limites-e-cabecalhos.md): o freio por endereço nos pontos sensíveis, a frase de quem foi
/// freado, o que nunca é freado (circuito do Blazor, estáticos, /saude) e os cabeçalhos de segurança. Os endereços são
/// privados (10.0.0.0/24, 192.168.0.0/24) e da faixa de documentação do IPv6 (2001:db8::/32): nenhum é de verdade.
/// </summary>
public partial class LimitesDaBordaTests
{
    [Theory]
    [InlineData("10.0.0.10", "10.0.0.10")]
    [InlineData("::ffff:10.0.0.10", "10.0.0.10")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2::/64")]
    public void A_chave_do_freio_e_o_IPv4_ou_o_prefixo_64_do_IPv6(string endereco, string chave) =>
        LimitesDaBorda.ChaveDoEndereco(IPAddress.Parse(endereco)).Should().Be(chave);

    [Fact]
    public void Sem_endereco_todos_dividem_uma_chave_so() => LimitesDaBorda.ChaveDoEndereco(null).Should().Be("?");

    [Theory]
    [InlineData("/entrar", "/entrar?muitas=1")]
    [InlineData("/entrar/codigo", "/entrar?muitas=1")]
    [InlineData("/entrar/esqueci", "/entrar?muitas=1")]
    [InlineData("/portal/entrar", "/portal/entrar?muitas=1")]
    [InlineData("/portal/nova-senha", "/portal/nova-senha?muitas=1")]
    [InlineData("/integracoes/whatsapp/webhook", null)]
    [InlineData("/entrarx", null)]
    public void O_formulario_freado_volta_para_a_tela_de_entrada_com_a_frase(string caminho, string? volta) =>
        LimitesDaBorda.VoltaDoFormulario(new PathString(caminho)).Should().Be(volta);

    [Theory]
    [InlineData(1, "1 segundo")]
    [InlineData(40, "40 segundos")]
    [InlineData(60, "1 minuto")]
    [InlineData(61, "2 minutos")]
    [InlineData(900, "15 minutos")]
    public void A_espera_sai_por_extenso(int segundos, string quando) =>
        LimitesDaBorda.FraseDaEspera(segundos).Should().EndWith("Tente de novo em " + quando + ".");

    [Fact]
    public void Os_numeros_vem_da_secao_da_borda_e_o_nome_antigo_da_entrada_ainda_vale()
    {
        OpcoesDaBorda.Ler(Config()).Should().Be(new OpcoesDaBorda(30, 10, 600, 60), "sem configuração, o padrão");
        OpcoesDaBorda.Ler(Config(("Borda:Limites:EntradaPorMinuto", "45"), ("Borda:Limites:WebhookPorMinuto", "0")))
            .Should().Be(new OpcoesDaBorda(45, 10, 0, 60), "zero é explícito: desliga aquele freio");
        OpcoesDaBorda.Ler(Config(("Borda:Limites:EntradaPorMinuto", "45"), ("Acesso:EnviosDaEntradaPorMinuto", "600")))
            .EntradaPorMinuto.Should().Be(600, "o nome antigo, se definido, ainda vale (robôs e testes)");
    }

    [Fact]
    public void O_appsettings_mostra_os_mesmos_numeros_do_codigo()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Raiz(), "src", "CDML.Web", "appsettings.json")));
        var secao = json.RootElement.GetProperty("Borda").GetProperty("Limites");
        var padrao = new OpcoesDaBorda();
        new OpcoesDaBorda(secao.GetProperty("EntradaPorMinuto").GetInt32(), secao.GetProperty("PedidosDeSenhaPorQuartoDeHora").GetInt32(),
            secao.GetProperty("WebhookPorMinuto").GetInt32(), secao.GetProperty("ArquivosDoPortalPorMinuto").GetInt32()).Should().Be(padrao);
    }

    [Fact]
    public void O_Nginx_freia_so_acima_dos_numeros_da_aplicacao()
    {
        // A aplicação responde primeiro, com a frase; o Nginx corta só a enxurrada. Se alguém subir o número da aplicação acima
        // do Nginx, a pessoa passaria a ver o 429 cru do Nginx.
        var zonas = File.ReadAllText(Path.Combine(Raiz(), "deploy", "nginx", "cdml-limites-zonas.conf"));
        var padrao = new OpcoesDaBorda();
        PorMinuto(zonas, "cdml_entrada").Should().BeGreaterThanOrEqualTo(2 * padrao.EntradaPorMinuto);
        PorMinuto(zonas, "cdml_aberta").Should().BeGreaterThanOrEqualTo(2 * Math.Max(padrao.WebhookPorMinuto, padrao.ArquivosDoPortalPorMinuto));
        File.ReadAllText(Path.Combine(Raiz(), "deploy", "nginx", "cdml.conf")).Should().Contain("include snippets/cdml-limites.conf;");
    }

    [FatoComPostgres]
    public async Task Formulario_de_entrada_freado_volta_com_a_frase_e_outro_endereco_segue_livre()
    {
        await using var hospedeiro = await CriarAsync();
        using var cliente = hospedeiro.NovoClienteSemSessao();

        // Os dois primeiros envios passam pelo freio (sem o token, a entrada vencida os devolve com ?expirou=1).
        for (var i = 0; i < 2; i++)
        {
            (await EnviarAsync(cliente, "/entrar", "10.0.0.10")).Destino.Should().Be("/entrar?expirou=1");
        }

        var freado = await EnviarAsync(cliente, "/entrar", "10.0.0.10");
        freado.Should().Be((HttpStatusCode.SeeOther, "/entrar?muitas=1"));
        (await EnviarAsync(cliente, "/entrar/codigo", "10.0.0.10")).Destino.Should().Be("/entrar?muitas=1",
            "as etapas da entrada dividem o mesmo freio");
        (await EnviarAsync(cliente, "/entrar", "192.168.0.7, 10.0.0.10")).Situacao.Should().Be(HttpStatusCode.SeeOther,
            "um X-Forwarded-For inventado na frente não muda o endereço: vale o que o Nginx acrescentou por último");
        (await EnviarAsync(cliente, "/entrar", "10.0.0.11")).Destino.Should().Be("/entrar?expirou=1",
            "outro endereço tem o seu próprio freio");

        using var pagina = await PedirAsync(cliente, HttpMethod.Get, "/entrar?muitas=1", "10.0.0.10");
        pagina.StatusCode.Should().Be(HttpStatusCode.OK, "abrir a página nunca é freado");
        (await pagina.Content.ReadAsStringAsync()).Should().Contain(LimitesDaBorda.FraseDeMuitasTentativas);

        // O portal do paciente: o mesmo freio, a frase na tela dele.
        for (var i = 0; i < 2; i++) await EnviarAsync(cliente, "/portal/entrar", "10.0.0.30");
        (await EnviarAsync(cliente, "/portal/entrar", "10.0.0.30")).Destino.Should().Be("/portal/entrar?muitas=1");
        using var portal = await PedirAsync(cliente, HttpMethod.Get, "/portal/entrar?muitas=1", "10.0.0.30");
        (await portal.Content.ReadAsStringAsync()).Should().Contain(LimitesDaBorda.FraseDeMuitasTentativas);

        // "Esqueci a senha" manda e-mail: freio próprio, mais estreito, separado do da entrada.
        for (var i = 0; i < 2; i++) (await EnviarAsync(cliente, "/entrar/esqueci", "10.0.0.20")).Situacao.Should().NotBe(HttpStatusCode.SeeOther);
        (await EnviarAsync(cliente, "/entrar/esqueci", "10.0.0.20")).Destino.Should().Be("/entrar?muitas=1");
        (await EnviarAsync(cliente, "/entrar", "10.0.0.20")).Destino.Should().Be("/entrar?expirou=1",
            "o freio do pedido de senha não gasta o da entrada");
    }

    [FatoComPostgres]
    public async Task Webhook_e_PDF_do_portal_freados_respondem_429_com_a_espera_e_a_frase()
    {
        await using var hospedeiro = await CriarAsync();
        using var cliente = hospedeiro.NovoClienteSemSessao();

        for (var i = 0; i < 2; i++)
        {
            using var r = await PedirAsync(cliente, HttpMethod.Post, "/integracoes/whatsapp/webhook", "10.0.0.40", "{}");
            r.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "sem assinatura, nada é lido");
        }

        using var freado = await PedirAsync(cliente, HttpMethod.Post, "/integracoes/whatsapp/webhook", "10.0.0.40", "{}");
        freado.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        freado.Headers.RetryAfter!.Delta!.Value.Should().BePositive().And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
        freado.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        (await freado.Content.ReadAsStringAsync()).Should().StartWith("Muitos pedidos seguidos").And.Contain("Tente de novo em");

        var pdf = $"/portal/documentos/imagens/{Guid.NewGuid()}.pdf";
        for (var i = 0; i < 2; i++)
        {
            using var r = await PedirAsync(cliente, HttpMethod.Get, pdf, "10.0.0.41");
            r.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        using var pdfFreado = await PedirAsync(cliente, HttpMethod.Get, pdf, "10.0.0.41");
        pdfFreado.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        pdfFreado.Headers.RetryAfter.Should().NotBeNull();
    }

    [FatoComPostgres]
    public async Task Circuito_do_Blazor_estaticos_saude_e_sessao_viva_nunca_sao_freados()
    {
        await using var hospedeiro = await CriarAsync();
        using var cliente = hospedeiro.NovoClienteSemSessao();
        const string Endereco = "10.0.0.50";
        for (var i = 0; i < 3; i++) await EnviarAsync(cliente, "/entrar", Endereco); // o freio da entrada já gasto neste endereço

        for (var i = 0; i < 20; i++)
        {
            using var negociar = await PedirAsync(cliente, HttpMethod.Post, "/_blazor/negotiate?negotiateVersion=1", Endereco);
            negociar.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
            using var script = await PedirAsync(cliente, HttpMethod.Get, "/_framework/blazor.web.js", Endereco);
            script.StatusCode.Should().Be(HttpStatusCode.OK);
            using var saude = await PedirAsync(cliente, HttpMethod.Get, "/saude", Endereco);
            (saude.StatusCode, await saude.Content.ReadAsStringAsync()).Should().Be((HttpStatusCode.OK, "ok"));
            using var viva = await PedirAsync(cliente, HttpMethod.Get, RegistroDoAcesso.EnderecoDaSessaoViva, Endereco);
            viva.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }
    }

    [FatoComPostgres]
    public async Task Cabecalhos_deixam_microfone_camera_e_PDF_da_ficha_e_isolam_a_janela()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var cliente = hospedeiro.NovoClienteSemSessao();

        using var resposta = await cliente.GetAsync(new Uri("/entrar", UriKind.Relative));

        resposta.Headers.GetValues("Cross-Origin-Opener-Policy").Should().Equal("same-origin");
        var permissoes = string.Join(", ", resposta.Headers.GetValues("Permissions-Policy")); // o HttpClient parte o cabeçalho nas vírgulas
        permissoes.Should().Contain("microphone=(self)", "o ditado por voz do atendimento usa o microfone")
            .And.Contain("camera=(self)", "a webcam da recepção").And.Contain("geolocation=()");
        // O Blazor manda a sua própria CSP (frame-ancestors 'self') ao lado da nossa; o navegador aplica as duas, e o 'none' vale.
        var csps = resposta.Headers.GetValues("Content-Security-Policy").ToList();
        csps.Should().Contain(RegistroDoAcesso.PoliticaDeConteudo);
        RegistroDoAcesso.PoliticaDeConteudo.Should().Contain("frame-ancestors 'none'")
            .And.Contain("object-src data:", "o visor mostra o PDF da ficha num object com data:");
        csps.Should().NotContain(c => c.Contains("script-src"), "sem prova num navegador, a CSP não restringe os scripts do Blazor");
        resposta.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
    }

    private static Task<HospedeiroDeTeste> CriarAsync() => HospedeiroDeTeste.CriarAsync(enviosPorMinuto: 2, configuracao: new Dictionary<string, string?>
    {
        [HospedeiroDeTeste.ChaveComoNaProducao] = "true",
        ["Servidor:ProxyNoMesmoComputador"] = "true", // como na implantação: o endereço vem do X-Forwarded-For do Nginx
        ["Borda:Limites:PedidosDeSenhaPorQuartoDeHora"] = "2",
        ["Borda:Limites:WebhookPorMinuto"] = "2",
        ["Borda:Limites:ArquivosDoPortalPorMinuto"] = "2",
    });

    /// <summary>Um formulário enviado deste endereço: a situação e o Location da resposta.</summary>
    private static async Task<(HttpStatusCode Situacao, string? Destino)> EnviarAsync(HttpClient cliente, string caminho, string endereco)
    {
        using var r = await PedirAsync(cliente, HttpMethod.Post, caminho, endereco, formulario: true);
        return (r.StatusCode, r.Headers.Location?.OriginalString);
    }

    private static async Task<HttpResponseMessage> PedirAsync(HttpClient cliente, HttpMethod metodo, string caminho, string endereco, string? json = null, bool formulario = false)
    {
        using var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        pedido.Headers.Add("X-Forwarded-For", endereco);
        if (json is not null) pedido.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        if (formulario) pedido.Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("Dados.Email", "alguem@clinica.exemplo")]);
        return await cliente.SendAsync(pedido);
    }

    private static int PorMinuto(string zonas, string zona) =>
        int.Parse(Regex.Match(zonas, "zone=" + zona + @":\S+ rate=(\d+)r/m").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

    private static IConfiguration Config(params (string Chave, string Valor)[] valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Chave, v.Valor))).Build();

    private static string Raiz()
    {
        var raiz = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(raiz, "CDML.sln"))) raiz = Path.GetDirectoryName(raiz)!;
        return raiz;
    }
}
