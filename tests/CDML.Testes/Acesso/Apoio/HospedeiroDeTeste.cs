using CDML.Web.Ligacoes;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Consultorio;
using CDML.Infraestrutura.Cobranca;
using CDML.Integracoes;
using CDML.Web;
using System.Net;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Identidade;
using CDML.Web.Components;
using CDML.Web.Entrada;
using CDML.Web.Previa;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Acesso.Apoio;

/// <summary>
/// A aplicação montada como o Program.cs vai montá-la (AddAcesso, UseAcesso, MapAcesso), num
/// servidor de teste, sobre um PostgreSQL de verdade. O relógio das regras é falso (para o código
/// do aplicativo não repetir passo); o resto é o de produção.
/// </summary>
public sealed partial class HospedeiroDeTeste : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly string _pastaDasChaves;
    private readonly bool _donoDoBanco;
    private readonly bool _donoDasChaves;

    private HospedeiroDeTeste(WebApplication app, BancoDeTeste banco, string pasta, bool donoDoBanco = true, bool donoDasChaves = true)
    {
        _app = app;
        Banco = banco;
        _pastaDasChaves = pasta;
        _donoDoBanco = donoDoBanco;
        _donoDasChaves = donoDasChaves;
    }

    /// <summary>v114: com "true", o pipeline do Program.cs fora do desenvolvimento (UseExceptionHandler, reexecução da
    /// "não encontrada") e os endereços do DICOM e do webhook do WhatsApp.</summary>
    public const string ChaveComoNaProducao = "Teste:ComoNaProducao";

    public BancoDeTeste Banco { get; }

    public RelogioFalso Relogio { get; } = new();

    public IServiceProvider Servicos => _app.Services;

    /// <param name="relogioDaSessao">v106: o relógio do cookie (ociosidade de 60 min) e das 10 horas; sem ele, o do sistema.</param>
    /// <param name="mesmaClinica">v106: a outra cor da troca azul/verde: o mesmo banco; com <paramref name="mesmasChaves"/>, a
    /// mesma pasta das chaves (Acesso__PastaDasChaves), como a implantação faz. O banco e a pasta continuam do primeiro.</param>
    public static async Task<HospedeiroDeTeste> CriarAsync(int enviosPorMinuto = 1000, IReadOnlyDictionary<string, string?>? configuracao = null,
        TimeProvider? relogioDaSessao = null, HospedeiroDeTeste? mesmaClinica = null, bool mesmasChaves = true)
    {
        var banco = mesmaClinica?.Banco ?? await BancoDeTeste.CriarAsync();
        var pasta = mesmaClinica is not null && mesmasChaves ? mesmaClinica._pastaDasChaves : Directory.CreateTempSubdirectory("cdml-chaves-").FullName;
        RelogioFalso? relogio = null;
        var construtor = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testes",
            ApplicationName = typeof(App).Assembly.GetName().Name,
        });
        construtor.WebHost.UseTestServer();
        construtor.WebHost.UseStaticWebAssets(); // .NET 10: o script do Blazor é arquivo estático (como no Program.cs)
        construtor.Configuration["ConnectionStrings:Clinica"] = banco.Conexao;
        construtor.Configuration["Acesso:PastaDasChaves"] = pasta;
        construtor.Configuration["Acesso:EnviosDaEntradaPorMinuto"] = enviosPorMinuto.ToString(System.Globalization.CultureInfo.InvariantCulture);
        construtor.Logging.ClearProviders();
        foreach (var (chave, valor) in configuracao ?? new Dictionary<string, string?>())
        {
            construtor.Configuration[chave] = valor;
        }

        construtor.Configuration["Cobranca:TarefaLigada"] = "false";
        construtor.Configuration["Financeiro:TarefasLigadas"] = "false";

        if (relogioDaSessao is not null)
        {
            construtor.Services.AddSingleton(relogioDaSessao); // antes do AddAcesso (TryAdd do relógio do sistema)
        }

        // Os mesmos registros do Program.cs, na mesma ordem (só as tarefas em segundo plano desligadas).
        construtor.Services.AddInfraestrutura(construtor.Configuration);
        construtor.Services.AddIntegracoes(construtor.Configuration);
        construtor.Services.AddAcesso(construtor.Configuration, construtor.Environment);
        construtor.Services.AddFinanceiro();
        construtor.Services.AddFaturamento();
        construtor.Services.AddRecepcao();
        construtor.Services.AddConsultorio();
        construtor.Services.AddDicom(); // imagens DICOM em PDF (v84), como no Program
        construtor.Services.AddAnalise();
        construtor.Services.AddCobranca();
        construtor.Services.AddCobrancaNaInfraestrutura(construtor.Configuration);
        construtor.Services.AddTelas();
        if (construtor.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPrevia))
        {
            construtor.Services.AddPreviaDasTelas();
        }

        construtor.Services.AddRazorComponents().AddInteractiveServerComponents();
        construtor.Services.AddSingleton<IRelogio>(_ => relogio!);
        construtor.Services.AddSingleton<IHashDeSenha>(new HashDeSenhaPbkdf2(1_000));

        var app = construtor.Build();
        var comoNaProducao = construtor.Configuration.GetValue<bool>(ChaveComoNaProducao);
        CDML.Web.Situacao.MedidorDosPedidos.UseMedidorDosPedidos(app); // primeiro da cadeia, como no Program.cs (metas de serviço)
        if (comoNaProducao)
        {
            // v114 (uso real): as reexecuções do Program.cs fora do desenvolvimento (página de erro e "não encontrada").
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
        }

        app.UseStaticFiles(); // .NET 10: _framework/blazor.web.js sai daqui, antes da entrada (no Program, UseEstaticosNoNavegador)
        if (comoNaProducao)
        {
            app.UseStatusCodePagesWithReExecute("/nao-encontrada");
        }

        app.UseAcesso();
        app.UseAntiforgery();
        app.UseEntradaVencida();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        app.MapAcesso();
        app.MapPreviaDasTelas();
        if (comoNaProducao)
        {
            app.MapDicom();
            app.MapWebhookDoWhatsApp(); // a borda (LimitesDaBorda): o endereço aberto da Meta, com o seu freio
            // Um endereço de script que responde só o código, sem corpo (como o 404 do recurso desligado): mostra a armadilha.
            app.MapPost("/teste/sem-corpo/{status:int}", (int status) => Microsoft.AspNetCore.Http.Results.StatusCode(status)).DisableAntiforgery();
        }

        var hospedeiro = new HospedeiroDeTeste(app, banco, pasta, donoDoBanco: mesmaClinica is null, donoDasChaves: mesmaClinica is null || !mesmasChaves);
        relogio = hospedeiro.Relogio;
        await app.StartAsync();
        return hospedeiro;
    }

    public NavegadorDeTeste NovoNavegador() => new(_app.GetTestServer());

    /// <summary>v106: o MESMO navegador (os mesmos cookies) falando com este servidor: a aba aberta quando a cor trocou.</summary>
    public NavegadorDeTeste NovoNavegador(CookieContainer cookies) => new(_app.GetTestServer(), cookies);

    /// <summary>Cliente HTTP cru, sem cookie nem antiforgery: para conferir o que um visitante sem sessão alcança.</summary>
    public HttpClient NovoClienteSemSessao() => _app.GetTestServer().CreateClient();

    /// <summary>O comando de implantação, como o operador o roda: devolve a senha provisória impressa.</summary>
    public async Task<string> CriarGestorPeloComandoAsync(string email)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await ComandosDoAcesso.ExecutarAsync(_app.Services, ["criar-gestor", "--nome", "Gestor de Teste", "--email", email], saida, erro);
        if (codigo != 0)
        {
            throw new InvalidOperationException("O comando falhou: " + erro);
        }

        return SenhaImpressa().Match(saida.ToString()).Groups[1].Value;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        if (_donoDoBanco)
        {
            await Banco.DisposeAsync();
        }

        if (_donoDasChaves)
        {
            Directory.Delete(_pastaDasChaves, recursive: true);
        }
    }

    [GeneratedRegex("Senha provisória \\(aparece só agora, vence em 72 h\\): (\\S+)")]
    private static partial Regex SenhaImpressa();
}

