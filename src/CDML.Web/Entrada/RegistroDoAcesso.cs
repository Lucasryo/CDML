using System.Threading.RateLimiting;
using CDML.Aplicacao.Acesso;
using CDML.Infraestrutura.Identidade;
using CDML.Infraestrutura.Persistencia.Acesso;
using CDML.Web.Entrada.Sessao;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Web.Entrada;

/// <summary>
/// Liga a entrada inteira: usuários, senha, segundo fator, sessão em cookie, permissões,
/// IUsuarioAtual e a trilha. O Program.cs chama três métodos:
/// <code>
/// builder.Services.AddAcesso(builder.Configuration, builder.Environment);
/// var app = builder.Build();
/// if (await app.ExecutarComandoDeAcessoAsync(args)) return;   // "acesso criar-gestor ..."
/// app.UseAcesso();          // depois de UseStaticFiles, antes de UseAntiforgery
/// app.MapAcesso();          // junto do MapRazorComponents
/// </code>
/// </summary>
public static class RegistroDoAcesso
{
    public const string LimiteDaEntrada = LimitesDaBorda.Entrada;

    /// <summary>
    /// A CSP sem script-src (o Blazor no servidor precisa de prova num navegador antes; docs/decisoes/borda-limites-e-cabecalhos.md).
    /// object-src aceita só data: o visor de arquivos da ficha mostra o PDF num &lt;object data="data:application/pdf;..."&gt;
    /// (VisorDeArquivo), que o 'none' de antes bloqueava. Um data: no object abre em origem opaca: não alcança a sessão.
    /// </summary>
    public const string PoliticaDeConteudo = "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src data:";

    /// <summary>
    /// Câmera: a webcam da recepção (foto do paciente). Microfone: o ditado por voz do atendimento (docs/decisoes/ditado-e-calculadoras.md);
    /// o microphone=() de antes negava o microfone à própria página. O resto que o sistema não usa fica fechado.
    /// </summary>
    public const string PoliticaDePermissoes = "camera=(self), microphone=(self), geolocation=(), payment=(), usb=(), serial=(), hid=(), bluetooth=(), midi=()";

    /// <summary>v106: o "estou usando" da tela aberta (renova o cookie) e a pergunta da tela caída (o servidor responde? a sessão vale?).</summary>
    public const string EnderecoDaSessaoViva = "/sessao/viva";

