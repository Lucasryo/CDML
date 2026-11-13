using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;
using M = CDML.Aplicacao.Financeiro;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Painel v5 sobre ILeiturasDoPainel (série, períodos, saldos, a receber por origem). Só tradução.</summary>
public sealed class PainelVivoSobreOMotor(ILeiturasDoPainel leituras) : IPainelVivo
{
    private static M.PeriodoDoPainel Periodo(AbaDoPainel aba) => aba switch
    {
        AbaDoPainel.Hoje => M.PeriodoDoPainel.Hoje,
        AbaDoPainel.Trinta => M.PeriodoDoPainel.Proximos30Dias,
        _ => M.PeriodoDoPainel.MesAtual
    };

    public async Task<T.PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default)
    {
        var r = await leituras.ResumoDoPeriodoAsync(Periodo(aba), ct);
        var s = r.Serie;
        var grafico = new GraficoDoPeriodo(s.Inicio, s.Fim, s.Hoje,
            s.Dias.Select(d => new DiaDoGrafico(d.Dia, d.Recebido, d.Previsto, d.RecebidoAcumulado, d.PrevistoAcumulado)).ToList(),
            s.TotalRecebido, s.TotalPrevisto, s.RecebidoAteHoje, s.AbaixoDoPrevistoAteHoje);
        return new(aba, r.Inicio, r.Fim, grafico, r.AReceberEmAberto.Valor, r.AReceberEmAberto.Quantidade, r.APagarEmAberto.Valor, r.APagarEmAberto.Quantidade, r.Saidas);
    }

    public async Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default)
    {
        var s = await leituras.SaldosPorContaAsync(ct);
        // O "+ R$" do chip Saldo: entradas − saídas do mês corrente (o chip não muda com a aba).
        var mes = await leituras.ResumoDoPeriodoAsync(M.PeriodoDoPainel.MesAtual, ct);
        return new(s.Total, s.Contas.Select(c => new T.SaldoDeConta(c.ContaId, c.Nome, c.Saldo, c.ConciliadoAte)).ToList(), mes.VariacaoDoSaldo);
    }

    public async Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default)
    {
        // O motor agrupa: particular (todo devedor que não é convênio) e cada convênio, com valor e quantidade de títulos.
        var r = await leituras.AReceberPorOrigemAsync(ct);
        return r.Fatias.Where(f => f.Valor > 0).Select(f => new FatiaDaOrigem(f.Nome,
            f.Origem == M.OrigemDoRecebivel.Convenio ? TipoDaOrigem.Convenio : TipoDaOrigem.Particular,
            f.Valor, f.TemVencido, f.ConvenioId, f.Quantidade)).ToList();
    }
}
