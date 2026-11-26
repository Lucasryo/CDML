using CDML.Aplicacao.Portas;
using Financeiro = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Recepcao = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Moldura;

/// <summary>
/// Um Caixa só (navegação por setor, 25/11/2026): o caixa do dia (/caixa, só com Financeiro.OperarCaixa) e o caixa do balcão
/// (/recepcao/caixa). Quem tem os dois troca pelas abas (AbasDoCaixa).
/// </summary>
public static class EnderecoDoCaixa
{
    public const string DoDia = "caixa";
    public const string DoBalcao = "recepcao/caixa";

    public static bool VeODoDia(IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return usuario.Pode(Financeiro.OperarCaixa);
    }

    public static bool VeODoBalcao(IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return usuario.Pode(Recepcao.ReceberNoBalcao) || usuario.Pode(Recepcao.AbrirFecharCaixaDoBalcao);
    }
}

/// <summary>
/// A barreira de acesso negou um endereço: há outra tela que responde à mesma pergunta para esta pessoa? Usado ANTES de qualquer
/// tela desenhar, nos dois lugares onde se decide pelo "acesso negado": o cookie da sessão (primeira carga, favorito) e
/// SemPermissao (navegação dentro do circuito). A tela negada nunca abre; a pessoa vai direto à alternativa.
/// Hoje: o favorito antigo /caixa leva quem só tem o caixa do balcão ao caixa dele (achado da homologação, 25/11/2026).
/// </summary>
public static class RotaAlternativa
{
    private static readonly Dictionary<string, Func<IUsuarioAtual, string?>> Mapa = new Dictionary<string, Func<IUsuarioAtual, string?>>(StringComparer.OrdinalIgnoreCase)
    {
        [EnderecoDoCaixa.DoDia] = u => EnderecoDoCaixa.VeODoBalcao(u) ? EnderecoDoCaixa.DoBalcao : null,
    };

    /// <summary>O endereço (relativo, com "/" na frente) para onde mandar quem teve <paramref name="caminho"/> negado; nulo: acesso negado.</summary>
    public static string? Para(string caminho, IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(caminho);
        ArgumentNullException.ThrowIfNull(usuario);
        var chave = caminho.Split('?', '#')[0].Trim('/');
        if (PermissaoDasTelas.PodeAbrir(usuario, chave)) return null;   // quem pode abrir a rota fica nela
        return Mapa.TryGetValue(chave, out var regra) && regra(usuario) is { } destino && PermissaoDasTelas.PodeAbrir(usuario, destino) ? "/" + destino : null;
    }
}