    public static IServiceCollection AddAcesso(this IServiceCollection servicos, IConfiguration configuracao, IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(ambiente);

        servicos.AddAcessoNaAplicacao();
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddScoped<IRepositorioDeAcesso, RepositorioDeAcesso>();
        servicos.AddSingleton<IHashDeSenha, HashDeSenhaPbkdf2>();
        servicos.AddSingleton<IProtecaoDeSegredos, ProtecaoDeSegredos>();
        servicos.AddSingleton<ComputadorConfiavel>();
        servicos.AddSingleton<CacheDeAcessos>();
        servicos.AddSingleton<IAvisoDeMudancaDeAcesso>(s => s.GetRequiredService<CacheDeAcessos>());
        servicos.AddHttpContextAccessor();
        servicos.AddScoped<SessaoDaConexao>();
        servicos.AddScoped<EscopoDeOperacao>();
        servicos.AddScoped<SituacaoDoEmailNaEntrada>();
        servicos.TryAddSingleton<CDML.Aplicacao.Portas.IEnvioDeEmail, EmailNaoLigado>();
        servicos.AddScoped<CDML.Aplicacao.Portas.IUsuarioAtual, UsuarioAtualDaSessao>();
        servicos.TryAddEnumerable(ServiceDescriptor.Scoped<CircuitHandler, CircuitoDeAcesso>());
        servicos.AddHostedService<PreparacaoNaPartida>();
        // v89: o "Quem atende" escrito à mão vira ligação com os profissionais (uma vez, com trilha).
        servicos.AddHostedService<CDML.Web.Implantacao.LigacaoDasEspecialidadesNaPartida>();
        // v95: o preço antigo por especialidade ganha o tipo de atendimento dele (uma vez, com trilha).
        servicos.AddHostedService<CDML.Web.Implantacao.ServicosSemEspecialidadeNaPartida>();

        // Chaves da proteção de dados: fora do banco, numa pasta que a implantação copia para a reserva.
        var protecao = servicos.AddDataProtection().SetApplicationName("CDML");
        var pasta = configuracao["Acesso:PastaDasChaves"];
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            protecao.PersistKeysToFileSystem(new DirectoryInfo(pasta));
        }
        else if (!ambiente.IsDevelopment() && !string.Equals(ambiente.EnvironmentName, "Testes", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Falta a pasta das chaves: defina Acesso__PastaDasChaves. Sem ela, o segundo fator e as sessões se perdem a cada reinício.");
        }

        servicos.AddAuthentication(NomesDaSessao.Esquema)
            .AddCookie(NomesDaSessao.Esquema, o =>
            {
                o.Cookie.Name = NomesDaSessao.CookieDaSessao;
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.Path = "/";
                o.ExpireTimeSpan = NomesDaSessao.Ociosidade;
                o.SlidingExpiration = true;
                o.LoginPath = "/entrar";
                o.LogoutPath = "/sair";
                o.AccessDeniedPath = "/acesso-negado";
                o.ReturnUrlParameter = "voltar";
                // Primeira carga negada (favorito, endereço digitado): antes do "acesso negado", a rota alternativa desta pessoa
                // (Moldura.RotaAlternativa: o /caixa de antes leva quem só tem o caixa do balcão ao caixa dele). A tela negada não desenha.
                o.Events.OnRedirectToAccessDenied = contexto =>
                {
                    var usuario = contexto.HttpContext.RequestServices.GetService<CDML.Aplicacao.Portas.IUsuarioAtual>();
                    var alternativa = usuario is null ? null : CDML.Web.Moldura.RotaAlternativa.Para(contexto.Request.Path.Value ?? string.Empty, usuario);
                    contexto.Response.Redirect(alternativa is null ? contexto.RedirectUri : contexto.Request.PathBase + alternativa);
                    return Task.CompletedTask;
                };
                o.Events.OnValidatePrincipal = async contexto =>
                {
                    var servicosDoPedido = contexto.HttpContext.RequestServices;
                    if (contexto.Principal is null || !await EstadoDeAutenticacaoRevalidado.SessaoValeAsync(contexto.Principal,
                            servicosDoPedido.GetRequiredService<CacheDeAcessos>(), servicosDoPedido.GetRequiredService<TimeProvider>(), contexto.HttpContext.RequestAborted))
                    {
                        contexto.RejectPrincipal();
                        await contexto.HttpContext.SignOutAsync(NomesDaSessao.Esquema);
                    }
                };
            })
            // O portal do paciente: cookie próprio, separado da sessão da equipe (decisão do dono, 19/11/2026). Cada pedido confere
            // no banco se o acesso continua ativo e com o mesmo carimbo (senha trocada ou acesso desativado derruba a sessão).
            .AddCookie(CDML.Web.Portal.SessaoNoPortal.Esquema, o =>
            {
                o.Cookie.Name = CDML.Web.Portal.SessaoNoPortal.Cookie;
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.Path = "/";
                o.ExpireTimeSpan = CDML.Web.Portal.SessaoNoPortal.Ociosidade;
                o.SlidingExpiration = true;
                o.LoginPath = "/portal/entrar";
                o.LogoutPath = "/portal/sair";
                o.AccessDeniedPath = "/portal/entrar";
                o.ReturnUrlParameter = "voltar";
                o.Events.OnValidatePrincipal = async contexto =>
                {
                    var lida = CDML.Web.Portal.SessaoNoPortal.Ler(contexto.Principal);
                    var portal = contexto.HttpContext.RequestServices.GetRequiredService<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>();
                    var valida = lida is null ? null : await portal.SessaoAsync(lida.AcessoId, lida.Carimbo, contexto.HttpContext.RequestAborted);
                    if (valida is null)
                    {
                        contexto.RejectPrincipal();
                        await contexto.HttpContext.SignOutAsync(CDML.Web.Portal.SessaoNoPortal.Esquema);
                    }
                };
            })
            .AddCookie(NomesDaSessao.EsquemaDaEntrada, o =>
            {
                o.Cookie.Name = NomesDaSessao.CookieDaEntrada;
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                o.Cookie.SameSite = SameSiteMode.Strict;
                o.Cookie.Path = "/";
                o.ExpireTimeSpan = NomesDaSessao.ValidadeDaEntrada;
                o.SlidingExpiration = false;
                o.LoginPath = "/entrar";
            });

        servicos.AddSingleton<IAuthorizationPolicyProvider, PoliticasDePermissao>();
        servicos.AddSingleton<IAuthorizationHandler, ConferenciaDePermissao>();
        servicos.AddAuthorizationBuilder()
            // Toda página exige sessão, salvo a que disser [AllowAnonymous] (as da entrada) e o
            // script do Blazor (/_framework), que as telas de entrada também carregam.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(NomesDaSessao.Esquema)
                .RequireAssertion(c => c.User.Identity?.IsAuthenticated == true ||
                                       (c.Resource is HttpContext http && http.Request.Path.StartsWithSegments("/_framework", StringComparison.Ordinal)))
                .Build());
        servicos.AddCascadingAuthenticationState();
        servicos.AddScoped<AuthenticationStateProvider, EstadoDeAutenticacaoRevalidado>();

