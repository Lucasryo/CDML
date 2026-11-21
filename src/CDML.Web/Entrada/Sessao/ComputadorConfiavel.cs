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

    /// <summary>
    /// Sair troca o carimbo (pentest 20/11). Este computador, se era confiável, continua confiável até o MESMO prazo: o cookie
    /// é regravado com o carimbo novo. Os outros computadores, e cópias deste cookie, deixam de valer.
    /// </summary>
    public void Reconfirmar(HttpContext http, Guid usuarioId, Guid carimboNovo)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (!http.Request.Cookies.TryGetValue(NomesDaSessao.CookieDeConfianca, out var valor) || string.IsNullOrEmpty(valor))
        {
            return;
        }

        DateTimeOffset expira;
        try
        {
            var partes = _protetor.Unprotect(valor, out expira).Split('|');
            if (partes.Length != 2 || !Guid.TryParseExact(partes[0], "N", out var dono) || dono != usuarioId)
            {
                return;
            }
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return;
        }

        var resta = expira - relogio.GetUtcNow();
        if (resta <= TimeSpan.Zero)
        {
            return;
        }

        http.Response.Cookies.Append(NomesDaSessao.CookieDeConfianca, _protetor.Protect($"{usuarioId:N}|{carimboNovo:N}", expira), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = resta,
            IsEssential = true,
        });
    }

    public static void Esquecer(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.Response.Cookies.Delete(NomesDaSessao.CookieDeConfianca, new CookieOptions { Secure = true, Path = "/" });
    }
}
