using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// O que a última conta da mesma contraparte diz, para o lançamento novo vir preenchido (a pessoa confere e muda só a
/// exceção). Só entra o que ainda vale: categoria, centro, forma e conta desativados voltam nulos, nunca um palpite.
/// </summary>
/// <param name="Descricao">A descrição da última conta.</param>
/// <param name="ValorTotal">O total da última conta (a soma das parcelas).</param>
/// <param name="Parcelas">Em quantas parcelas ela foi lançada.</param>
/// <param name="FormaDePagamentoId">A forma da última baixa viva (pagamento ou recebimento) com esta contraparte.</param>
/// <param name="ContaFinanceiraId">A conta da última baixa viva com esta contraparte.</param>
public sealed record UltimaContaDaContraparte(
    Guid ContraparteId,
    DateTimeOffset LancadaEm,
    string Descricao,
    Guid? CategoriaId,
    Guid? CentroDeCustoId,
    decimal ValorTotal,
    int Parcelas,
    Guid? FormaDePagamentoId,
    Guid? ContaFinanceiraId);

/// <summary>Leituras que deixam o formulário de lançamento (Contas a pagar e a receber) preenchido com o que o sistema já sabe.</summary>
public interface ILeiturasDoLancamento
{
    /// <summary>A última conta (não cancelada) da contraparte nesta natureza; nula sem histórico.</summary>
    Task<UltimaContaDaContraparte?> UltimaContaAsync(Guid contraparteId, NaturezaDoTitulo natureza, CancellationToken ct = default);

    /// <summary>As contrapartes das últimas contas lançadas nesta natureza, da mais recente para a mais antiga, sem repetir.</summary>
    Task<IReadOnlyList<Guid>> ContrapartesRecentesAsync(NaturezaDoTitulo natureza, int quantas, CancellationToken ct = default);
}
