using CDML.Dominio.Recursos;

namespace CDML.Web.Moldura;

/// <summary>
/// Que rota pertence a que recurso (Configuração › Recursos), num lugar só: a moldura tira o item do menu e do Ctrl K e mostra
/// "Recurso desligado pela clínica" no lugar da tela; o layout do portal faz o mesmo nas páginas do paciente. A rota mais
/// específica vence (portal/pagar é do PIX, o resto de portal/ é do portal).
/// </summary>
public static class RotasDosRecursos
{
    public static readonly IReadOnlyList<(string Rota, string Chave)> Rotas =
    [
        ("portal/pagar", CatalogoDeRecursos.PixNoPortal),
        ("portal", CatalogoDeRecursos.PortalDoPaciente),
        ("recados", CatalogoDeRecursos.RecadosInternos),
        ("recepcao/crm", CatalogoDeRecursos.Crm),
        ("recepcao/rodada", CatalogoDeRecursos.Crm),
        ("recepcao/conversas", CatalogoDeRecursos.Crm),
    ];

    /// <summary>A chave do recurso da rota (sem barra no começo, com ou sem consulta); nula se a rota não é de recurso.</summary>
    public static string? ChaveDa(string caminho)
    {
        ArgumentNullException.ThrowIfNull(caminho);
        var c = caminho.Split('?', '#')[0].Trim('/');
        return Rotas.Where(r => c == r.Rota || c.StartsWith(r.Rota + "/", StringComparison.Ordinal))
            .OrderByDescending(r => r.Rota.Length).Select(r => r.Chave).FirstOrDefault();
    }

    /// <summary>O menu sem os itens de recurso desligado; módulo que fica sem item que abra some.</summary>
    public static IReadOnlyList<GrupoDoMenu> SemDesligados(IReadOnlyList<GrupoDoMenu> grupos, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(desligados);
        if (desligados.Count == 0) return grupos;
        return grupos.Select(g => g with { Itens = g.Itens.Where(i => ChaveDa(i.Href) is not { } c || !desligados.Contains(c)).ToList() })
            .Where(g => g.Itens.Any(i => !i.Fase2)).ToList();
    }
}
