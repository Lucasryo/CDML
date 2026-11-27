using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// Uma tela Blazor fica aberta o dia inteiro e não volta a mandar o cookie. A cada minuto este
/// provedor confere se a sessão ainda vale (conta ativa, mesmo carimbo, dentro das 10 horas);
/// se não, o circuito perde a autenticação e a tela volta para a entrada.
/// </summary>
public sealed class EstadoDeAutenticacaoRevalidado(ILoggerFactory log, CacheDeAcessos cache, TimeProvider relogio)
    : RevalidatingServerAuthenticationStateProvider(log)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        try
        {
            return await SessaoValeAsync(authenticationState.User, cache, relogio, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // O circuito está fechando (tela trocada ou fechada) no meio da conferência: o resultado não vale mais para ninguém.
            // Sem isto o Blazor registra "An error occurred while revalidating authentication state" (v84, robô do DICOM no CI).
            return true;
        }
    }

    /// <summary>A mesma conferência do cookie e do circuito: um lugar só decide se a sessão vale.</summary>
    public static async Task<bool> SessaoValeAsync(ClaimsPrincipal usuario, CacheDeAcessos cache, TimeProvider relogio, CancellationToken ct)
    {
        if (!Guid.TryParse(usuario.FindFirstValue(NomesDaSessao.AfirmacaoId), out var id) ||
            !Guid.TryParse(usuario.FindFirstValue(NomesDaSessao.AfirmacaoCarimbo), out var carimbo) ||
            !long.TryParse(usuario.FindFirstValue(NomesDaSessao.AfirmacaoInicio), NumberStyles.None, CultureInfo.InvariantCulture, out var inicio))
        {
            return false;
        }

        if (relogio.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(inicio) > NomesDaSessao.DuracaoMaxima)
        {
            return false;
        }

        var foto = await cache.ObterAsync(id, ct);
        return foto is { Ativo: true } && foto.Carimbo == carimbo;
    }
}
