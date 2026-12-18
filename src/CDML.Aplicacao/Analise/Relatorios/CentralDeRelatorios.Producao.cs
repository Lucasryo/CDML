using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Gestao;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v122, Gestão › Produção e agenda. Nenhuma conta nova (regra 13 do CLAUDE.md): a produção é a do relatório de Produção
/// (<see cref="ProducaoPorProfissionalAsync"/>, a mesma leitura das duas telas), o repasse é o da tela de Repasses
/// (<see cref="IServicoDeRepasses"/>), a ocupação, as faltas e os cancelamentos são os do RDO (oferta da grade e as mesmas
/// definições) e o ranking é a receita prevista dos realizados (<see cref="PrevisaoDosHorariosAsync"/>) com o ticket do RDO.
/// Só leitura. Pede Gestão › ver a produção e, nas leituras de origem, Financeiro.Ver.
/// </summary>
public sealed partial class CentralDeRelatorios : IProducaoEAgenda
{
    private static readonly SituacaoDoAgendamento[] SoOsRealizados = [SituacaoDoAgendamento.Atendido];

    /// <summary>Uma linha da produção: atendidos (consultas e retornos; exames e procedimentos), o produzido e o recebido.</summary>
    private sealed record LinhaDaProducao(Guid ProfissionalId, string Nome, int Consultas, int Exames, int SemConta, decimal Produzido, decimal Recebido);

