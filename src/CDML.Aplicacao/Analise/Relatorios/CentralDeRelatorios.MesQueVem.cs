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
/// </summary>
public sealed partial class CentralDeRelatorios : IMesQueVemAi
{
    public async Task<MesQueVemAi> DosProximosDiasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        var hoje = Hoje;
        var de = hoje.AddDays(1);
        var ate = hoje.AddDays(LimiaresDoMesQueVem.Dias);

        // 1. Os horários já marcados, com o preço (leituras em sequência).
        var horarios = await PrevisaoDosHorariosAsync(new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, de, ate), ct).ConfigureAwait(false);
        var particulares = horarios.Where(h => h.Modalidade == ModalidadeParticular).ToList();
        var convenio = horarios.Where(h => h.Modalidade is not (ModalidadeParticular or ModalidadePacote)).Sum(h => h.Valor ?? 0m);

        // 2. De cada 100 marcados, quantos vieram, semana a semana (até ontem).
        var desde = hoje.AddDays(-7 * LimiaresDoMesQueVem.SemanasDeHistorico);
        var passado = await Dados.ListarAsync(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), desde, hoje.AddDays(-1)).Select(a => new { a.Data, a.Situacao }), ct).ConfigureAwait(false);
        var semanas = Enumerable.Range(0, LimiaresDoMesQueVem.SemanasDeHistorico).Select(n =>
        {
            var daSemana = passado.Where(a => (hoje.DayNumber - 1 - a.Data.DayNumber) / 7 == n).ToList();
            return new SemanaDeComparecimento(daSemana.Count(a => RegraDosAtendimentos.Atendido(a.Situacao)), daSemana.Count(a => RegraDosAtendimentos.Falta(a.Situacao)));
        }).ToList();

        // 3. As contas a receber e a pagar em aberto e as recorrentes: as mesmas da Previsão de caixa.
        var caixa = await financeiro.PrevisaoDeCaixaAsync(LimiaresDoMesQueVem.Dias, ct).ConfigureAwait(false);
        var doPeriodo = caixa.Dias.Where(p => p.Dia <= ate).ToList();
        var chaves = particulares.Select(h => ServicoDoBalcao.ChaveDoAtendimento(h.AgendamentoId)).ToList();
        var jaNosHorarios = chaves.Count == 0 ? 0m : (await Dados.ListarAsync(Dados.Ler<Titulo>()
            .Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem))
            .Select(t => new { Aberto = t.Parcelas.Where(x => x.Vencimento >= hoje && x.Vencimento <= ate).Sum(x => x.Valor - x.ValorBaixado) }), ct).ConfigureAwait(false))
            .Sum(t => Math.Max(0m, t.Aberto));

        return RegrasDoMesQueVem.Montar(new FatosDoMesQueVem(hoje, horarios.Count, horarios.Count(h => h.Valor is null), horarios.Sum(h => h.Valor ?? 0m),
            particulares.Sum(h => h.AReceber), convenio, semanas, Math.Max(0m, doPeriodo.Sum(p => p.Entradas) - jaNosHorarios), doPeriodo.Sum(p => p.Saidas),
            caixa.VencidoAReceber, caixa.SaldoHoje));
    }
}
