using System.Reflection;
using CDML.Aplicacao.Portas;
using CDML.Web.Entrada.Sessao;
using Microsoft.AspNetCore.Components;

namespace CDML.Web.Moldura;

/// <summary>
/// Quem pode abrir um endereço do sistema, pela permissão que a PRÓPRIA tela exige ([ExigePermissao] na página): uma regra,
/// um lugar. Serve para não oferecer porta que leva a "sem permissão" (central de avisos). Endereço sem tela conhecida:
/// não. Tela sem exigência: sim (basta estar dentro do sistema).
/// </summary>
public static class PermissaoDasTelas
{
    private sealed record Rota(string[] Partes, string? Permissao);

    private static readonly IReadOnlyList<Rota> Rotas = typeof(PermissaoDasTelas).Assembly.GetTypes()
        .Where(t => typeof(IComponent).IsAssignableFrom(t))
        .SelectMany(t => t.GetCustomAttributes<RouteAttribute>().Select(r => new Rota(Partes(r.Template), t.GetCustomAttribute<ExigePermissaoAttribute>()?.Permissao)))
        .ToList();

    public static bool PodeAbrir(IUsuarioAtual usuario, string endereco)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var partes = Partes(endereco.Split('?', '#')[0]);
        var rota = Rotas.FirstOrDefault(r => Casa(r.Partes, partes));
        if (rota is null) return false;
        return rota.Permissao is null || rota.Permissao.Split(ExigePermissaoAttribute.Ou).Any(usuario.Pode);
    }

    private static string[] Partes(string caminho) => caminho.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>O endereço casa com o modelo da rota; os parâmetros opcionais no fim ("{Copia?}") podem faltar.</summary>
    private static bool Casa(string[] modelo, string[] partes)
    {
        var obrigatorias = modelo.Length;
        while (obrigatorias > 0 && modelo[obrigatorias - 1].EndsWith("?}", StringComparison.Ordinal)) obrigatorias--;
        return partes.Length >= obrigatorias && partes.Length <= modelo.Length
            && modelo.Zip(partes).All(p => p.First.StartsWith('{') || string.Equals(p.First, p.Second, StringComparison.OrdinalIgnoreCase));
    }
}
