using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>A parte do resumo da gestão que vem da agenda (v115): lida aqui para usar as MESMAS leituras do RDO e da Receita prevista.</summary>
internal sealed record AgendaDaGestao(ConsultasDeHoje Consultas, Comparecimento Ultimos30Dias, ComparecimentoDoDia? UltimoDia, CustoDasFaltas FaltasDoMes,
    decimal ReceitaPrevistaHoje, int SemPrecoHoje, IReadOnlyList<ProfissionalNoResumo> Profissionais);

/// <summary>
/// v115, o resumo do dia da gestão: a agenda de hoje, o comparecimento dos últimos 30 dias, a receita do mês e o custo das faltas, por
/// clínica e por profissional. Quatro leituras, em sequência e sem consulta por linha: a agenda do período (só id, dia, profissional e
/// situação), a receita prevista do mês (<see cref="PrevisaoDosHorariosAsync"/>, a do relatório), as faltas do mês pela mesma regra de
/// preço e os nomes. O faturado do mês por profissional é o "Faturado" do RDO e do Radar (os atendidos, pelo preço da previsão).
/// </summary>
public sealed partial class CentralDeRelatorios
{
    private static readonly SituacaoDoAgendamento[] SoAsFaltas = [SituacaoDoAgendamento.Faltou];

    internal async Task<AgendaDaGestao> AgendaDaGestaoAsync(CancellationToken ct)
    {
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        var hoje = Hoje;
        var inicioDoMes = new DateOnly(hoje.Year, hoje.Month, 1);
        var de30 = hoje.AddDays(-RegrasDoResumo.DiasDoComparecimento);
        var desde = de30 < inicioDoMes ? de30 : inicioDoMes;

        var horarios = await Dados.ListarAsync(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), desde, hoje)
            .Select(a => new { a.Id, a.Data, a.ProfissionalId, a.Situacao }), ct).ConfigureAwait(false);
        var doMes = new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, inicioDoMes, hoje);
        var previstas = await PrevisaoDosHorariosAsync(doMes, ct).ConfigureAwait(false);
        var faltas = await PrevisaoDosHorariosAsync(doMes, ct, SoAsFaltas).ConfigureAwait(false);
        var situacao = horarios.ToDictionary(h => h.Id, h => h.Situacao);

        var deHoje = horarios.Where(h => h.Data == hoje).ToList();
        var fechados = horarios.Where(h => h.Data >= de30 && h.Data < hoje).ToList();
        var ultimo = fechados.Where(h => RegraDosAtendimentos.Atendido(h.Situacao) || RegraDosAtendimentos.Falta(h.Situacao)).Select(h => (DateOnly?)h.Data).Max();
        var previstasHoje = previstas.Where(x => x.Data == hoje).ToList();
        var atendidosNoMes = previstas.Where(x => situacao.TryGetValue(x.AgendamentoId, out var s) && RegraDosAtendimentos.Atendido(s)).ToList();

        var ids = horarios.Select(h => h.ProfissionalId).Distinct().ToList();
        var nomes = await NomesDosProfissionaisAsync(ids, ct).ConfigureAwait(false);
        var profissionais = ids
            .Select(id => new ProfissionalNoResumo(id, nomes.GetValueOrDefault(id, "Profissional"),
                deHoje.Count(h => h.ProfissionalId == id && h.Situacao != SituacaoDoAgendamento.Cancelado),
                deHoje.Count(h => h.ProfissionalId == id && RegraDosAtendimentos.Atendido(h.Situacao)),
                RegrasDoResumo.ComparecimentoDe(fechados.Where(h => h.ProfissionalId == id).Select(h => h.Situacao)),
                atendidosNoMes.Where(x => x.ProfissionalId == id).Sum(x => x.Valor ?? 0m),
                RegrasDoResumo.Somar(faltas.Where(x => x.ProfissionalId == id).Select(x => (x.Valor, x.Pago)))))
            // Só quem teve movimento: horário hoje, atendimento ou falta no mês, ou nos 30 dias.
            .Where(p => p.MarcadasHoje > 0 || p.ReceitaDoMes > 0m || p.FaltasDoMes.Faltas > 0 || p.Ultimos30Dias.Atendidos + p.Ultimos30Dias.Faltas > 0
                || atendidosNoMes.Any(x => x.ProfissionalId == p.Id))
            .OrderByDescending(p => p.ReceitaDoMes).ThenByDescending(p => p.MarcadasHoje).ThenBy(p => p.Nome, StringComparer.Create(PtBr, true))
            .ToList();

        return new AgendaDaGestao(
            RegrasDoResumo.Consultas(deHoje.Select(h => h.Situacao)),
            RegrasDoResumo.ComparecimentoDe(fechados.Select(h => h.Situacao)),
            ultimo is { } u ? new ComparecimentoDoDia(u, RegrasDoResumo.ComparecimentoDe(fechados.Where(h => h.Data == u).Select(h => h.Situacao))) : null,
            RegrasDoResumo.Somar(faltas.Select(x => (x.Valor, x.Pago))),
            previstasHoje.Sum(x => x.Valor ?? 0m),
            previstasHoje.Count(x => x.Valor is null),
            profissionais);
    }
}