/// <summary>Um navegador mínimo: guarda cookies, não segue redirecionamento e envia formulários com os campos escondidos da página.</summary>
public sealed partial class NavegadorDeTeste : IDisposable
{
    private readonly HttpClient _cliente;

    public NavegadorDeTeste(TestServer servidor)
        : this(servidor, new CookieContainer())
    {
    }

    public NavegadorDeTeste(TestServer servidor, CookieContainer cookies)
    {
        Cookies = cookies;
        _cliente = new HttpClient(new CookieContainerHandler(Cookies) { InnerHandler = servidor.CreateHandler() })
        {
            BaseAddress = new Uri("https://localhost"),
        };
    }

    public CookieContainer Cookies { get; }

    /// <summary>
    /// v106: o que o script do Blazor faz para abrir (ou reabrir) o circuito: POST /_blazor/negotiate, como pedido de script
    /// (X-Requested-With). 200 abre; 401 é a tela morta da produção (02/12).
    /// </summary>
    public async Task<HttpStatusCode> NegociarCircuitoAsync()
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/_blazor/negotiate?negotiateVersion=1");
        pedido.Headers.Add("X-Requested-With", "XMLHttpRequest");
        using var resposta = await _cliente.SendAsync(pedido);
        return resposta.StatusCode;
    }

    /// <summary>v106: a pergunta da tela aberta (cdml-reconexao.js): GET /sessao/viva como pedido de script.</summary>
    public async Task<HttpStatusCode> SessaoVivaAsync()
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, CDML.Web.Entrada.RegistroDoAcesso.EnderecoDaSessaoViva);
        pedido.Headers.Add("X-Requested-With", "XMLHttpRequest");
        using var resposta = await _cliente.SendAsync(pedido);
        return resposta.StatusCode;
    }

    public string UltimaPagina { get; private set; } = string.Empty;

    public async Task<Resposta> AbrirAsync(string caminho)
    {
        using var resposta = await _cliente.GetAsync(caminho);
        return await LerAsync(resposta);
    }

    /// <summary>Envia o formulário da última página aberta, com os campos escondidos dela (antiforgery, _handler) e os informados.</summary>
    public async Task<Resposta> EnviarAsync(string caminho, params (string Nome, string Valor)[] campos)
    {
        var dados = CamposEscondidos(UltimaPagina).Concat(campos.Select(c => new KeyValuePair<string, string>(c.Nome, c.Valor)));
        using var conteudo = new FormUrlEncodedContent(dados);
        using var resposta = await _cliente.PostAsync(caminho, conteudo);
        return await LerAsync(resposta);
    }

    /// <summary>v114: a página que ficou aberta numa aba (o formulário dela vai no próximo <see cref="EnviarAsync"/>).</summary>
    public void UsarPagina(string html) => UltimaPagina = html;

    /// <summary>v114: um pedido de script (o envio do exame por XMLHttpRequest), com os cookies deste navegador.</summary>
    public Task<HttpResponseMessage> PedirAsync(HttpRequestMessage pedido) => _cliente.SendAsync(pedido);

    public void Dispose() => _cliente.Dispose();

    private async Task<Resposta> LerAsync(HttpResponseMessage resposta)
    {
        var html = await resposta.Content.ReadAsStringAsync();
        if (resposta.StatusCode == HttpStatusCode.OK)
        {
            UltimaPagina = html;
        }

        var destino = resposta.Headers.Location?.OriginalString;
        if (destino?.StartsWith("https://localhost/", StringComparison.Ordinal) == true)
        {
            destino = destino["https://localhost".Length..];
        }

        return new Resposta(resposta.StatusCode, destino, WebUtility.HtmlDecode(html), resposta.Headers.CacheControl?.ToString());
    }

    private static IEnumerable<KeyValuePair<string, string>> CamposEscondidos(string html) =>
        CampoEscondido().Matches(html)
            .Select(m => (Nome: Atributo(m.Value, "name"), Valor: Atributo(m.Value, "value")))
            .Where(c => c.Nome is not null)
            .Select(c => new KeyValuePair<string, string>(c.Nome!, WebUtility.HtmlDecode(c.Valor ?? string.Empty)));

    private static string? Atributo(string tag, string nome)
    {
        var m = Regex.Match(tag, $"\\b{nome}=\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex("<input[^>]*type=\"hidden\"[^>]*>")]
    private static partial Regex CampoEscondido();
}

/// <param name="Cache">O cabeçalho Cache-Control da resposta (o portal não deixa guardar página com dado do paciente).</param>
public sealed record Resposta(HttpStatusCode Situacao, string? Destino, string Html, string? Cache = null);
