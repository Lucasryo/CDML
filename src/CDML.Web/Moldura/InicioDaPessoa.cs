using CDML.Aplicacao.Portas;
using Fat = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Web.Moldura;

/// <summary>
/// Para onde "/" leva cada pessoa: o início do perfil dela, decidido pelas PERMISSÕES (nunca pelo nome do perfil). Quem
/// vê o financeiro (Financeiro, Gerente, Master, e o Faturamento de partida, que lê o financeiro) fica no painel do
/// Início; quem só fatura vai ao Painel do faturamento; a recepção, à tela da recepção; o profissional, ao Meu dia
/// (ou à própria agenda, sem o consultório); a enfermagem, à sala de procedimentos. Um destino só vale se a tela existe e abre para a pessoa: enquanto a tela da recepção não chegar, quem só tem
/// recepção cai em "Minha conta", que todo mundo abre. Ninguém cai num painel com valores que não pode ver.
/// </summary>
public static class InicioDaPessoa
{
    /// <summary>O painel do Início (o endereço "/" mostra o painel financeiro no lugar, sem trocar o endereço).</summary>
    public const string Painel = "";

    public const string PainelDoFaturamento = "faturamento";

    /// <summary>A tela inicial da recepção (criada pela frente da recepção).</summary>
    public const string Recepcao = "recepcao";

    /// <summary>O dia do profissional no consultório (Meu dia): quem atende começa por ele (pedido do dono, 17/11/2026).</summary>
    public const string MeuDia = "consultorio";

    /// <summary>Declarada pelo consultório (PermissoesDoConsultorio.Atender).</summary>
    public const string PermissaoDoConsultorio = "Consultorio.Atender";

    /// <summary>A agenda do dia do profissional, só leitura (criada pela frente da recepção).</summary>
    public const string MinhaAgenda = "minha-agenda";

    /// <summary>
    /// A sala de procedimentos: o início da enfermagem (a triagem, que era o dia dela, saiu do sistema em 22/11/2026). Quem
    /// também atende começa pelo Meu dia, que vem antes na ordem.
    /// </summary>
    public const string SalaDeProcedimentos = "consultorio/sala";

    /// <summary>Declarada pela sala de procedimentos (PermissoesDaSala.Registrar).</summary>
    public const string PermissaoDaSala = "SalaDeProcedimentos.Registrar";

    /// <summary>A conta da TV da sala de espera (perfil Painel de chamada): abre direto no painel, em tela cheia.</summary>
    public const string PainelDeChamada = "recepcao/painel";

    /// <summary>Declarada pela recepção (PermissoesDaRecepcao.VerPainel).</summary>
    public const string PermissaoDoPainel = "Recepcao.VerPainel";

    /// <summary>Quem não tem nenhum dos inícios acima: a própria conta, que toda sessão abre.</summary>
    public const string MinhaConta = "minha-conta";

    /// <summary>Declarada pela frente da recepção (PermissoesDaRecepcao.Ver). Texto aqui até a integração: um lugar só.</summary>
    public const string PermissaoDaRecepcao = "Recepcao.Ver";

    /// <summary>Declarada pela frente da recepção (PermissoesDaRecepcao.VerPropriaAgenda).</summary>
    public const string PermissaoDaPropriaAgenda = "Recepcao.VerPropriaAgenda";

    /// <summary>Os inícios, na ordem em que valem: o primeiro que a pessoa pode abrir ganha.</summary>
    public static readonly IReadOnlyList<(string Href, string Permissao)> Ordem =
    [
        (Painel, Fin.Ver),
        (PainelDoFaturamento, Fat.Ver),
        (Recepcao, PermissaoDaRecepcao),
        (MeuDia, PermissaoDoConsultorio),
        (MinhaAgenda, PermissaoDaPropriaAgenda),
        (SalaDeProcedimentos, PermissaoDaSala),
        (PainelDeChamada, PermissaoDoPainel),
    ];

    /// <summary>O início desta pessoa no sistema montado (a tela tem de existir e abrir para ela).</summary>
    public static string Destino(IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return Destino(usuario.Pode, href => href == Painel || PermissaoDasTelas.PodeAbrir(usuario, href));
    }

    /// <summary>
    /// A regra pura. <paramref name="abreATela"/> diz se a tela existe e abre (no sistema, pela permissão da própria tela);
    /// é perguntada antes da permissão, para não consultar permissão de módulo que ainda não chegou.
    /// </summary>
    public static string Destino(Func<string, bool> pode, Func<string, bool> abreATela)
    {
        ArgumentNullException.ThrowIfNull(pode);
        ArgumentNullException.ThrowIfNull(abreATela);
        foreach (var (href, permissao) in Ordem)
        {
            if (abreATela(href) && pode(permissao)) return href;
        }

        return MinhaConta;
    }
}
