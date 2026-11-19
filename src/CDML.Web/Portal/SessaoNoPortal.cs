using System.Security.Claims;
using CDML.Aplicacao.Portal;
using Microsoft.AspNetCore.Authentication;

namespace CDML.Web.Portal;

/// <summary>
/// A sessão do paciente no portal: um esquema de cookie próprio, separado do da equipe. A sessão da equipe não abre o portal e
/// a do paciente não abre o sistema (a política geral continua exigindo o esquema da equipe). O cookie guarda o acesso, o
/// paciente, o carimbo de segurança e se a troca de senha está pendente; a cada pedido, o carimbo é conferido no banco.
/// </summary>
public static class SessaoNoPortal
{
    public const string Esquema = "CDML.Portal";
    public const string Cookie = "__Host-cdml-portal";
    public const string AfirmacaoAcesso = "portal:acesso";
    public const string AfirmacaoPaciente = "portal:paciente";
    public const string AfirmacaoNome = "portal:nome";
    public const string AfirmacaoPrimeiroNome = "portal:primeiro-nome";
    public const string AfirmacaoCarimbo = "portal:carimbo";
    public const string AfirmacaoTrocar = "portal:trocar";

    public static readonly TimeSpan Ociosidade = TimeSpan.FromMinutes(30);

    public static ClaimsPrincipal Principal(SessaoDoPortal s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var id = new ClaimsIdentity(
        [
            new Claim(AfirmacaoAcesso, s.AcessoId.ToString()),
            new Claim(AfirmacaoPaciente, s.PacienteId.ToString()),
            new Claim(AfirmacaoNome, s.Nome),
            new Claim(AfirmacaoPrimeiroNome, s.PrimeiroNome),
            new Claim(AfirmacaoCarimbo, s.Carimbo.ToString()),
            new Claim(AfirmacaoTrocar, s.TrocarSenha ? "1" : "0"),
        ], Esquema);
        return new ClaimsPrincipal(id);
    }

    /// <summary>A sessão gravada no cookie (sem ir ao banco); nula se o principal não é do portal.</summary>
    public static SessaoDoPortal? Ler(ClaimsPrincipal? principal)
    {
        if (principal?.Identity is not { IsAuthenticated: true, AuthenticationType: Esquema }) return null;
        string? V(string t) => principal.FindFirst(t)?.Value;
        return Guid.TryParse(V(AfirmacaoAcesso), out var acesso) && Guid.TryParse(V(AfirmacaoPaciente), out var paciente) && Guid.TryParse(V(AfirmacaoCarimbo), out var carimbo)
            ? new SessaoDoPortal(acesso, paciente, V(AfirmacaoNome) ?? "Paciente", V(AfirmacaoPrimeiroNome) ?? "Paciente", carimbo, V(AfirmacaoTrocar) == "1")
            : null;
    }

    public static Task EntrarAsync(HttpContext http, SessaoDoPortal s) =>
        http.SignInAsync(Esquema, Principal(s), new AuthenticationProperties { IsPersistent = false, AllowRefresh = true });

    public static Task SairAsync(HttpContext http) => http.SignOutAsync(Esquema);

    /// <summary>A sessão do paciente neste pedido, conferida no banco pelo cookie (OnValidatePrincipal); nula sem sessão.</summary>
    public static async Task<SessaoDoPortal?> AtualAsync(HttpContext http)
    {
        var r = await http.AuthenticateAsync(Esquema);
        return r.Succeeded ? Ler(r.Principal) : null;
    }
}
