using System.Globalization;
using System.Security.Claims;
using CDML.Aplicacao.Acesso;
using Microsoft.AspNetCore.Authentication;

namespace CDML.Web.Entrada.Sessao;

/// <summary>Uma entrada pela metade, lida do cookie de 10 minutos.</summary>
public sealed record EntradaPendente(Guid UsuarioId, EtapaDaEntrada Etapa, string? SegredoPendente);

/// <summary>
/// Os passos entre a senha e a sessão. Enquanto falta o código, a pessoa tem só o cookie da
/// entrada (10 min, cifrado, sem permissão nenhuma); a sessão de verdade só abre no fim.
/// </summary>
public static class EntradaEmAndamento
{
    public static string Rota(EtapaDaEntrada etapa) => etapa switch
    {
        EtapaDaEntrada.TrocarSenha => "/entrar/nova-senha",
        EtapaDaEntrada.CadastrarSegundoFator => "/entrar/aplicativo",
        EtapaDaEntrada.PedirCodigo => "/entrar/codigo",
        EtapaDaEntrada.Concluida => "/",
        _ => "/entrar",
    };

    public static async Task MarcarAsync(HttpContext http, Guid usuarioId, EtapaDaEntrada etapa, string? segredoPendente = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        var afirmacoes = new List<Claim>
        {
            new(NomesDaSessao.AfirmacaoId, usuarioId.ToString()),
            new(NomesDaSessao.AfirmacaoEtapa, etapa.ToString()),
        };
        if (segredoPendente is not null)
        {
            afirmacoes.Add(new Claim(NomesDaSessao.AfirmacaoSegredoPendente, segredoPendente));
        }

        await http.SignInAsync(NomesDaSessao.EsquemaDaEntrada, new ClaimsPrincipal(new ClaimsIdentity(afirmacoes, NomesDaSessao.EsquemaDaEntrada)),
            new AuthenticationProperties { IsPersistent = false, ExpiresUtc = DateTimeOffset.UtcNow + NomesDaSessao.ValidadeDaEntrada, AllowRefresh = false });
    }

    public static async Task<EntradaPendente?> LerAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var resultado = await http.AuthenticateAsync(NomesDaSessao.EsquemaDaEntrada);
        var usuario = resultado.Principal;
        if (!resultado.Succeeded || usuario is null ||
            !Guid.TryParse(usuario.FindFirstValue(NomesDaSessao.AfirmacaoId), out var id) ||
            !Enum.TryParse<EtapaDaEntrada>(usuario.FindFirstValue(NomesDaSessao.AfirmacaoEtapa), out var etapa))
        {
            return null;
        }

        return new EntradaPendente(id, etapa, usuario.FindFirstValue(NomesDaSessao.AfirmacaoSegredoPendente));
    }

    public static Task EncerrarAsync(HttpContext http) => http.SignOutAsync(NomesDaSessao.EsquemaDaEntrada);

    /// <summary>Fim da entrada: troca o cookie da metade pelo da sessão.</summary>
    public static async Task AbrirSessaoAsync(HttpContext http, QuemEntrou quem)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(quem);
        await EncerrarAsync(http);
        var identidade = new ClaimsIdentity(
        [
            new Claim(NomesDaSessao.AfirmacaoId, quem.Id.ToString()),
            new Claim(NomesDaSessao.AfirmacaoNome, quem.Nome),
            new Claim(NomesDaSessao.AfirmacaoEmail, quem.Email),
            new Claim(NomesDaSessao.AfirmacaoCarimbo, quem.CarimboDeSeguranca.ToString()),
            new Claim(NomesDaSessao.AfirmacaoInicio, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ], NomesDaSessao.Esquema, NomesDaSessao.AfirmacaoNome, null);
        await http.SignInAsync(NomesDaSessao.Esquema, new ClaimsPrincipal(identidade), new AuthenticationProperties { IsPersistent = false });
    }

    /// <summary>De onde veio o pedido (atrás do proxy, o endereço que ele repassou).</summary>
    public static string? Origem(HttpContext http) => http?.Connection.RemoteIpAddress?.ToString();
}
