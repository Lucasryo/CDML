namespace CDML.Aplicacao.Financeiro;

// ═════════════ Fechar os repasses do mês em lote (docs/decisoes/repasses-em-lote.md) ═════════════

/// <summary>Por que um profissional com repasse no mês não entra no lote. A frase vem pronta em <see cref="RepasseForaDoLote.Frase"/>.</summary>
public enum MotivoDeFicarForaDoLote
{
    /// <summary>O repasse do mês já foi fechado (por quem e quando, na frase).</summary>
    JaFechado = 1,

    /// <summary>Nada a fechar: só atendimentos sem regra, à espera do pagamento, ou ajuste que zera o valor.</summary>
    SemValor = 2,

    /// <summary>O cadastro para pagamento ligado ao profissional foi desativado: reativa-se em Clientes e fornecedores.</summary>
    CadastroDesativado = 3,

    /// <summary>O plano de contas não tem a categoria de repasses: fecha-se um a um, escolhendo a categoria.</summary>
    SemCategoria = 4,

    /// <summary>A conferência antes de fechar (issue #10) achou um bloqueio: repasse maior que o que entrou, atendimento em outro fechamento.</summary>
    Conferencia = 5,
}

/// <summary>Um repasse pronto para entrar no lote, com os mesmos números da lista da competência.</summary>
public sealed record RepasseProntoNoLote(Guid ProfissionalId, string Nome, decimal Valor, decimal DoParticular, decimal DoConvenio, int Atendimentos)
{
    /// <summary>Os avisos da conferência antes de fechar (issue #10): deixam fechar, mas a pessoa lê antes.</summary>
    public IReadOnlyList<string> Avisos { get; init; } = [];
}

/// <summary>Um profissional com repasse no mês que não entra no lote, com o motivo em frase e a saída.</summary>
/// <param name="Valor">O valor calculado agora (ou o fechado, quando já foi fechado).</param>
public sealed record RepasseForaDoLote(Guid ProfissionalId, string Nome, decimal Valor, MotivoDeFicarForaDoLote Motivo, string Frase);

/// <summary>
/// A prévia do lote: quem entra (pronto para fechar) e quem fica de fora, e por quê, ANTES de gravar. Os números são os do
/// resumo da competência (a mesma conta, num lugar só).
/// </summary>
/// <param name="Impedimento">Por que nada fecha agora (o mês ainda não terminou); nulo quando dá.</param>
public sealed record PreviaDoLoteDeRepasse(int Ano, int Mes, string? Impedimento, IReadOnlyList<RepasseProntoNoLote> Prontos, IReadOnlyList<RepasseForaDoLote> DeFora)
{
    /// <summary>Lote do dia (item 18 de financeiro-repasses.md); nulo no lote do mês.</summary>
    public DateOnly? Dia { get; init; }

    public decimal Total => Prontos.Sum(p => p.Valor);
}

/// <summary>
/// O pedido do lote: a lista de profissionais que a pessoa confirmou na prévia, o vencimento das contas a pagar e a chave de
/// idempotência (gerada pela tela ao abrir a prévia): o mesmo pedido repetido não fecha nada duas vezes e devolve o mesmo resultado.
/// </summary>
/// <param name="ValoresDaPrevia">
/// O total que a pessoa viu na prévia, por profissional. O lote recalcula e, se o valor mudou (guia baixada ou estornada depois da
/// prévia), recusa aquele profissional: fecha só o valor confirmado. Profissional sem valor aqui também é recusado (padrão seguro).
/// </param>
public sealed record PedidoDeFechamentoEmLote(int Ano, int Mes, DateOnly? Vencimento, IReadOnlyList<Guid> Profissionais, Guid? ChaveDeIdempotencia = null,
    IReadOnlyDictionary<Guid, decimal>? ValoresDaPrevia = null)
{
    public const string FraseValorMudou = "O valor mudou desde a prévia: abra a prévia de novo.";
}

/// <summary>O que aconteceu com um profissional do lote.</summary>
public enum DesfechoNoLote
{
    /// <summary>Fechado por este lote: as linhas e a conta a pagar foram gravadas (agora, ou no primeiro envio do mesmo pedido).</summary>
    Fechado = 1,

    /// <summary>Já estava fechado por outro ato (outra pessoa, o fechamento individual): este lote não gravou nada dele.</summary>
    JaFechado = 2,

    /// <summary>O serviço recusou o fechamento dele (a frase diz por quê); nada dele foi gravado.</summary>
    Recusado = 3,
}

/// <summary>Um profissional no resultado do lote.</summary>
/// <param name="Valor">O total fechado (Fechado, JaFechado); zero na recusa.</param>
public sealed record RepasseNoLote(Guid ProfissionalId, string Nome, DesfechoNoLote Desfecho, decimal Valor, Guid? FechamentoId, string Frase);

/// <summary>O resultado do lote, profissional a profissional. Cada fechamento entrou inteiro ou não entrou.</summary>
public sealed record ResultadoDoLoteDeRepasse(int Ano, int Mes, IReadOnlyList<RepasseNoLote> Itens)
{
    /// <summary>Lote do dia (item 18 de financeiro-repasses.md); nulo no lote do mês.</summary>
    public DateOnly? Dia { get; init; }

    public int Fechados => Itens.Count(i => i.Desfecho == DesfechoNoLote.Fechado);

    public decimal TotalFechado => Itens.Where(i => i.Desfecho == DesfechoNoLote.Fechado).Sum(i => i.Valor);

    public int Recusados => Itens.Count(i => i.Desfecho == DesfechoNoLote.Recusado);
}