        // Freio por endereço nos formulários da entrada (o bloqueio por conta é a outra metade) e nos outros endereços abertos:
        // LimitesDaBorda. Dono, 20/11/2026: o 2FA e o limite de tentativas saem por configuração (Acesso__SegundoFator,
        // Acesso__LimiteDeTentativas).
        var politica = new CDML.Aplicacao.Acesso.PoliticaDaEntrada(
            configuracao.GetValue("Acesso:SegundoFator", true), configuracao.GetValue("Acesso:LimiteDeTentativas", true));
        servicos.AddSingleton(politica);
        servicos.AddLimitesDaBorda(configuracao, politica);

        var proxyNoMesmoComputador = configuracao.GetValue("Servidor:ProxyNoMesmoComputador", false);
        servicos.Configure<ForwardedHeadersOptions>(o =>
        {
            // O Nginx da mesma máquina repassa o endereço de quem pediu e o HTTPS. Por padrão, só o
            // loopback é ouvido. Com a aplicação num soquete de arquivo (implantação padrão), não há
            // endereço de origem; como só o Nginx alcança o soquete, Servidor__ProxyNoMesmoComputador=true
            // manda confiar no cabeçalho dele. Nunca ligue isso com a aplicação escutando em porta pública.
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            if (proxyNoMesmoComputador)
            {
                o.KnownIPNetworks.Clear();
                o.KnownProxies.Clear();
            }
        });

