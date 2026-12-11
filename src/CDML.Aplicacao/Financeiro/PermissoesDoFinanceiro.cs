using System.Reflection;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// Permissões do financeiro e dos cadastros. O nome é o contrato com a frente de acessos: o gestor
/// liga cada uma por usuário numa tela, e <c>IUsuarioAtual.Pode(nome)</c> responde. Duas barreiras:
/// a tela esconde o que a pessoa não pode, e o serviço recusa com frase mesmo assim.
/// </summary>
public static class PermissoesDoFinanceiro
{
    /// <summary>Ver painel, listas, relatórios e detalhes.</summary>
    [Permissao("Financeiro", "ver", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string Ver = "Financeiro.Ver";

    /// <summary>Lançar e alterar contas a receber e a pagar (títulos), anexar comprovantes.</summary>
    [Permissao("Contas a receber e a pagar", "lançar", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string Lancar = "Financeiro.Lancar";

    /// <summary>Registrar recebimento (baixa de conta a receber) e emitir recibo.</summary>
    [Permissao("Contas a receber", "receber", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string Receber = "Financeiro.Receber";

    /// <summary>Registrar pagamento (baixa de conta a pagar), transferência e tarifa.</summary>
    [Permissao("Contas a pagar", "pagar", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string Pagar = "Financeiro.Pagar";

    /// <summary>
    /// Estornar movimento: desfazer uma baixa, uma saída ou um movimento de estoque. Do gestor. v114 (dono, 05/12/2026): era uma
    /// permissão só para quatro coisas; cancelar documentos, devolver ao paciente e corrigir a forma viraram permissões próprias,
    /// que herdam desta (quem tinha continua fazendo; quem não tinha continua sem). O código fica o mesmo.
    /// </summary>
    [Permissao("Contas a receber e a pagar", "estornar movimento", Descricao = "Desfazer uma baixa, uma saída lançada ou um movimento de estoque.")]
    public const string Estornar = "Financeiro.Estornar";

    [Permissao("Contas a receber e a pagar", "cancelar documentos", HerdaDe = Estornar,
        Descricao = "Cancelar conta, recibo, nota de serviço e pacote sem devolução de dinheiro.")]
    public const string CancelarDocumentos = "Financeiro.CancelarDocumentos";

    [Permissao("Contas a receber e a pagar", "devolver ao paciente", HerdaDe = Estornar,
        Descricao = "Devolver tudo ou parte no balcão, cancelar pacote com devolução e lançar a saída ligada a um atendimento.")]
    public const string DevolverAoPaciente = "Financeiro.DevolverAoPaciente";

    [Permissao("Contas a receber e a pagar", "corrigir a forma de pagamento", HerdaDe = Estornar, PerfisDePartida = PerfilDePartida.Recepcao,
        Descricao = "Trocar a forma ou a divisão de um recebimento do balcão sem devolver nem receber de novo.")]
    public const string CorrigirFormaDePagamento = "Financeiro.CorrigirFormaDePagamento";

    /// <summary>Aprovar ou recusar pagamento acima da alçada.</summary>
    [Permissao("Contas a pagar", "aprovar acima da alçada")]
    public const string Aprovar = "Financeiro.Aprovar";

    /// <summary>Operar o próprio caixa: abrir, sangria, suprimento, fechar.</summary>
    [Permissao("Caixa do dia", "operar o próprio caixa", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string OperarCaixa = "Financeiro.OperarCaixa";

    /// <summary>Reabrir caixa fechado (de qualquer operador).</summary>
    [Permissao("Caixa do dia", "reabrir caixa")]
    public const string ReabrirCaixa = "Financeiro.ReabrirCaixa";

    /// <summary>Fechar o mês.</summary>
    [Permissao("Fechamento do mês", "fechar")]
    public const string FecharMes = "Financeiro.FecharMes";

    /// <summary>Reabrir mês fechado. Só o gestor.</summary>
    [Permissao("Fechamento do mês", "reabrir")]
    public const string ReabrirMes = "Financeiro.ReabrirMes";

    /// <summary>Importar extrato e conciliar.</summary>
    [Permissao("Conciliação", "importar extrato e conciliar", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string Conciliar = "Financeiro.Conciliar";

    /// <summary>
    /// Configurar o financeiro: alçada, PIX e dados do recibo, feriados, recorrências, plano de contas e os cadastros de
    /// apoio. Operação da gerência (decisão do dono, 15/11/2026): o Gerente recebe de partida. O que fala com o mundo de
    /// fora (e-mail, WhatsApp) saiu daqui para <see cref="CDML.Aplicacao.Integracoes.PermissoesDasIntegracoes.Configurar"/>, que segue só do Master.
    /// </summary>
    [Permissao("Configuração do financeiro", "configurar", Descricao = "Alçada, PIX e dados do recibo, feriados, recorrências, plano de contas e cadastros de apoio.")]
    public const string Configurar = "Financeiro.Configurar";

    /// <summary>Gerar o pacote do contador e exportar planilhas.</summary>
    [Permissao("Fechamento do mês", "pacote do contador e exportações", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string Exportar = "Financeiro.Exportar";

    /// <summary>Cadastrar e encerrar regras de repasse dos profissionais. Da gestora.</summary>
    [Permissao("Repasses", "configurar regras")]
    public const string ConfigurarRepasses = "Financeiro.ConfigurarRepasses";

    /// <summary>Fechar o repasse de um profissional e gerar a conta a pagar. Da gestora.</summary>
    [Permissao("Repasses", "fechar e gerar conta a pagar")]
    public const string FecharRepasses = "Financeiro.FecharRepasses";

    /// <summary>Criar e alterar cadastros de contrapartes (paciente, convênio, fornecedor…).</summary>
    [Permissao("Cadastros", "criar e alterar", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string EditarCadastros = "Cadastros.Editar";

    public static IReadOnlyList<string> Todas { get; } =
        [Ver, Lancar, Receber, Pagar, Estornar, CancelarDocumentos, DevolverAoPaciente, CorrigirFormaDePagamento, Aprovar, OperarCaixa, ReabrirCaixa, FecharMes, ReabrirMes, Conciliar, Configurar, Exportar, EditarCadastros, ConfigurarRepasses, FecharRepasses];

    /// <summary>
    /// Os perfis de partida, lidos dos atributos acima (a fonte única que o catálogo de acessos também lê).
    /// Serve aos testes e a quem precisar da lista; quem decide depois da primeira partida é o gestor.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> SugestaoPorPerfil { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["Gestor"] = Todas,
        ["Financeiro"] = DoPerfil(PerfilDePartida.Financeiro),
    };

    private static string[] DoPerfil(PerfilDePartida perfil) =>
        typeof(PermissoesDoFinanceiro).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(c => (Codigo: c.GetRawConstantValue() as string, Atributo: c.GetCustomAttribute<PermissaoAttribute>()))
            .Where(x => x.Codigo is not null && x.Atributo is not null && x.Atributo.PerfisDePartida.HasFlag(perfil))
            .Select(x => x.Codigo!)
            .ToArray();
}
