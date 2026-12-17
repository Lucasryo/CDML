using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

// ═════════════ Repasse do dia (docs/decisoes/financeiro-repasses.md, item 18) ═════════════

/// <summary>Um profissional na lista do dia: o que falta fechar e o que já foi fechado no dia.</summary>
/// <param name="AFechar">O particular atendido e pago no dia que ainda não entrou em fechamento nenhum (dia ou mês).</param>
/// <param name="Fechado">A soma dos fechamentos vigentes (não estornados) deste dia.</param>
/// <param name="Atendimentos">Linhas que entram agora (o "a fechar").</param>
/// <param name="Fechamentos">Quantos fechamentos vigentes o dia já tem (o segundo leva só o que entrou depois do primeiro).</param>
public sealed record ProfissionalNoDia(Guid ProfissionalId, string Nome, string? Especialidade, decimal AFechar, decimal Fechado, int Atendimentos, int Fechamentos)
{
    public SituacaoDoRepasse Situacao => AFechar > 0 ? SituacaoDoRepasse.AFechar : Fechado > 0 ? SituacaoDoRepasse.Fechado : SituacaoDoRepasse.SemValor;

    /// <summary>Em frase, por que está sem valor (ou o que trava o fechamento); nulo quando não há o que explicar.</summary>
    public string? Motivo { get; init; }

    /// <summary>O motivo que junta os profissionais quando o dia inteiro está sem valor.</summary>
    public MotivoDoParticularDeFora? MotivoPrincipal { get; init; }
}

/// <summary>O dia inteiro: os indicadores e os profissionais com particular atendido e pago no dia.</summary>
/// <param name="Impedimento">Por que o dia ainda não fecha (dia que ainda não chegou); nulo quando dá.</param>
public sealed record ResumoDoDia(DateOnly Dia, decimal AFechar, decimal Fechado, int ProfissionaisAFechar, string? Impedimento, IReadOnlyList<ProfissionalNoDia> Profissionais);

/// <summary>Um fechamento do dia já feito: quem, quando, a conta a pagar e as linhas que levou.</summary>
public sealed record FechamentoDoDia(Guid FechamentoId, DateOnly Dia, decimal Total, DateTimeOffset FechadoEm, string FechadoPor, Guid TituloId, DateOnly? Vencimento, IReadOnlyList<LinhaDaProducao> Producao)
{
    /// <summary>A conta a pagar passou do limite e espera a aprovação de quem pode aprovar.</summary>
    public bool AguardaAprovacao { get; init; }

    public bool Paga { get; init; }

    /// <summary>A descrição da conta a pagar: é por ela que "Ver a conta a pagar" a acha.</summary>
    public string? Conta { get; init; }
}

