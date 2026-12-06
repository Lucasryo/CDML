using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>Como um horário marcado entra na receita prevista: o valor (nulo = sem preço), o já pago e se é sessão de pacote.</summary>
/// <param name="Modalidade">"Particular", "Pacote" ou o nome do convênio.</param>
/// <param name="Atendimento">v95: o tipo de atendimento do horário ("Consulta de cardiologia", "USG mama"); sem tipo, o rótulo da natureza.</param>
public sealed record PrevisaoDoHorario(Guid AgendamentoId, DateOnly Data, Guid ProfissionalId, string Atendimento, string Modalidade, decimal? Valor, decimal Pago)
{
    /// <summary>v114: o nome da assistência ou do cartão, no particular pela tabela de um convênio sem ANS; nulo nos outros.</summary>
    public string? Assistencia { get; init; }

    public decimal AReceber => Math.Max(0m, (Valor ?? 0m) - Pago);
}

/// <summary>
/// 7. Receita prevista da agenda (dono, 25/11/2026; leitura do Chefe): os horários marcados no período (não cancelados nem faltas)
/// × o preço. A regra, num lugar só (<see cref="PrevisaoDosHorariosAsync"/>):
/// <list type="bullet">
/// <item>Particular coberto por pacote: a sessão vale o preço do pacote ÷ sessões e conta como já paga (a venda é do pacote).</item>
/// <item>Particular com a conta do atendimento (lançada na marcação): o valor e o já pago são os dela (pago ao marcar, desconto).</item>
/// <item>Particular sem conta: o preço da tabela do particular, o mais específico (<see cref="ContaDoAgendamento.PrecoDoAgendamentoAsync"/>).</item>
/// <item>Convênio: o valor da guia, se já existe; senão o preço do convênio vigente no dia para o procedimento (o do agendamento ou o
/// da consulta da agenda do profissional, o mesmo que a guia usaria).</item>
/// </list>
/// Sem preço: o horário conta, mas o valor fica de fora, com aviso (nunca um número inventado).
/// </summary>
public sealed partial class CentralDeRelatorios
{
    private static readonly SituacaoDoAgendamento[] SituacoesPrevistas =
        [SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.EmAtendimento, SituacaoDoAgendamento.Atendido];

    private async Task<Montado> ReceitaPrevistaAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var horarios = await PrevisaoDosHorariosAsync(p, ct).ConfigureAwait(false);
        var nomes = await NomesDosProfissionaisAsync(horarios.Select(h => h.ProfissionalId), ct).ConfigureAwait(false);
        var semPreco = horarios.Count(h => h.Valor is null);
        var previsto = horarios.Sum(h => h.Valor ?? 0m);
        var pago = horarios.Sum(h => h.Pago);
        var numeros = new List<NumeroDoRelatorio>
        {
            new("Receita prevista", previsto, TipoDaColuna.Dinheiro, $"{Plural(horarios.Count, "horário marcado", "horários marcados")}" + (semPreco > 0 ? $"; {semPreco} sem preço" : string.Empty)),
            new("Já pago", pago, TipoDaColuna.Dinheiro, "pago ao marcar e sessões de pacote"),
            new("A receber", previsto - pago, TipoDaColuna.Dinheiro, "no balcão e dos convênios"),
            new("Do particular", horarios.Where(h => h.Modalidade is ModalidadeParticular or ModalidadePacote).Sum(h => h.Valor ?? 0m), TipoDaColuna.Dinheiro, "com os pacotes"),
        };