        return servicos;
    }

    /// <summary>Cabeçalhos de segurança, proxy, freio, autenticação e autorização. Depois de UseStaticFiles e antes de UseAntiforgery.</summary>
    public static WebApplication UseAcesso(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseForwardedHeaders();
        app.Use(async (http, proximo) =>
        {
            var h = http.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["Referrer-Policy"] = "no-referrer"; // o endereço de redefinição de senha leva um token
            h["X-Frame-Options"] = "DENY";
            h["Content-Security-Policy"] = PoliticaDeConteudo;
            h["Permissions-Policy"] = PoliticaDePermissoes;
            h["Cross-Origin-Opener-Policy"] = "same-origin"; // outra aba aberta a partir daqui não alcança esta janela
            if (http.Request.Path.StartsWithSegments("/entrar", StringComparison.OrdinalIgnoreCase))
            {
                h.CacheControl = "no-store";
            }

            await proximo(http);
        });
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }

    /// <summary>As páginas de etapa da entrada (as que exigem a entrada pela metade: <c>PaginaDaEntrada.ExigirEtapaAsync</c>).</summary>
    public static readonly string[] EtapasDaEntrada = ["/entrar/nova-senha", "/entrar/codigo", "/entrar/aplicativo", "/entrar/recuperacao"];

    /// <summary>
    /// B14 (bug bounty v13): o formulário da entrada enviado com o token antiforgery vencido ou de outra sessão (a página ficou
    /// aberta, a pessoa entrou em outra aba, o servidor reiniciou) caía numa tela técnica em inglês ("A valid antiforgery
    /// token was not provided…"). Agora volta para a entrada com a frase do que fazer. Só nos endereços da entrada; depois
    /// de UseAntiforgery, que deixa o resultado da validação no pedido.
    /// </summary>
    public static WebApplication UseEntradaVencida(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Use(async (http, proximo) =>
        {
            if (HttpMethods.IsPost(http.Request.Method)
                && http.Request.Path.StartsWithSegments("/entrar", StringComparison.OrdinalIgnoreCase)
                && http.Features.Get<IAntiforgeryValidationFeature>() is { IsValid: false })
            {
                http.Response.Redirect("/entrar?expirou=1");
                return;
            }

            // v114 (uso real, 23/11 e 05/12): o formulário de uma etapa (nova senha, código, aplicativo, recuperação) enviado
            // depois que a entrada pela metade acabou (a sessão venceu, ou o segundo toque no botão depois da troca aceita). O token
            // ainda valia, mas sem a etapa a página mandava para a entrada no meio do envio e a resposta saía 400 sem corpo (tela
            // em branco). Agora volta para a entrada com a frase, antes da página.
            if (HttpMethods.IsPost(http.Request.Method) && EtapasDaEntrada.Contains(http.Request.Path.Value ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                var pendente = await EntradaEmAndamento.LerAsync(http);
                if (pendente is null || !await EntradaEmAndamento.CarimboValeAsync(http, pendente))
                {
                    if (pendente is not null) await EntradaEmAndamento.EncerrarAsync(http);
                    http.Response.Redirect("/entrar?venceu=1");
                    return;
                }
            }

            await proximo(http);
        });
        return app;
    }

    /// <summary>
    /// Pentest 20/11: num endpoint mínimo que não lê formulário, o RequireAntiforgeryToken só marca a validação, não recusa; um
    /// POST sem token (ou vindo de outro subdomínio) encerrava a sessão. Sem o token da própria página, não sai: volta ao início.
    /// </summary>
    /// <remarks>
    /// O UseAntiforgery já conferiu o formulário e deixou o resultado no pedido; sem esse resultado (pedido que não é
    /// formulário), também não vale: o botão de sair é sempre um formulário com o token.
    /// </remarks>
    private static Task<bool> TokenDaSaidaValeAsync(HttpContext http) =>
        Task.FromResult(http.Features.Get<IAntiforgeryValidationFeature>() is { IsValid: true });

    /// <summary>Os endereços de sair (POST com antiforgery). As páginas da entrada vêm pelo MapRazorComponents.</summary>
    public static WebApplication MapAcesso(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapPost("/sair", async (HttpContext http, ServicoDeEntrada entrada, CDML.Aplicacao.Portas.IUsuarioAtual usuario) =>
        {
            if (!await TokenDaSaidaValeAsync(http))
            {
                return Results.LocalRedirect("/");
            }

            if (usuario.Id is { } id)
            {
                var confiavel = http.RequestServices.GetRequiredService<ComputadorConfiavel>();
                var confiancaAntes = confiavel.Ler(http, id);
                if (await entrada.SairAsync(id, EntradaEmAndamento.Origem(http)) is { } troca && confiancaAntes == troca.Antes)
                {
                    confiavel.Reconfirmar(http, id, troca.Depois);
                }
            }

            await http.SignOutAsync(NomesDaSessao.Esquema);
            return Results.LocalRedirect("/entrar?saiu=1");
        }).WithMetadata(new RequireAntiforgeryTokenAttribute());

        app.MapPost("/sair/todas", async (HttpContext http, ServicoDeEntrada entrada, CDML.Aplicacao.Portas.IUsuarioAtual usuario) =>
        {
            if (!await TokenDaSaidaValeAsync(http))
            {
                return Results.LocalRedirect("/");
            }

            if (usuario.Id is { } id)
            {
                await entrada.SairDeTodasAsync(id, EntradaEmAndamento.Origem(http));
            }

            await http.SignOutAsync(NomesDaSessao.Esquema);
            ComputadorConfiavel.Esquecer(http);
            return Results.LocalRedirect("/entrar?saiu=todas");
        }).WithMetadata(new RequireAntiforgeryTokenAttribute());

        // v106 (defeito da produção, 02/12/2026): a tela Blazor fica aberta o dia todo e não manda o cookie; sem isto a sessão de
        // 60 min de ociosidade vencia com a pessoa trabalhando, e a reconexão depois da troca de cor voltava 401 (tela morta).
        // O cdml-reconexao.js chama aqui quando há uso (no máximo a cada 5 min): o cookie desliza. A ociosidade de verdade continua.
        // Também diz à tela caída se o servidor responde (204: sessão vale; 401: venceu, recarrega e vai à entrada com ?voltar=).
        app.MapGet(EnderecoDaSessaoViva, (HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.NoContent();
        }).DisableRateLimiting();

        // Saúde: para o vigia, para o balanceador e para conferir a troca de máquina. Sem dado nenhum da clínica.
        // v98 (01/12): falha passageira (Postgres reiniciado) limpa o pool e tenta de novo uma vez (VerificacaoDaSaude).
        app.MapGet("/saude", async (CDML.Infraestrutura.Persistencia.BancoCdml banco, ILogger<VerificacaoDaSaude> log, CancellationToken ct) =>
        {
            var conexao = banco.Database.GetDbConnection(); // a conexão do pool do banco, direto (sem o "fail" do EF na 1ª tentativa)
            var r = await new VerificacaoDaSaude(log).VerificarAsync(c => LerSeEReservaAsync(conexao, c),
                () => { if (conexao is Npgsql.NpgsqlConnection n) Npgsql.NpgsqlConnection.ClearPool(n); }, ct);
            return Results.Text(r.Texto, statusCode: r.Status);
        }).AllowAnonymous().DisableRateLimiting();

        return app;
    }

    /// <summary>pg_is_in_recovery(): verdadeiro quando o banco é a reserva (só leitura). Abre e fecha a conexão a cada pergunta.</summary>
    private static async Task<bool> LerSeEReservaAsync(System.Data.Common.DbConnection conexao, CancellationToken ct)
    {
        await conexao.OpenAsync(ct);
        try
        {
            await using var comando = conexao.CreateCommand();
            comando.CommandText = "SELECT pg_is_in_recovery()";
            return await comando.ExecuteScalarAsync(ct) is true;
        }
        finally
        {
            await conexao.CloseAsync();
        }
    }
}

/// <summary>Na partida: garante os perfis de partida e entrega as permissões de módulo novo. Falha vira aviso no registro, não impede a partida.</summary>
public sealed class PreparacaoNaPartida(IServiceScopeFactory escopos, IConfiguration configuracao, ILogger<PreparacaoNaPartida> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuracao.GetValue("Acesso:PrepararNaPartida", true))
        {
            return;
        }

        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var novas = await escopo.ServiceProvider.GetRequiredService<PreparacaoDoAcesso>().PrepararAsync(cancellationToken);
            if (novas > 0)
            {
                log.PermissoesNovas(novas);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.PreparacaoFalhou(e);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
