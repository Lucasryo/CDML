using Microsoft.AspNetCore.DataProtection;

namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// "Confiar neste computador por 30 dias": um cookie cifrado e com prazo, que diz de quem é e com
/// que carimbo foi criado. Trocar senha, recadastrar o aplicativo ou "sair de todas as sessões"
/// muda o carimbo e desfaz a confiança em todos os computadores de uma vez.
/// </summary>
public sealed class ComputadorConfiavel(IDataProtectionProvider provedor, TimeProvider relogio)
{
    private readonly ITimeLimitedDataProtector _protetor = provedor.CreateProtector("CDML.Acesso.ComputadorConfiavel.v1").ToTimeLimitedDataProtector();

    public void Marcar(HttpContext http, Guid usuarioId, Guid carimbo)
    {
        ArgumentNullException.ThrowIfNull(http);
        var valor = _protetor.Protect($"{usuarioId:N}|{carimbo:N}", relogio.GetUtcNow() + NomesDaSessao.ValidadeDaConfianca);
        http.Response.Cookies.Append(NomesDaSessao.CookieDeConfianca, valor, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = NomesDaSessao.ValidadeDaConfianca,
            IsEssential = true,
        });
    }

    /// <summary>O carimbo gravado, se o cookie for deste usuário, legítimo e dentro do prazo.</summary>
    public Guid? Ler(HttpContext http, Guid usuarioId)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (!http.Request.Cookies.TryGetValue(NomesDaSessao.CookieDeConfianca, out var valor) || string.IsNullOrEmpty(valor))
        {
            return null;
        }

        try
        {
            var partes = _protetor.Unprotect(valor, out _).Split('|');
            return partes.Length == 2 &&
                   Guid.TryParseExact(partes[0], "N", out var dono) && dono == usuarioId &&
                   Guid.TryParseExact(partes[1], "N", out var carimbo)
                ? carimbo
                : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    public static void Esquecer(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.Response.Cookies.Delete(NomesDaSessao.CookieDeConfianca, new CookieOptions { Secure = true, Path = "/" });
    }
}
