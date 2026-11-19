using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace CDML.Robos.Apoio;

/// <summary>
/// As telas do sistema, lidas das rotas (@page) do CDML.Web. Tela nova entra nos robôs sem ninguém lembrar.
/// </summary>
public static class Telas
{
    /// <summary>
    /// Endereços que não são telas de trabalho: a entrada (a sessão já existe), a página de erro, as de "não pode" e o portal do
    /// paciente (outra sessão e outra moldura, percorrido à parte).
    /// </summary>
    private static readonly string[] ForaDoPasseio = ["/entrar", "/Error", "/sair", "/acesso-negado", "/nao-encontrada", "/portal"];

    /// <summary>
    /// Telas que o explorador abre e olha, mas onde não clica: mexem na conta da própria gestora (senha, aplicativo,
    /// acessos) e um clique ao acaso trancaria o robô do lado de fora.
    /// </summary>
    public static readonly string[] SoOlhar = ["/minha-conta", "/acessos"];

    public static IReadOnlyList<string> Todas { get; } = typeof(CDML.Web.RegistroDasTelas).Assembly.GetTypes()
        .SelectMany(t => t.GetCustomAttributes<RouteAttribute>())
        .Select(r => r.Template)
        .Where(r => !r.Contains('{', StringComparison.Ordinal))
        .Where(r => !ForaDoPasseio.Any(f => r.Equals(f, StringComparison.Ordinal) || r.StartsWith(f + "/", StringComparison.Ordinal)))
        .Distinct()
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>As telas da recepção (a moldura as agrupa pelo começo do endereço).</summary>
    public static IReadOnlyList<string> DaRecepcao => Todas.Where(t => t.StartsWith("/recepcao", StringComparison.Ordinal)).ToList();
}
