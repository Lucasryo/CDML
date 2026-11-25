using CDML.Aplicacao.Portas;
using Financeiro = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Recepcao = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Moldura;

/// <summary>
/// Um Caixa só (navegação por setor, 25/11/2026): o caixa do dia (/caixa) e o caixa do balcão (/recepcao/caixa). O favorito
/// antigo /caixa continua abrindo: quem só tem o caixa do balcão vai para o dele, em vez de "acesso negado" (achado da
/// homologação, 25/11). Quem tem o caixa do dia fica nele, e quem tem os dois troca pelas abas (AbasDoCaixa).
/// </summary>
public static class EnderecoDoCaixa
{
    public const string DoDia = "caixa";
    public const string DoBalcao = "recepcao/caixa";

    /// <summary>A permissão que a tela do caixa do dia aceita na entrada: a dela ou a de um dos dois atos do balcão.</summary>
    public const string QuemEntraNoDoDia = Financeiro.OperarCaixa + "|" + Recepcao.ReceberNoBalcao + "|" + Recepcao.AbrirFecharCaixaDoBalcao;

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

    /// <summary>Para onde vai quem abre /caixa: nulo fica (tem o caixa do dia); senão, o caixa do balcão.</summary>
    public static string? AoAbrirODoDia(IUsuarioAtual usuario) => VeODoDia(usuario) ? null : DoBalcao;
}
