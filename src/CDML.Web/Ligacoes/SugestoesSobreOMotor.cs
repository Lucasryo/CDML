using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>As sugestões do lançamento sobre <see cref="ILeiturasDoLancamento"/>. Só tradução: a regra (o que vale, o que volta nulo) é do motor.</summary>
public sealed class SugestoesSobreOMotor(ILeiturasDoLancamento leituras, IServicoDeCadastrosFinanceiros cadastros) : ISugestoesDoLancamento
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public async Task<SugestaoDoLancamento?> UltimaContaAsync(Guid contraparteId, bool aPagar, CancellationToken ct = default)
    {
        var u = await leituras.UltimaContaAsync(contraparteId, aPagar ? NaturezaDoTitulo.Pagar : NaturezaDoTitulo.Receber, ct);
        if (u is null) return null;
        var forma = u.FormaDePagamentoId is { } id ? await Traducao.FormaDaTelaAsync(cadastros, id, ct) : null;
        return new(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(u.LancadaEm, Brasilia).DateTime), u.Descricao, u.CategoriaId, u.CentroDeCustoId,
            u.ValorTotal, u.Parcelas, forma, u.ContaFinanceiraId);
    }

    public Task<IReadOnlyList<Guid>> RecentesAsync(bool aPagar, int quantas, CancellationToken ct = default)
        => leituras.ContrapartesRecentesAsync(aPagar ? NaturezaDoTitulo.Pagar : NaturezaDoTitulo.Receber, quantas, ct);
}
