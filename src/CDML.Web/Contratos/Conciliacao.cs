using CDML.Aplicacao.Portas;

namespace CDML.Web.Contratos;

public enum EstadoDoPar
{
    Conciliado,
    Sugerido,
    SemPar
}

public sealed record LinhaDoExtratoNaTela(Guid Id, DateOnly Data, string Descricao, decimal Valor);

public sealed record LancamentoNaTela(Guid Id, string Descricao, decimal Valor, string Apoio);

/// <summary>Uma linha do extrato e o lançamento do sistema ao lado (ou nenhum). A sugestão e a regra aprendida vêm do motor.</summary>
public sealed record ParDaConciliacao(Guid Id, LinhaDoExtratoNaTela Extrato, LancamentoNaTela? Lancamento, EstadoDoPar Estado, string? Regra,
    IReadOnlyList<ContaAbertaNaTela>? ContasAbertas = null, string? AoDesfazer = null);

/// <summary>Conta em aberto do mesmo valor e data da linha sem par.</summary>
public sealed record ContaAbertaNaTela(Guid ParcelaId, string Nome, DateOnly Vencimento);

public sealed record PainelDaConciliacao(Guid ContaFinanceiraId, string NomeDaConta, int Linhas, int Conciliadas, int Sugeridas, int SemPar,
    decimal SaldoNoExtrato, DateOnly? DataDoSaldo, decimal SaldoPeloSistema, decimal Diferenca, IReadOnlyList<ParDaConciliacao> Pares);

/// <summary>Uma linha da prévia da importação e o que acontece com ela (entra, já importada, recusada com o motivo).</summary>
public sealed record LinhaDaPrevia(int Numero, DateOnly? Data, string Descricao, decimal? Valor, string Destino, string? Motivo);

public sealed record PreviaDaImportacao(Guid Id, string Arquivo, string? Banco, DateOnly? Inicio, DateOnly? Fim, int Novas, int JaImportadas, int Recusadas,
    IReadOnlyList<LinhaDaPrevia> Linhas);

/// <summary>Para o mapeamento de colunas da planilha: os nomes das colunas e as três primeiras linhas.</summary>
public sealed record ColunasDaPlanilha(IReadOnlyList<string> Colunas, IReadOnlyList<IReadOnlyList<string>> Exemplos, MapeamentoDePlanilha? MapeamentoSalvo);

public interface IConciliacao
{
    Task<IReadOnlyList<OpcaoDeCadastro>> ContasAsync(CancellationToken ct = default);
    Task<PainelDaConciliacao?> LerAsync(Guid contaFinanceiraId, CancellationToken ct = default);
    Task<ColunasDaPlanilha> LerColunasAsync(Stream arquivo, string nome, CancellationToken ct = default);
    Task<PreviaDaImportacao> PreverAsync(Guid contaFinanceiraId, Stream arquivo, string nome, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento, CancellationToken ct = default);
    Task<ResultadoDaAcao> ImportarAsync(Guid previaId, CancellationToken ct = default);
    Task<ResultadoDaAcao> ConfirmarAsync(Guid parId, bool aprenderRegra, CancellationToken ct = default);
    /// <summary>Confirma de uma vez todas as sugestões da conta; tudo ou nada.</summary>
    Task<ResultadoDaAcao> ConfirmarSugeridasAsync(Guid contaFinanceiraId, CancellationToken ct = default);
    Task<ResultadoDaAcao> DesfazerAsync(Guid parId, CancellationToken ct = default);
    Task<ResultadoDaAcao> LancarDaLinhaAsync(Guid parId, Guid? categoriaId, string? descricao, CancellationToken ct = default);
    /// <summary>Paga (ou recebe) a conta em aberto com a linha do extrato, sem lançar outra.</summary>
    Task<ResultadoDaAcao> PagarContaComALinhaAsync(Guid parId, Guid parcelaId, CancellationToken ct = default);
    /// <summary>Solta o par e desfaz o que a própria linha lançou, com o motivo.</summary>
    Task<ResultadoDaAcao> DesfazerOLancamentoAsync(Guid parId, string? motivo, CancellationToken ct = default);
}
