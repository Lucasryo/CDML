namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// Permissões do financeiro e dos cadastros. O nome é o contrato com a frente de acessos: o gestor
/// liga cada uma por usuário numa tela, e <c>IUsuarioAtual.Pode(nome)</c> responde. Duas barreiras:
/// a tela esconde o que a pessoa não pode, e o serviço recusa com frase mesmo assim.
/// </summary>
public static class PermissoesDoFinanceiro
{
    /// <summary>Ver painel, listas, relatórios e detalhes.</summary>
    public const string Ver = "Financeiro.Ver";

    /// <summary>Lançar e alterar contas a receber e a pagar (títulos), anexar comprovantes.</summary>
    public const string Lancar = "Financeiro.Lancar";

    /// <summary>Registrar recebimento (baixa de conta a receber) e emitir recibo.</summary>
    public const string Receber = "Financeiro.Receber";

    /// <summary>Registrar pagamento (baixa de conta a pagar), transferência e tarifa.</summary>
    public const string Pagar = "Financeiro.Pagar";

    /// <summary>Estornar movimento e cancelar título. Pelo contexto da cliente, do gestor.</summary>
    public const string Estornar = "Financeiro.Estornar";

    /// <summary>Aprovar ou recusar pagamento acima da alçada.</summary>
    public const string Aprovar = "Financeiro.Aprovar";

    /// <summary>Operar o próprio caixa: abrir, sangria, suprimento, fechar.</summary>
    public const string OperarCaixa = "Financeiro.OperarCaixa";

    /// <summary>Reabrir caixa fechado (de qualquer operador).</summary>
    public const string ReabrirCaixa = "Financeiro.ReabrirCaixa";

    /// <summary>Fechar o mês.</summary>
    public const string FecharMes = "Financeiro.FecharMes";

    /// <summary>Reabrir mês fechado. Só o gestor.</summary>
    public const string ReabrirMes = "Financeiro.ReabrirMes";

    /// <summary>Importar extrato e conciliar.</summary>
    public const string Conciliar = "Financeiro.Conciliar";

    /// <summary>Configurar o financeiro: alçada, PIX e recibo, recorrências, plano de contas.</summary>
    public const string Configurar = "Financeiro.Configurar";

    /// <summary>Gerar o pacote do contador e exportar planilhas.</summary>
    public const string Exportar = "Financeiro.Exportar";

    /// <summary>Criar e alterar cadastros de contrapartes (paciente, convênio, fornecedor…).</summary>
    public const string EditarCadastros = "Cadastros.Editar";

    public static IReadOnlyList<string> Todas { get; } =
        [Ver, Lancar, Receber, Pagar, Estornar, Aprovar, OperarCaixa, ReabrirCaixa, FecharMes, ReabrirMes, Conciliar, Configurar, Exportar, EditarCadastros];

    /// <summary>Sugestão de partida para os três perfis do contexto da cliente (o gestor muda por usuário).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> SugestaoPorPerfil { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["Gestor"] = Todas,
        ["Financeiro"] = [Ver, Lancar, Receber, Pagar, OperarCaixa, Conciliar, Exportar, EditarCadastros],
        ["Faturamento"] = [Ver, Receber, OperarCaixa, EditarCadastros],
    };
}
