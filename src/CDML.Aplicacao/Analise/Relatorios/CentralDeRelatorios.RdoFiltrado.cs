using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v120: o RDO com filtro. O dinheiro segue o atendimento (quem paga, paga um horário de um profissional), e a oferta de um
/// profissional só conta os dias em que há alguém marcado com o profissional, porque o sistema não tem grade por profissional (v91).
/// </summary>
public sealed partial class CentralDeRelatorios
{
    private const string FraseDoDinheiroFiltrado =
        "Com filtro, o recebido, as formas de pagamento, as antecipações e os descontos são só os dos atendimentos do filtro. O que não tem atendimento ligado está na tabela “Fora do filtro”.";

    private const string FraseDaOcupacaoDoProfissional =
        "Ocupação do profissional: o sistema não tem grade por profissional, então os horários ofertados são os da clínica só nos dias em que há alguém marcado com o profissional (sem bloqueio nem feriado). O encaixe não aumenta a oferta; a falta ocupa; o cancelado libera.";

    private static bool TemFiltroDeAgenda(PedidoDeRelatorio p) =>
        p.ProfissionalId is not null || p.TipoDeAtendimentoId is not null || p.Pagamento != PagamentoDoRelatorio.Todos;

    /// <summary>Dos atendimentos com dinheiro ou desconto no período, os que passam no filtro (a mesma regra da agenda).</summary>
    private async Task<HashSet<Guid>> AtendimentosDoFiltroAsync(List<Guid> ligados, PedidoDeRelatorio p, CancellationToken ct) =>
        (await Dados.ListarAsync(FiltrarAgenda(Dados.Ler<Agendamento>().Where(a => ligados.Contains(a.Id)), p).Select(a => a.Id), ct).ConfigureAwait(false)).ToHashSet();

    /// <summary>O dinheiro sem atendimento, à parte: somado ao de cada profissional, dá o da clínica.</summary>
    private static TabelaDoRelatorio ForaDoFiltro(List<EntradaOuSaida> semAtendimento, DateOnly dia, DateOnly desde)
    {
        object?[] DoItem(string rotulo, Func<IEnumerable<EntradaOuSaida>, decimal> valor) =>
            Linha(rotulo, valor(semAtendimento.Where(l => l.Data == dia)), valor(semAtendimento.Where(l => l.Data >= desde && l.Data <= dia)));
        static decimal Entrou(IEnumerable<EntradaOuSaida> ls) => LeituraDasEntradasESaidas.Totais(ls.Select(l => l.Lancamento)).Entrou;

        return new TabelaDoRelatorio("Fora do filtro (sem profissional)",
            Colunas(("Item", TipoDaColuna.Texto), ("Dia", TipoDaColuna.Dinheiro), ("Acumulado", TipoDaColuna.Dinheiro)),
        [
            DoItem("Venda de pacote", ls => Entrou(ls.Where(l => !l.ForaDoBalcao))),
            DoItem("Outras entradas (sem atendimento)", ls => Entrou(ls.Where(l => l.ForaDoBalcao))),
            DoItem("Saídas do balcão (saiu)", ls => LeituraDasEntradasESaidas.Totais(ls.Select(l => l.Lancamento)).Saiu),
        ]);
    }

    /// <summary>
    /// Os horários ofertados e os bloqueados (por bloqueio ou feriado) por profissional e dia, pelo horário da clínica (v91). Sem
    /// filtro, todo profissional ativo em todo dia. Com um profissional, só os dias em que há alguém marcado com o profissional (v120):
    /// o resto do mês não vira horário vago que ninguém sabe se existe.
    /// </summary>
    private async Task<(Dictionary<(Guid Profissional, DateOnly Dia), int> Ofertados, Dictionary<(Guid Profissional, DateOnly Dia), int> Bloqueados)> OfertaDaGradeAsync(
        DateOnly de, DateOnly ate, Guid? profissional, CancellationToken ct)
    {
        var ids = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => profissional == null ? p.Ativo : p.Id == profissional).Select(p => p.Id), ct)
            .ConfigureAwait(false);
        var diasMarcados = profissional is null
            ? null
            : (await Dados.ListarAsync(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), de, ate)
                .Where(a => a.ProfissionalId == profissional && a.Situacao != SituacaoDoAgendamento.Cancelado).Select(a => a.Data), ct).ConfigureAwait(false)).ToHashSet();
        var agendas = (await GradeDaClinica.DosProfissionaisAsync(Dados, ids, ct).ConfigureAwait(false)).Values.ToList();
        var bloqueios = await Dados.ListarAsync(Dados.Ler<BloqueioDaAgenda>().Where(b => b.Ativo && b.De <= ate && b.Ate >= de), ct).ConfigureAwait(false);
        var feriados = calendario is null
            ? []
            : Enumerable.Range(de.Year, ate.Year - de.Year + 1).SelectMany(calendario.FeriadosDoAno).Select(f => f.Data).ToHashSet();
        var oferta = new Dictionary<(Guid, DateOnly), int>();
        var bloqueados = new Dictionary<(Guid, DateOnly), int>();
        foreach (var d in Dias(de, ate))
        {
            foreach (var ag in agendas)
            {
                var grade = ag.Horarios(d);
                var livres = feriados.Contains(d) ? 0 : grade.Count(h => !bloqueios.Any(b => b.Cobre(ag.Id, d, h.Inicio, h.Fim)));
                if (livres > 0 && diasMarcados?.Contains(d) != false) oferta[(ag.Id, d)] = livres;
                if (grade.Count - livres > 0) bloqueados[(ag.Id, d)] = grade.Count - livres;
            }
        }

        return (oferta, bloqueados);
    }
}
