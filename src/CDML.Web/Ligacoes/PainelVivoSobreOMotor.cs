using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using M = CDML.Aplicacao.Financeiro;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Painel v5 sobre ILeiturasDoPainel (série, períodos, saldos, a receber por origem) e, para "A receber por convênio",
/// IConsultasDoFaturamento (guias baixadas e prazo de pagamento do cadastro). Só tradução: nenhuma conta é feita aqui além de juntar as duas leituras.</summary>
public sealed class PainelVivoSobreOMotor(ILeiturasDoPainel leituras, IConsultasDoFaturamento faturamento) : IPainelVivo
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

    public async Task<AReceberDeConvenios> PorConvenioAsync(CancellationToken ct = default)
    {
        // O valor, o vencido e a contagem de títulos vêm da MESMA leitura da rosca de Contas a receber: os números batem.
        var r = await leituras.AReceberPorOrigemAsync(ct);
        var fatias = r.Fatias.Where(f => f.Origem == M.OrigemDoRecebivel.Convenio && f.Valor > 0).ToList();
        var fora = r.Fatias.Where(f => f.Origem != M.OrigemDoRecebivel.Convenio).ToList();

        // Guias e prazo combinado são do faturamento. Quem não tem acesso a ele vê a tabela sem essas duas colunas.
        var doFaturamento = new Dictionary<Guid, (int Guias, int Combinado)>();
        try
        {
            foreach (var c in (await faturamento.ListarConveniosAsync(true, ct)).Where(c => fatias.Any(f => f.ConvenioId == c.ContraparteId)))
            {
                var baixadas = (await faturamento.TotaisPorSituacaoAsync(new FiltroDeGuias(ConvenioId: c.ConvenioId), ct)).First(t => t.Situacao == SituacaoDaGuia.Baixada);
                doFaturamento[c.ContraparteId] = (baixadas.Quantidade, c.PrazoDePagamentoEmDias);
            }
        }
        catch (UnauthorizedAccessException)
        {
            doFaturamento.Clear();
        }

        return new(fatias.Select(f =>
            {
                (int Guias, int Combinado)? fat = f.ConvenioId is { } id && doFaturamento.TryGetValue(id, out var x) ? x : null;
                return new ConvenioAReceber(f.ConvenioId, f.Nome, f.Quantidade, f.Valor, f.Vencido, f.VencidoDesde, fat?.Guias, fat?.Combinado);
            }).ToList(),
            fora.Sum(f => f.Valor), fora.Sum(f => f.Quantidade));
    }
}