        var colunas = new[] { ("Horários", TipoDaColuna.Inteiro), ("Previsto", TipoDaColuna.Dinheiro), ("Já pago", TipoDaColuna.Dinheiro), ("A receber", TipoDaColuna.Dinheiro),
            ("Sem preço", TipoDaColuna.Inteiro) };
        List<IReadOnlyList<object?>> Agrupar(Func<PrevisaoDoHorario, string> chave) => horarios.GroupBy(chave)
            .Select(g => (Nome: g.Key, Previsto: g.Sum(h => h.Valor ?? 0m), Itens: g.ToList()))
            .OrderByDescending(x => x.Previsto).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true))
            .Select(x => (IReadOnlyList<object?>)Linha(x.Nome, x.Itens.Count, x.Previsto, x.Itens.Sum(h => h.Pago), x.Itens.Sum(h => h.AReceber), x.Itens.Count(h => h.Valor is null)))
            .ToList();
        var total = Linha("Total", horarios.Count, previsto, pago, previsto - pago, semPreco);
        const string Vazio = "Nenhum horário marcado no período.";
        var tabelas = new List<TabelaDoRelatorio>
        {
            new("Por profissional", Colunas([("Profissional", TipoDaColuna.Texto), .. colunas]), Agrupar(h => nomes.GetValueOrDefault(h.ProfissionalId, "Profissional")), total, Vazio),
            new("Por tipo de atendimento", Colunas([("Tipo de atendimento", TipoDaColuna.Texto), .. colunas]), Agrupar(h => h.Atendimento), total, Vazio),
            new("Por quem paga", Colunas([("Quem paga", TipoDaColuna.Texto), .. colunas]), Agrupar(h => h.Modalidade == ModalidadeParticular ? h.Assistencia ?? h.Modalidade : h.Modalidade), total, Vazio),
        };

        var dias = Dias(p.Inicio, p.Fim);
        var grafico = dias.Count is > 1 and <= 31
            ? new GraficoDoRelatorio("Já pago e a receber por dia; os números por profissional estão na tabela.", dias.Select(d => d.Day.ToString(PtBr)).ToList(), ["Já pago", "A receber"],
                dias.Select(d => (IReadOnlyList<decimal?>)[horarios.Where(h => h.Data == d).Sum(h => h.Pago), horarios.Where(h => h.Data == d).Sum(h => h.AReceber)]).ToList())
            : null;

        var avisos = new List<string>();
        if (semPreco > 0)
        {
            avisos.Add($"{Plural(semPreco, "horário sem preço", "horários sem preço")} na tabela do particular ou do convênio: entram na contagem de horários, mas não no valor. Cadastre o preço para entrarem no valor.");
        }

        if (horarios.Any(h => h.Modalidade == ModalidadePacote))
        {
            avisos.Add("Sessão de pacote: vale o preço do pacote dividido pelas sessões e conta como já paga (o dinheiro entra na venda do pacote).");
        }

        if (horarios.Any(h => h.Modalidade is not (ModalidadeParticular or ModalidadePacote)))
        {
            avisos.Add("Convênio: o valor da tabela do convênio (ou da guia já criada); glosa e atraso do pagamento não estão previstos.");
        }

        return new Montado(numeros, tabelas, avisos, grafico);
    }

    public const string ModalidadeParticular = "Particular";
    public const string ModalidadePacote = "Pacote";

    /// <summary>A previsão de cada horário marcado no período, com os filtros do pedido (profissional, procedimento, pagamento).</summary>
    /// <param name="situacoes">
    /// v115: as situações lidas; sem elas, as da receita prevista (<see cref="SituacoesPrevistas"/>). O resumo da gestão pede só as
    /// faltas, numa leitura à parte, para o preço da falta ser o mesmo de quando o horário estava marcado sem mudar a receita prevista.
    /// </param>
    internal async Task<IReadOnlyList<PrevisaoDoHorario>> PrevisaoDosHorariosAsync(PedidoDeRelatorio p, CancellationToken ct, IReadOnlyCollection<SituacaoDoAgendamento>? situacoes = null)
    {
        var lidas = (situacoes ?? SituacoesPrevistas).ToArray();
        var q = RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), p.Inicio, p.Fim).Where(a => lidas.Contains(a.Situacao));
        if (p.ProfissionalId is { } prof) q = q.Where(a => a.ProfissionalId == prof);
        if (p.TipoDeAtendimentoId is { } tipo) q = q.Where(a => a.TipoDeAtendimentoId == tipo);
        q = p.Pagamento switch
        {
            PagamentoDoRelatorio.Particular => RegraDosAtendimentos.SoParticular(q),
            PagamentoDoRelatorio.Convenio => RegraDosAtendimentos.SoConvenio(q),
            PagamentoDoRelatorio.Assistencia => RegraDosAtendimentos.SoAssistencia(q),
            _ => q,
        };
        var agenda = await Dados.ListarAsync(q.OrderBy(a => a.Data).ThenBy(a => a.Inicio), ct).ConfigureAwait(false);
        if (agenda.Count == 0) return [];

        // O que se lê uma vez (leituras em sequência, nunca em paralelo no mesmo contexto).
        var tiposIds = agenda.Where(a => a.TipoDeAtendimentoId != null).Select(a => a.TipoDeAtendimentoId!.Value).Distinct().ToList();
        var tiposDeAtendimento = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => tiposIds.Contains(t.Id)).Select(t => new { t.Id, t.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nome);
        var particulares = agenda.Where(a => a.ConvenioId is null).ToList();
        var assistencias = await NomesDasAssistenciasAsync(particulares.Select(a => a.TabelaDoConvenioId), ct).ConfigureAwait(false);
        string? NomeDaTabela(Agendamento a) => a.TabelaDoConvenioId is { } t ? assistencias.GetValueOrDefault(t, "Assistência") : null;
        var cobertura = (await PacoteQueCobre.DosAtendimentosAsync(Dados, particulares, Hoje, ct).ConfigureAwait(false)).ToDictionary(x => x.Key, x => x.Value); // sem particular, vem vazio
        // O atendimento já realizado só é sessão de pacote se a sessão foi usada nele (o pacote vendido depois não cobre o que já foi
        // atendido e pago; RDO, 26/11/2026).
        var realizados = particulares.Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => a.Id).ToList();
        var consumidos = realizados.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<ConsumoDePacote>()
            .Where(c => c.DevolvidoEm == null && realizados.Contains(c.AgendamentoId)).Select(c => new { c.AgendamentoId, c.PacoteId }), ct).ConfigureAwait(false))
            .GroupBy(c => c.AgendamentoId).ToDictionary(g => g.Key, g => g.First().PacoteId);
        foreach (var id in realizados.Where(id => !consumidos.ContainsKey(id))) cobertura.Remove(id);
        var pacotesIds = cobertura.Values.Select(c => c.PacoteId).Concat(consumidos.Values).Distinct().ToList();
        var precoDosPacotes = (await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>().Where(x => pacotesIds.Contains(x.Id)).Select(x => new { x.Id, x.Preco, x.Sessoes }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => CDML.Dominio.Financeiro.Dinheiro.Dividir(x.Preco, x.Sessoes)[0]);
        var chaves = particulares.ToDictionary(a => ServicoDoBalcao.ChaveDoAtendimento(a.Id), a => a.Id);
        var chavesLista = chaves.Keys.ToList();
        var contas = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chavesLista.Contains(t.ChaveDeOrigem))
                // Pelas parcelas do próprio título (no banco e na prévia em memória, onde a parcela não é um conjunto à parte).
                .Select(t => new { Chave = t.ChaveDeOrigem!, Valor = t.Parcelas.Sum(x => x.Valor), Pago = t.Parcelas.Sum(x => x.ValorBaixado) }), ct).ConfigureAwait(false))
            .ToDictionary(t => chaves[t.Chave], t => (t.Valor, t.Pago));
        var tipos = particulares.Select(a => a.Tipo).Distinct().ToList();
        var precosDoParticular = tipos.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(x => tipos.Contains(x.Tipo)), ct).ConfigureAwait(false);

        var convenios = agenda.Where(a => a.ConvenioId is not null).ToList();
        var nomesDosConvenios = new Dictionary<Guid, string>();
        var guias = new Dictionary<Guid, (decimal Valor, decimal Pago)>();
        var precosDosConvenios = new List<PrecoDeProcedimento>();
        var consultaDaAgenda = new Dictionary<Guid, string?>();
        if (convenios.Count > 0)
        {
            nomesDosConvenios = (await Dados.ListarAsync(
                from cv in Dados.Ler<ConvenioDeFaturamento>()
                join c in Dados.Ler<Contraparte>() on cv.ContraparteId equals c.Id
                select new { cv.Id, c.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
            var guiasIds = convenios.Where(a => a.GuiaId is not null).Select(a => a.GuiaId!.Value).ToList();
            guias = (await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => guiasIds.Contains(g.Id) && g.Situacao != SituacaoDaGuia.Cancelada)
                .Select(g => new { g.Id, g.Valor, g.ValorPago }), ct).ConfigureAwait(false)).ToDictionary(g => g.Id, g => (g.Valor, g.ValorPago ?? 0m));
            var ids = convenios.Select(a => a.ConvenioId!.Value).Distinct().ToList();
            precosDosConvenios = await Dados.ListarAsync(Dados.Ler<PrecoDeProcedimento>().Where(x => ids.Contains(x.ConvenioId)), ct).ConfigureAwait(false);
            var profsDoConvenio = convenios.Select(a => a.ProfissionalId).Distinct().ToList();
            consultaDaAgenda = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(x => profsDoConvenio.Contains(x.Id)).Select(x => new { x.Id, x.ProcedimentoDaConsulta }), ct)
                .ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.ProcedimentoDaConsulta);
        }

        var lista = new List<PrevisaoDoHorario>(agenda.Count);
        foreach (var a in agenda)
        {
            // v95: o nome do tipo de atendimento agrupa; sem tipo (agendamento antigo), o rótulo da natureza.
            var atendimento = a.TipoDeAtendimentoId is { } tid && tiposDeAtendimento.TryGetValue(tid, out var nomeDoTipo) ? nomeDoTipo : Agendamento.Rotulo(a.Tipo);
            if (a.ConvenioId is { } convenio)
            {
                var nome = nomesDosConvenios.GetValueOrDefault(convenio, "Convênio");
                if (a.GuiaId is { } gid && guias.TryGetValue(gid, out var g))
                {
                    lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, nome, g.Valor, Math.Min(g.Pago, g.Valor)));
                    continue;
                }

                var codigo = Procedimento.LimparCodigo(a.CodigoDoProcedimento ?? (Agendamento.EhConsulta(a.Tipo) ? consultaDaAgenda.GetValueOrDefault(a.ProfissionalId) : null));
                var preco = codigo.Length == 0 ? null : precosDosConvenios.Where(x => x.ConvenioId == convenio && x.CodigoTuss == codigo && x.VigenteEm(a.Data))
                    .OrderByDescending(x => x.VigenteDe).FirstOrDefault();
                lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, nome, preco?.Valor, 0m));
                continue;
            }

            if ((consumidos.TryGetValue(a.Id, out var usado) ? usado : cobertura.TryGetValue(a.Id, out var c) ? c.PacoteId : (Guid?)null) is { } pacoteId
                && precoDosPacotes.TryGetValue(pacoteId, out var porSessao))
            {
                lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, ModalidadePacote, porSessao, porSessao));
                continue;
            }

            if (contas.TryGetValue(a.Id, out var conta))
            {
                lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, ModalidadeParticular, conta.Valor, Math.Min(conta.Pago, conta.Valor)) { Assistencia = NomeDaTabela(a) });
                continue;
            }

            // A mesma regra de ContaDoAgendamento.PrecoPeloCatalogoAsync (v95: tipo + tabela + exceção do profissional, sem especialidade).
            var tabela = TabelaDoParticular.PrecoPara(precosDoParticular, a.Tipo, a.CodigoDoProcedimento, a.ProfissionalId, a.Data, null, a.TipoDeAtendimentoId, a.TabelaDoConvenioId);
            lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, ModalidadeParticular, tabela?.Valor, 0m) { Assistencia = NomeDaTabela(a) });
        }

        return lista;
    }

    private static string Plural(int n, string um, string varios) => $"{n.ToString(PtBr)} {(n == 1 ? um : varios)}";
}
