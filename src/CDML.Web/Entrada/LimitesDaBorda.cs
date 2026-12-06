using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace CDML.Web.Entrada;

/// <summary>
/// O freio por endereço na borda HTTP (decisão em docs/decisoes/borda-limites-e-cabecalhos.md). Vale só nos endereços que
/// pedem uma das políticas abaixo; não há freio global: o circuito do Blazor (/_blazor), os estáticos e a /saude nunca são
/// freados. O endereço é o de quem pediu, já resolvido pelo ForwardedHeaders (o Nginx da mesma máquina); IPv6 conta pelo
/// /64, que é o que uma casa ou uma clínica recebe do provedor.
/// </summary>
/// <remarks>
/// A clínica inteira sai por um endereço só (NAT): os números são de uma clínica cheia, não de uma pessoa. O bloqueio por
/// conta (5 erros seguidos, <c>Usuario.TentativasAntesDoBloqueio</c>) é a outra metade; este freio segura a enxurrada que
/// tenta muitas contas a partir do mesmo endereço. O Nginx tem a primeira barreira, com o dobro destes números
/// (deploy/nginx/cdml-limites-zonas.conf): quem responde primeiro é a aplicação, com a frase.
/// </remarks>
public static partial class LimitesDaBorda
{
    /// <summary>Os envios (POST) dos formulários da entrada da equipe e do portal: senha, código, aplicativo, recuperação, senha nova.</summary>
    public const string Entrada = "entrada";

    /// <summary>O pedido de redefinição da senha por e-mail ("Esqueci a senha"): manda e-mail, então é mais estreito.</summary>
    public const string PedidosDeSenha = "pedidos-de-senha";

    /// <summary>O webhook do WhatsApp (GET de verificação e POST da Meta).</summary>
    public const string Webhook = "webhook";

    /// <summary>Arquivos que o portal do paciente monta na hora, fora do login da equipe (o PDF do exame de imagem).</summary>
    public const string ArquivosDoPortal = "arquivos-do-portal";

    /// <summary>A frase que volta na tela de entrada (Entrar, portal) quando o freio segura um formulário.</summary>
    public const string FraseDeMuitasTentativas = "Muitas tentativas seguidas a partir desta rede. Espere alguns minutos e tente de novo.";

    /// <summary>O parâmetro do endereço que leva a frase para a tela (<c>?muitas=1</c>), como o <c>?expirou=1</c> da entrada vencida.</summary>
    public const string ParametroDaFrase = "muitas";

    public static IServiceCollection AddLimitesDaBorda(this IServiceCollection servicos, IConfiguration configuracao, CDML.Aplicacao.Acesso.PoliticaDaEntrada politica)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(politica);
        var limites = OpcoesDaBorda.Ler(configuracao);
        servicos.AddSingleton(limites);
        servicos.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (contexto, ct) => ResponderAsync(contexto.HttpContext, contexto.Lease, ct);