    public async Task<IReadOnlyList<OpcaoDoRelatorio>> ProfissionaisAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerProducao);
        return (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).Select(p => new OpcaoDoRelatorio(p.Id, p.Nome)).ToList();
    }

    async Task<ProducaoDaGestao> IProducaoEAgenda.ProducaoAsync(FiltroDaGestao filtro, CancellationToken ct)
    {
        var p = PedidoDaGestao(filtro, TipoDeRelatorio.Producao);
        var (linhas, _) = await ProducaoPorProfissionalAsync(p, veDinheiro: true, ct).ConfigureAwait(false);

        // O repasse do período, pela tela de Repasses: o mês (o fechado no dia mais o que falta fechar) ou o dia. "Este mês"
        // (do dia 1º até hoje) é a competência inteira, o mesmo número de Repasses › Mês, prévia até o fechamento.
        var hoje = Hoje;
        var tipo = RegrasDaGestao.Repasse(p.Inicio, p.Fim, hoje);
        string? apoio = tipo == RepasseDoPeriodo.Mes && RegrasDaGestao.RepasseEmPrevia(p.Inicio, hoje) ? RegrasDaGestao.FrasePreviaDoRepasse : null;
        Dictionary<Guid, decimal>? repasse = null;
        string? semRepasse = tipo == RepasseDoPeriodo.SemNumero ? RegrasDaGestao.FraseSemRepasse : null;
        if (semRepasse is null && repasses is null) semRepasse = "O repasse não está disponível nesta instalação.";
        else if (semRepasse is null && tipo == RepasseDoPeriodo.Mes)
        {
            var resumo = await repasses!.ResumirAsync(p.Inicio.Year, p.Inicio.Month, ct).ConfigureAwait(false);
            repasse = resumo.Profissionais.GroupBy(x => x.ProfissionalId).ToDictionary(g => g.Key, g => g.Sum(x => x.Valor + x.FechadoNoDia));
        }
        else if (semRepasse is null)
        {
            var resumo = await repasses!.ResumirDiaAsync(p.Inicio, ct).ConfigureAwait(false);
            repasse = resumo.Profissionais.GroupBy(x => x.ProfissionalId).ToDictionary(g => g.Key, g => g.Sum(x => x.AFechar + x.Fechado));
        }

        var lista = linhas.Select(l => new ProducaoDoProfissional(l.ProfissionalId, l.Nome, l.Consultas, l.Exames, l.SemConta, l.Produzido, l.Recebido,
            repasse is null ? null : repasse.GetValueOrDefault(l.ProfissionalId))).ToList();
        // Quem tem repasse no período e nenhum atendimento nem recebido também aparece (o repasse é dinheiro que sai).
        if (repasse is not null)
        {
            var novos = repasse.Keys.Where(id => id != Guid.Empty && lista.All(l => l.ProfissionalId != id) && (p.ProfissionalId is null || id == p.ProfissionalId) && repasse[id] != 0).ToList();
            var nomes = novos.Count == 0 ? [] : await NomesDosProfissionaisAsync(novos, ct).ConfigureAwait(false);
            lista.AddRange(novos.Select(id => new ProducaoDoProfissional(id, nomes.GetValueOrDefault(id, "Profissional"), 0, 0, 0, 0m, 0m, repasse[id])));
        }

        return new ProducaoDaGestao(p.Inicio, p.Fim, lista, semRepasse, repasse is null ? null : apoio);
    }

    async Task<OcupacaoDaGestao> IProducaoEAgenda.AgendaAsync(FiltroDaGestao filtro, CancellationToken ct)
    {
        var p = PedidoDaGestao(filtro, TipoDeRelatorio.Rdo);
        // A mesma leitura do RDO: o período da agenda pelo filtro dele e a oferta da grade.
        var agenda = await Dados.ListarAsync(FiltrarAgenda(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), p.Inicio, p.Fim), p)
            .Select(a => new { a.ProfissionalId, a.Data, a.Situacao }), ct).ConfigureAwait(false);
        var (oferta, _) = await OfertaDaGradeAsync(p.Inicio, p.Fim, p.ProfissionalId, ct).ConfigureAwait(false);

        OcupacaoDaAgenda Contar(string nome, Func<Guid, DateOnly, bool> no)
        {
            var marcados = agenda.Where(a => no(a.ProfissionalId, a.Data)).ToList();
            var naoCancelados = marcados.Where(a => a.Situacao != SituacaoDoAgendamento.Cancelado).ToList();
            return new OcupacaoDaAgenda(nome, oferta.Where(k => no(k.Key.Profissional, k.Key.Dia)).Sum(k => k.Value), naoCancelados.Count,
                naoCancelados.Count(a => RegraDosAtendimentos.Atendido(a.Situacao)), naoCancelados.Count(a => RegraDosAtendimentos.Falta(a.Situacao)),
                marcados.Count - naoCancelados.Count);
        }

        var ids = agenda.Select(a => a.ProfissionalId).Concat(oferta.Keys.Select(k => k.Profissional)).Distinct().ToList();
        var nomes = await NomesDosProfissionaisAsync(ids, ct).ConfigureAwait(false);
        var porProfissional = ids.Select(id => Contar(nomes.GetValueOrDefault(id, "Profissional"), (pr, _) => pr == id))
            .Where(o => o.Ofertados + o.Agendados + o.Cancelados > 0)
            .OrderByDescending(o => o.Agendados).ThenBy(o => o.Nome, StringComparer.Create(PtBr, true)).ToList();
        var porDia = RegrasDaGestao.DiasDaSemana.Select(d => Contar(d.Nome, (_, dia) => dia.DayOfWeek == d.Dia))
            .Where(o => o.Ofertados + o.Agendados + o.Cancelados > 0).ToList();
        return new OcupacaoDaGestao(p.Inicio, p.Fim, porProfissional, porDia, Contar("Total", (_, _) => true));
    }

    public async Task<RankingDaGestao> RankingAsync(FiltroDaGestao filtro, CancellationToken ct = default)
    {
        var p = PedidoDaGestao(filtro, TipoDeRelatorio.ReceitaPrevista);
        // Os realizados do RDO (a agenda pelo filtro dele) com a previsão de cada um: o nome do atendimento e o valor são os do RDO.
        var realizados = await Dados.ListarAsync(FiltrarAgenda(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), p.Inicio, p.Fim), p)
            .Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => new { a.Id, a.Tipo }), ct).ConfigureAwait(false);
        var previsoes = (await PrevisaoDosHorariosAsync(p, ct, SoOsRealizados).ConfigureAwait(false)).ToDictionary(x => x.AgendamentoId);
        var itens = realizados.Select(a => previsoes.TryGetValue(a.Id, out var pr)
                ? (Nome: pr.Atendimento, pr.Valor, Pacote: pr.Modalidade == ModalidadePacote)
                : (Nome: Agendamento.Rotulo(a.Tipo), Valor: (decimal?)null, Pacote: false))
            .GroupBy(h => h.Nome).Select(g => new ItemDoRanking(g.Key, g.Count(), g.Sum(h => h.Valor ?? 0m),
                RegrasDaGestao.Ticket(g.Select(h => (h.Valor, h.Pacote))), g.Count(h => h.Valor is null)));
        return new RankingDaGestao(p.Inicio, p.Fim, RegrasDaGestao.Ordenar(itens));
    }

    /// <summary>A porta da gestão: a permissão dela, o Financeiro.Ver das leituras de origem e o período conferido.</summary>
    private PedidoDeRelatorio PedidoDaGestao(FiltroDaGestao filtro, TipoDeRelatorio tipo)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDaGestao.VerProducao);
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        RegrasDaGestao.ConferirPeriodo(filtro.Inicio, filtro.Fim);
        return new PedidoDeRelatorio(tipo, filtro.Inicio, filtro.Fim, filtro.ProfissionalId);
    }

    /// <summary>
    /// A produção por profissional, a leitura do relatório de Produção e da Gestão (v122, extraída de <c>ProducaoAsync</c>): os
    /// atendidos do período, o produzido (a conta do particular ou o valor da guia) e o recebido (o balcão pela regra dos
    /// Indicadores; o convênio pelo retorno da guia). Exames e procedimentos contam juntos (v122: a sessão entrava em nenhum).
    /// </summary>
    private async Task<(List<LinhaDaProducao> Linhas, int Atendidos)> ProducaoPorProfissionalAsync(PedidoDeRelatorio p, bool veDinheiro, CancellationToken ct)
    {
        var agenda = (await AgendaAsync(p, ct).ConfigureAwait(false)).Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).ToList();
        var nomes = await NomesDosProfissionaisAsync(agenda.Select(a => a.ProfissionalId), ct).ConfigureAwait(false);

        // Produzido: a conta lançada do atendimento particular (o título que o balcão cria) e o valor da guia do convênio.
        var chaves = agenda.Where(a => a.ConvenioId is null).ToDictionary(a => ServicoDoBalcao.ChaveDoAtendimento(a.Id), a => a.Id);
        var chavesLista = chaves.Keys.ToList();
        var contas = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chavesLista.Contains(t.ChaveDeOrigem))
                .Select(t => new { Chave = t.ChaveDeOrigem!, Valor = t.Parcelas.Sum(x => x.Valor) }), ct).ConfigureAwait(false))
            .GroupBy(t => chaves[t.Chave]).ToDictionary(g => g.Key, g => g.Sum(t => t.Valor));
        var guiasIds = agenda.Where(a => a.GuiaId is not null).Select(a => a.GuiaId!.Value).ToList();
        var guias = (await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => guiasIds.Contains(g.Id) && g.Situacao != SituacaoDaGuia.Cancelada), ct).ConfigureAwait(false))
            .ToDictionary(g => g.Id, g => g.Valor);
        decimal? Produzido(LinhaDaAgenda a) => a.ConvenioId is null
            ? contas.TryGetValue(a.Id, out var v) ? v : null
            : a.GuiaId is { } gid && guias.TryGetValue(gid, out var gv) ? gv : null;

        // Recebido no período, pela mesma conta dos Indicadores: o balcão pela data do recebimento (estorno fora, desconto
        // descontado), por profissional do atendimento; e o convênio pelo retorno registrado da guia no período.
        var recebidoParticular = new Dictionary<Guid, decimal>();
        if (p.Pagamento is PagamentoDoRelatorio.Todos or PagamentoDoRelatorio.Particular && veDinheiro)
        {
            var ind = await IndicadoresDoParticularSemBarreiraAsync(p, ct).ConfigureAwait(false);
            foreach (var x in ind)
            {
                recebidoParticular[x.Key] = x.Value;
            }
        }

        var recebidoConvenio = new Dictionary<Guid, decimal>();
        if (p.Pagamento is PagamentoDoRelatorio.Todos or PagamentoDoRelatorio.Convenio && veDinheiro)
        {
            var pagas = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.Situacao != SituacaoDaGuia.Cancelada && g.RetornoEm != null && g.RetornoEm >= p.Inicio && g.RetornoEm <= p.Fim
                    && g.ValorPago != null && g.ProfissionalId != null && (p.ProfissionalId == null || g.ProfissionalId == p.ProfissionalId))
                .Select(g => new { g.ProfissionalId, g.ValorPago }), ct).ConfigureAwait(false);
            foreach (var g in pagas.GroupBy(g => g.ProfissionalId!.Value))
            {
                recebidoConvenio[g.Key] = g.Sum(x => x.ValorPago!.Value);
            }
        }

        var ids = agenda.Select(a => a.ProfissionalId).Concat(recebidoParticular.Keys).Concat(recebidoConvenio.Keys).Distinct().ToList();
        // v122: os nomes que faltam numa leitura só (antes, uma por profissional, dentro do laço).
        var faltam = ids.Where(i => !nomes.ContainsKey(i)).ToList();
        if (faltam.Count > 0)
        {
            foreach (var (id, nome) in await NomesDosProfissionaisAsync(faltam, ct).ConfigureAwait(false)) nomes[id] = nome;
        }

        var linhas = ids.Select(id =>
        {
            var doProf = agenda.Where(a => a.ProfissionalId == id).ToList();
            var consultas = doProf.Count(a => a.Tipo is TipoDeAgendamento.Consulta or TipoDeAgendamento.Retorno);
            var exames = doProf.Count(a => a.Tipo is TipoDeAgendamento.Exame or TipoDeAgendamento.Sessao);
            var semConta = doProf.Count(a => Produzido(a) is null);
            var produzido = doProf.Sum(a => Produzido(a) ?? 0m);
            var recebido = recebidoParticular.GetValueOrDefault(id) + recebidoConvenio.GetValueOrDefault(id);
            return new LinhaDaProducao(id, nomes.GetValueOrDefault(id, "Profissional"), consultas, exames, semConta, produzido, recebido);
        }).OrderByDescending(x => x.Consultas + x.Exames).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList();

        return (linhas, agenda.Count);
    }
}
