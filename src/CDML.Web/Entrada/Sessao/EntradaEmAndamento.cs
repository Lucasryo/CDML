using System.Globalization;
using System.Security.Claims;
using CDML.Aplicacao.Acesso;
using Microsoft.AspNetCore.Authentication;

namespace CDML.Web.Entrada.Sessao;

/// <summary>Uma entrada pela metade, lida do cookie de 10 minutos.</summary>
/// <param name="Carimbo">O carimbo de segurança do usuário quando a etapa foi marcada: se mudou (senha nova, desativação), a etapa vence.</param>
/// <param name="Voltar">A tela de onde a pessoa veio (a sessão venceu com ela aberta): depois do código, volta para lá (v106).</param>
public sealed record EntradaPendente(Guid UsuarioId, EtapaDaEntrada Etapa, string? SegredoPendente, Guid? Carimbo = null, string? Voltar = null);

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

    public static async Task MarcarAsync(HttpContext http, Guid usuarioId, EtapaDaEntrada etapa, string? segredoPendente = null, string? voltar = null)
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

        if (DestinoDaVolta.Seguro(voltar) is { } destino && destino != "/")
        {
            afirmacoes.Add(new Claim(NomesDaSessao.AfirmacaoVoltar, destino));
        }

        // Segurança (auditoria de 19/11): a etapa leva o carimbo de agora; se ele mudar (nova senha provisória, redefinição,
        // desativação), a etapa vence em vez de valer pelos 10 minutos do cookie.
        if (await http.RequestServices.GetRequiredService<CacheDeAcessos>().ObterAsync(usuarioId, http.RequestAborted) is { } foto)
        {
            afirmacoes.Add(new Claim(NomesDaSessao.AfirmacaoCarimbo, foto.Carimbo.ToString()));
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

        return new EntradaPendente(id, etapa, usuario.FindFirstValue(NomesDaSessao.AfirmacaoSegredoPendente),
            Guid.TryParse(usuario.FindFirstValue(NomesDaSessao.AfirmacaoCarimbo), out var carimbo) ? carimbo : null,
            usuario.FindFirstValue(NomesDaSessao.AfirmacaoVoltar));
    }

    public static Task EncerrarAsync(HttpContext http) => http.SignOutAsync(NomesDaSessao.EsquemaDaEntrada);

    /// <summary>A etapa ainda vale: o usuário existe, está ativo e o carimbo é o mesmo de quando a etapa foi marcada.</summary>
    public static async Task<bool> CarimboValeAsync(HttpContext http, EntradaPendente pendente)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(pendente);
        var foto = await http.RequestServices.GetRequiredService<CacheDeAcessos>().ObterAsync(pendente.UsuarioId, http.RequestAborted);
        return foto is { Ativo: true } && pendente.Carimbo == foto.Carimbo;
    }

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