            // Os formulários da entrada só freiam o envio; abrir a página nunca. Desligar o limite de tentativas (Acesso__LimiteDeTentativas)
            // desliga também este freio, como sempre foi (PoliticaDaEntrada).
            o.AddPolicy(Entrada, http => politica.LimiteDeTentativas && HttpMethods.IsPost(http.Request.Method)
                ? Janela(http, limites.EntradaPorMinuto, TimeSpan.FromMinutes(1))
                : RateLimitPartition.GetNoLimiter("leitura"));
            o.AddPolicy(PedidosDeSenha, http => politica.LimiteDeTentativas && HttpMethods.IsPost(http.Request.Method)
                ? Janela(http, limites.PedidosDeSenhaPorQuartoDeHora, TimeSpan.FromMinutes(15))
                : RateLimitPartition.GetNoLimiter("leitura"));
            o.AddPolicy(Webhook, http => Janela(http, limites.WebhookPorMinuto, TimeSpan.FromMinutes(1)));
            o.AddPolicy(ArquivosDoPortal, http => Janela(http, limites.ArquivosDoPortalPorMinuto, TimeSpan.FromMinutes(1)));
        });
        return servicos;
    }

    /// <summary>Janela deslizante em 6 partes (sem o "dobro na virada" da janela fixa), uma por endereço. Zero ou menos desliga.</summary>
    private static RateLimitPartition<string> Janela(HttpContext http, int permitidos, TimeSpan janela) =>
        permitidos <= 0
            ? RateLimitPartition.GetNoLimiter("desligado")
            : RateLimitPartition.GetSlidingWindowLimiter(ChaveDoEndereco(http.Connection.RemoteIpAddress), _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permitidos,
                Window = janela,
                SegmentsPerWindow = 6,
                QueueLimit = 0,
            });

    /// <summary>
    /// A chave do freio: o IPv4 como está (inclusive o IPv4 dentro de IPv6); o IPv6 pelo prefixo /64, porque quem tem um
    /// IPv6 tem o /64 inteiro e trocaria de endereço a cada pedido. Sem endereço (soquete sem o Nginx), uma chave só.
    /// </summary>
    public static string ChaveDoEndereco(IPAddress? endereco)
    {
        if (endereco is null)
        {
            return "?";
        }

        if (endereco.IsIPv4MappedToIPv6)
        {
            endereco = endereco.MapToIPv4();
        }

        if (endereco.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return endereco.ToString();
        }

        var bytes = endereco.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    /// <summary>Para onde volta o formulário freado (a mesma tela de entrada, com a frase); nulo se o endereço não é de formulário de entrada.</summary>
    public static string? VoltaDoFormulario(PathString caminho)
    {
        var p = caminho.Value ?? string.Empty;
        if (p.Equals("/portal/nova-senha", StringComparison.OrdinalIgnoreCase))
        {
            return "/portal/nova-senha?" + ParametroDaFrase + "=1";
        }

        if (caminho.StartsWithSegments("/portal", StringComparison.OrdinalIgnoreCase))
        {
            return "/portal/entrar?" + ParametroDaFrase + "=1";
        }

        return caminho.StartsWithSegments("/entrar", StringComparison.OrdinalIgnoreCase) ? "/entrar?" + ParametroDaFrase + "=1" : null;
    }

    /// <summary>"Tente de novo em 40 segundos" / "em 2 minutos": o tempo do Retry-After, por extenso.</summary>
    public static string FraseDaEspera(int segundos)
    {
        var minutos = (segundos + 59) / 60;
        var quando = segundos switch
        {
            <= 1 => "1 segundo",
            < 60 => segundos.ToString(CultureInfo.InvariantCulture) + " segundos",
            _ when minutos == 1 => "1 minuto",
            _ => minutos.ToString(CultureInfo.InvariantCulture) + " minutos",
        };
        return "Muitos pedidos seguidos a partir deste endereço. Tente de novo em " + quando + ".";
    }

    /// <summary>
    /// O formulário de entrada freado volta para a tela com a frase (303, como a entrada vencida volta com a dela): a pessoa vê o
    /// aviso no lugar de sempre, e não uma página técnica. Qualquer outro pedido recebe 429, o Retry-After e a frase em texto.
    /// Com corpo, a reexecução da "não encontrada" (UseStatusCodePagesWithReExecute) não troca a resposta.
    /// </summary>
    private static async ValueTask ResponderAsync(HttpContext http, RateLimitLease lease, CancellationToken ct)
    {
        var espera = lease.TryGetMetadata(MetadataName.RetryAfter, out var tempo) && tempo > TimeSpan.Zero
            ? tempo
            : TimeSpan.FromSeconds(5); // o freio de concorrência (imagens do exame) não diz o tempo: a vaga abre em segundos
        var segundos = (int)Math.Ceiling(espera.TotalSeconds);
        var log = http.RequestServices.GetService<ILoggerFactory>()?.CreateLogger(typeof(LimitesDaBorda).FullName!);
        if (log is not null)
        {
            // Só o molde da rota (DX 14): o caminho bruto leva o token da redefinição de senha e o id do exame do portal.
            Freado(log, http.Request.Method, CDML.Web.Situacao.Medidores.TelaDe(http.Request.Path.Value), segundos);
        }

        if (HttpMethods.IsPost(http.Request.Method) && VoltaDoFormulario(http.Request.Path) is { } volta)
        {
            http.Response.StatusCode = StatusCodes.Status303SeeOther;
            http.Response.Headers.Location = volta;
            http.Response.Headers.CacheControl = "no-store";
            return;
        }

        http.Response.Headers.RetryAfter = segundos.ToString(CultureInfo.InvariantCulture);
        http.Response.Headers.CacheControl = "no-store";
        http.Response.ContentType = "text/plain; charset=utf-8";
        await http.Response.WriteAsync(FraseDaEspera(segundos), ct);
    }

    // Sem o endereço de quem pediu: o registro do Nginx já o tem, e aqui ele seria dado pessoal sem finalidade nova (LGPD).
    [LoggerMessage(EventId = 8402, Level = LogLevel.Warning, Message = "Freio da borda: {Metodo} {Rota} recusado; tente de novo em {Segundos} s.")]
    private static partial void Freado(ILogger log, string metodo, string rota, int segundos);
}

