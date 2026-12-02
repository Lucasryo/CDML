using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.Recibos;

/// <summary>
/// Os pagamentos do particular lidos dos recebimentos do balcão: o valor pago é o cobrado menos o desconto; o estornado não
/// entra (o paciente recebeu o dinheiro de volta) e a devolução de parte (v106) sai do que o comprovante vale. Só leitura: nada do financeiro é gravado nem alterado.
/// </summary>
public sealed class LeituraDosPagamentosPeloBalcao(IDadosDoFinanceiro dados) : ILeituraDosPagamentosDoParticular
{
    public async Task<IReadOnlyList<PagamentoDoParticular>> DoPacienteNoAnoAsync(Guid pacienteId, int ano, CancellationToken ct = default)
    {
        var de = new DateOnly(ano, 1, 1);
        var ate = new DateOnly(ano, 12, 31);
        var linhas = await dados.ListarAsync(
            from r in dados.Ler<RecebimentoNoBalcao>().Where(r => r.PacienteId == pacienteId && r.Data >= de && r.Data <= ate && r.EstornadoEm == null)
            join a in dados.Ler<Agendamento>() on r.AgendamentoId equals a.Id
            select new { r.Data, r.Numero, a.ProfissionalId, r.Referente, r.Valor, Desconto = r.Desconto + (dados.Ler<DevolucaoNoBalcao>().Where(d => d.RecebimentoId == r.Id).Sum(d => (decimal?)d.Valor) ?? 0m) },
            ct).ConfigureAwait(false);
        return linhas.Where(l => l.Valor - l.Desconto > 0).OrderBy(l => l.Data).ThenBy(l => l.Numero)
            .Select(l => new PagamentoDoParticular(l.Data, l.ProfissionalId, l.Referente, l.Valor - l.Desconto, RecebimentoNoBalcao.Formatar(l.Data.Year, l.Numero)))
            .ToList();
    }
}
