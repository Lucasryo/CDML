using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Contas;

/// <summary>A conta a pagar que já existe e parece a que está sendo lançada (mesmo fornecedor, valor e vencimento).</summary>
public sealed record ContaParecida(string Descricao, string? Documento, decimal Valor, DateOnly Vencimento, bool Paga);

public sealed partial class ServicoDasContasSimples
{
    // v118 (achado A5): a conta em dobro era aceita sem aviso. Só avisa: duas contas iguais podem ser verdadeiras. Vale a parcela com o
    // mesmo vencimento (o digitado ou o ajustado para dia útil) e valor, ou a conta parcelada com o mesmo total e o mesmo primeiro vencimento. Cancelada não conta.
    public async Task<ContaParecida?> ParecidaAsync(Guid quemId, decimal valor, DateOnly vencimento, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Lancar)) return null;
        var contas = Dados.Ler<Titulo>().Where(t => t.Natureza == NaturezaDoTitulo.Pagar && t.CanceladoEm == null && t.ContraparteId == quemId
            && t.Parcelas.Any(p => (p.VencimentoOriginal == vencimento || p.Vencimento == vencimento) && (p.Valor == valor || (p.Numero == 1 && t.Parcelas.Sum(x => x.Valor) == valor))));
        var q = from t in contas
                from p in t.Parcelas
                where p.VencimentoOriginal == vencimento || p.Vencimento == vencimento
                select new { t.Descricao, t.Documento, p.Valor, p.ValorBaixado, p.Vencimento };
        var achada = await Dados.PrimeiroAsync(q.OrderBy(x => x.ValorBaixado).ThenBy(x => x.Descricao), ct).ConfigureAwait(false);
        return achada is null ? null : new ContaParecida(achada.Descricao, achada.Documento, achada.Valor, achada.Vencimento, achada.ValorBaixado >= achada.Valor);
    }
}
