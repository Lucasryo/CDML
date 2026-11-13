using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using D = CDML.Dominio.Cadastros;
using M = CDML.Aplicacao.Financeiro;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Painel v5 sobre ILeiturasDoPainel (série, períodos, saldos) e IConsultasDoFinanceiro (saldo por contraparte). Só tradução.</summary>
public sealed class PainelVivoSobreOMotor(ILeiturasDoPainel leituras, IConsultasDoFinanceiro consultas) : IPainelVivo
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
        return new(s.Total, s.Contas.Select(c => new T.SaldoDeConta(c.ContaId, c.Nome, c.Saldo, c.ConciliadoAte)).ToList());
    }

    public async Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default)
    {
        var todos = await consultas.SaldoPorContraparteAsync(NaturezaDoTitulo.Receber, null, ct);
        var convenios = await consultas.SaldoPorContraparteAsync(NaturezaDoTitulo.Receber, D.TipoDeContraparte.Convenio, ct);
        var pacientes = await consultas.SaldoPorContraparteAsync(NaturezaDoTitulo.Receber, D.TipoDeContraparte.Paciente, ct);
        var fatias = new List<FatiaDaOrigem>();
        if (pacientes.Sum(p => p.Valor) is var vp and > 0) fatias.Add(new("Particular", TipoDaOrigem.Particular, vp, pacientes.Any(p => p.TemVencido && p.Valor > 0), null));
        fatias.AddRange(convenios.Where(c => c.Valor > 0).Select(c => new FatiaDaOrigem(c.Nome, TipoDaOrigem.Convenio, c.Valor, c.TemVencido, c.ContraparteId)));
        fatias = fatias.OrderByDescending(f => f.Valor).ToList();
        // Outras receitas: o que não é de paciente nem de convênio (o total do motor menos as duas leituras acima).
        var outras = todos.Sum(t => t.Valor) - pacientes.Sum(p => p.Valor) - convenios.Sum(c => c.Valor);
        if (outras > 0) fatias.Add(new("Outras receitas", TipoDaOrigem.Outras, outras, false, null));
        return fatias;
    }
}