/// <summary>
/// O repasse de um profissional num dia: o que falta fechar (calculado agora, pelo mesmo motor do mês) e os fechamentos do dia.
/// </summary>
/// <param name="AFechar">Cada linha que entra no próximo fechamento do dia: particular, sessão de pacote e abatimento de estorno.</param>
/// <param name="Total">A soma de <paramref name="AFechar"/>: o valor do próximo fechamento do dia.</param>
/// <param name="DeFora">O particular do dia que fica de fora, por motivo, em frase (sem regra, à espera do pagamento).</param>
/// <param name="Impedimento">Por que não dá para fechar agora (dia que não chegou, nada a fechar); nulo quando dá.</param>
/// <param name="Categorias">Vazio quando o plano de contas já tem a categoria de repasses; senão, as opções.</param>
/// <param name="Fechamentos">Os fechamentos vigentes do dia, do mais recente ao mais antigo.</param>
/// <param name="Estornados">Os fechamentos do dia que foram estornados, com quem, quando e por quê.</param>
public sealed record PreviaDoDia(
    Guid ProfissionalId,
    string Nome,
    string? Especialidade,
    DateOnly Dia,
    string RegraEmFrase,
    IReadOnlyList<LinhaDaProducao> AFechar,
    decimal Total,
    IReadOnlyList<ForaDoRepasse> DeFora,
    string? Impedimento,
    IReadOnlyList<OpcaoDeLista> Categorias,
    IReadOnlyList<FechamentoDoDia> Fechamentos,
    IReadOnlyList<RepasseEstornado> Estornados)
{
    public decimal Fechado => Fechamentos.Sum(f => f.Total);

    public SituacaoDoRepasse Situacao => Total > 0 ? SituacaoDoRepasse.AFechar : Fechamentos.Count > 0 ? SituacaoDoRepasse.Fechado : SituacaoDoRepasse.SemValor;

    /// <summary>v121: as correções do dia ainda a fechar (cada uma também é uma linha de <see cref="AFechar"/>, a do ajuste).</summary>
    public IReadOnlyList<CorrecaoDoDia> Correcoes { get; init; } = [];

    /// <summary>
    /// v121: o dia na MESMA folha do demonstrativo do mês. O que falta fechar é a prévia (<see cref="PreviaDoRepasse.Producao"/>, com
    /// as correções como linhas de ajuste e o motivo); os fechamentos do dia vão como <see cref="PreviaDoRepasse.FechadosNoDia"/>,
    /// com as linhas gravadas e quem fechou. Uma linha está num lado ou no outro, nunca nos dois: a folha não conta duas vezes.
    /// </summary>
    public PreviaDoRepasse ComoDemonstrativo() =>
        new(ProfissionalId, Nome, Especialidade, Dia.Year, Dia.Month, Situacao, RegraEmFrase, [], DeFora, Total, Impedimento, [], null)
        {
            Producao = AFechar,
            FechadosNoDia = Fechamentos,
            Estornados = Estornados,
        };
}

/// <summary>
/// v121: uma correção de valor do dia ("Corrigir valor" na linha). Fica como ajuste com motivo: a linha corrigida não muda, e a
/// correção entra no mesmo fechamento do dia (ou no do mês, se o dia não for fechado), uma vez só.
/// </summary>
/// <param name="ChaveDaLinha">A linha corrigida (a <see cref="LinhaDaProducao.ChaveDeOrigem"/> dela).</param>
/// <param name="ChaveDoAjuste">A linha do ajuste em <see cref="PreviaDoDia.AFechar"/>.</param>
/// <param name="Valor">A diferença: positiva soma, negativa abate.</param>
public sealed record CorrecaoDoDia(Guid AjusteId, string ChaveDaLinha, string ChaveDoAjuste, decimal Valor, string Motivo, string CriadoPor, DateTimeOffset CriadoEm);

/// <summary>
/// v121: "O certo é: R$ ___" numa linha do dia. O serviço calcula a diferença; <paramref name="ValorVisto"/> é o que a tela mostrava
/// (a linha com as correções de antes): se o recálculo der outro, nada é gravado.
/// </summary>
public sealed record PedidoDeCorrecaoDoDia(Guid ProfissionalId, DateOnly Dia, string ChaveDaLinha, decimal? ValorCerto, decimal ValorVisto, string? Motivo);

/// <summary>O pedido de fechamento do dia. A categoria só vai quando o plano de contas não tem a de repasses; quem recebe o sistema resolve sozinho.</summary>
/// <param name="Vencimento">A conta a pagar vence no próprio dia por padrão (ou hoje, se o dia já passou).</param>
public sealed record PedidoDeFechamentoDoDia(Guid ProfissionalId, DateOnly Dia, DateOnly? Vencimento, Guid? CategoriaId = null);

/// <summary>
/// O lote do dia: o mesmo do mês (<see cref="PedidoDeFechamentoEmLote"/>), por dia. A prévia e o resultado são os mesmos tipos
/// do lote do mês, com <see cref="PreviaDoLoteDeRepasse.Dia"/> e <see cref="ResultadoDoLoteDeRepasse.Dia"/> preenchidos.
/// </summary>
public sealed record PedidoDeFechamentoDoDiaEmLote(DateOnly Dia, DateOnly? Vencimento, IReadOnlyList<Guid> Profissionais, Guid? ChaveDeIdempotencia = null,
    IReadOnlyDictionary<Guid, decimal>? ValoresDaPrevia = null);
