namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v114 (dono, 05/12/2026): a assistência ou o cartão (convênio sem ANS) conta como particular no total, mas tem a própria linha
/// na segmentação do RDO, na agenda por tipo e na receita prevista, e a própria opção no filtro de pagamento.
/// </summary>
public sealed partial class CentralDeRelatorios
{
    /// <summary>O nome de cada convênio que é tabela de um horário particular, pelos ids pedidos.</summary>
    private Task<Dictionary<Guid, string>> NomesDasAssistenciasAsync(IEnumerable<Guid?> tabelas, CancellationToken ct) =>
        PrevisaoDosHorarios.NomesDasAssistenciasAsync(Dados, tabelas, ct);
}
