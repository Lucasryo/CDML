using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v114 (dono, 05/12/2026): a assistência ou o cartão (convênio sem ANS) conta como particular no total, mas tem a própria linha
/// na segmentação do RDO, na agenda por tipo e na receita prevista, e a própria opção no filtro de pagamento.
/// </summary>
public sealed partial class CentralDeRelatorios
{
    /// <summary>O nome de cada convênio que é tabela de um horário particular, pelos ids pedidos.</summary>
    private async Task<Dictionary<Guid, string>> NomesDasAssistenciasAsync(IEnumerable<Guid?> tabelas, CancellationToken ct)
    {
        var ids = tabelas.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return (await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => ids.Contains(c.Id))
            join cp in Dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            select new { cv.Id, cp.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
    }
}
