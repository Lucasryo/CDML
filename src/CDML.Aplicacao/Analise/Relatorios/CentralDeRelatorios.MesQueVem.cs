using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v111, "O mês que vem aí": a receita e o caixa dos próximos 30 dias. Mora aqui para usar as MESMAS leituras que já existem (uma
/// regra, um lugar): os horários marcados e o preço são os da Receita prevista da agenda (<see cref="PrevisaoDosHorariosAsync"/>);
/// as contas a receber, a pagar e as recorrentes são as da Previsão de caixa (<see cref="IRelatoriosDoFinanceiro.PrevisaoDeCaixaAsync"/>).
/// A conta do atendimento marcado sai das contas a receber, porque já entrou pelos horários. As regras, sem banco, moram em
/// <see cref="RegrasDoMesQueVem"/>. Só leitura; pede Financeiro.Ver.
/// v122: a leitura dia a dia mora em <see cref="ProjetarAsync"/>, a mesma da Projeção de caixa da gestão; aqui ela é somada.
/// </summary>
public sealed partial class CentralDeRelatorios : IMesQueVemAi
{
    public async Task<MesQueVemAi> DosProximosDiasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        var hoje = Hoje;

        // 1 e 3. Os horários marcados e as contas, dia a dia (leituras em sequência).
        var projetado = await ProjetarAsync(LimiaresDoMesQueVem.Dias, ct).ConfigureAwait(false);
        var horarios = projetado.Horarios;

        // 2. De cada 100 marcados, quantos vieram, semana a semana (até ontem).
        var desde = hoje.AddDays(-7 * LimiaresDoMesQueVem.SemanasDeHistorico);
        var passado = await Dados.ListarAsync(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), desde, hoje.AddDays(-1)).Select(a => new { a.Data, a.Situacao }), ct).ConfigureAwait(false);
        var semanas = Enumerable.Range(0, LimiaresDoMesQueVem.SemanasDeHistorico).Select(n =>
        {
            var daSemana = passado.Where(a => (hoje.DayNumber - 1 - a.Data.DayNumber) / 7 == n).ToList();
            return new SemanaDeComparecimento(daSemana.Count(a => RegraDosAtendimentos.Atendido(a.Situacao)), daSemana.Count(a => RegraDosAtendimentos.Falta(a.Situacao)));
        }).ToList();

        return RegrasDoMesQueVem.Montar(new FatosDoMesQueVem(hoje, horarios.Count, horarios.Count(h => h.Valor is null), horarios.Sum(h => h.Valor ?? 0m),
            projetado.Dias.Sum(d => d.DosHorarios), projetado.Dias.Sum(d => d.DeConvenio), semanas, projetado.Dias.Sum(d => d.ContasAReceber),
            projetado.Dias.Sum(d => d.ContasAPagar), projetado.Caixa.VencidoAReceber, projetado.Caixa.SaldoHoje));
    }

    /// <summary>A leitura dia a dia de hoje até N dias à frente: o caixa de hoje, os horários e, por dia, o que entra e o que sai.</summary>
    private sealed record Projetado(PrevisaoDeCaixa Caixa, IReadOnlyList<PrevisaoDoHorario> Horarios, IReadOnlyList<RegrasDaGestao.Movimentos> Dias);

    /// <summary>
    /// O dia a dia do caixa que vem (v122, extraído do "Mês que vem aí"): os horários marcados de amanhã em diante, com o que falta
    /// receber do particular; as contas a receber e a pagar em aberto e as recorrentes da Previsão de caixa (hoje leva o vencido a
    /// pagar); e, das contas a receber, sai a conta do atendimento marcado, porque já entrou pelos horários.
    /// </summary>
    private async Task<Projetado> ProjetarAsync(int dias, CancellationToken ct)
    {
        var hoje = Hoje;
        var ate = hoje.AddDays(dias);
        var horarios = await PrevisaoDosHorariosAsync(new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, hoje.AddDays(1), ate), ct).ConfigureAwait(false);
        var caixa = await financeiro.PrevisaoDeCaixaAsync(dias, ct).ConfigureAwait(false);
        var chaves = horarios.Where(h => h.Modalidade == ModalidadeParticular).Select(h => ServicoDoBalcao.ChaveDoAtendimento(h.AgendamentoId)).ToList();
        var jaNosHorarios = chaves.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Titulo>()
                .Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem))
                .SelectMany(t => t.Parcelas.Where(x => x.Vencimento >= hoje && x.Vencimento <= ate)).Select(x => new { x.Vencimento, Aberto = x.Valor - x.ValorBaixado }), ct)
                .ConfigureAwait(false))
            .GroupBy(x => x.Vencimento).ToDictionary(g => g.Key, g => g.Sum(x => Math.Max(0m, x.Aberto)));
        var porDia = horarios.ToLookup(h => h.Data);

        var lista = caixa.Dias.Where(p => p.Dia <= ate).Select(p =>
        {
            var doDia = porDia[p.Dia].ToList();
            return new RegrasDaGestao.Movimentos(p.Dia, doDia.Count, doDia.Where(h => h.Modalidade == ModalidadeParticular).Sum(h => h.AReceber),
                Math.Max(0m, p.Entradas - jaNosHorarios.GetValueOrDefault(p.Dia)), p.Saidas,
                doDia.Where(h => h.Modalidade is not (ModalidadeParticular or ModalidadePacote)).Sum(h => h.Valor ?? 0m));
        }).ToList();
        return new Projetado(caixa, horarios, lista);
    }
}