/// <summary>
/// Os números do freio, da seção <c>Borda:Limites</c> (variáveis <c>Borda__Limites__EntradaPorMinuto</c> etc.). Zero desliga
/// aquele freio; sem valor, vale o padrão. <c>Acesso:EnviosDaEntradaPorMinuto</c> é o nome antigo do primeiro e, se estiver
/// definido, ainda vale (os robôs e os testes o usam).
/// </summary>
/// <param name="EntradaPorMinuto">
/// Envios de formulário de entrada por minuto, por endereço. 30: uma clínica de 40 pessoas chegando juntas às 7h, cada uma com
/// senha e código, mais erros de digitação, fica abaixo de 20 por minuto. Um robô com 30 por minuto, contra o bloqueio de 5
/// erros por conta, testa no máximo 6 contas por minuto, e cada uma fica 5 minutos travada.
/// </param>
/// <param name="PedidosDeSenhaPorQuartoDeHora">"Esqueci a senha" por 15 minutos, por endereço. 10: ninguém esquece a senha 10 vezes
/// num quarto de hora; o e-mail para cada conta já tem intervalo próprio no serviço.</param>
/// <param name="WebhookPorMinuto">Pedidos ao webhook do WhatsApp por minuto, por endereço. 600 (10 por segundo): a Meta entrega
/// em rajada (um status por mensagem enviada) e de vários endereços; sem assinatura, nada é lido.</param>
/// <param name="ArquivosDoPortalPorMinuto">PDFs que o portal monta na hora, por minuto, por endereço. 60: o paciente abre um ou dois;
/// muitos pacientes saem pelo mesmo endereço da operadora do celular (CGNAT).</param>
public sealed record OpcoesDaBorda(int EntradaPorMinuto = 30, int PedidosDeSenhaPorQuartoDeHora = 10, int WebhookPorMinuto = 600, int ArquivosDoPortalPorMinuto = 60)
{
    public const string Secao = "Borda:Limites";

    public static OpcoesDaBorda Ler(IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var padrao = new OpcoesDaBorda();
        var secao = configuracao.GetSection(Secao);
        var entrada = configuracao["Acesso:EnviosDaEntradaPorMinuto"] is { Length: > 0 }
            ? configuracao.GetValue("Acesso:EnviosDaEntradaPorMinuto", padrao.EntradaPorMinuto)
            : secao.GetValue(nameof(EntradaPorMinuto), padrao.EntradaPorMinuto);
        return new OpcoesDaBorda(
            entrada,
            secao.GetValue(nameof(PedidosDeSenhaPorQuartoDeHora), padrao.PedidosDeSenhaPorQuartoDeHora),
            secao.GetValue(nameof(WebhookPorMinuto), padrao.WebhookPorMinuto),
            secao.GetValue(nameof(ArquivosDoPortalPorMinuto), padrao.ArquivosDoPortalPorMinuto));
    }
}
