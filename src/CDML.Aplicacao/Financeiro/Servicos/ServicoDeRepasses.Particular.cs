using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// A produção fora das guias (docs/decisoes/financeiro-repasse-completo.md): o particular pago no balcão, as sessões de pacote,
/// os abatimentos (estorno do particular e glosa depois do fechamento) e os ajustes com motivo. O cálculo mora no domínio
/// (<see cref="MotorDoRepasseParticular"/>); aqui só se juntam os dados, em sequência (um DbContext não lê em paralelo).
/// </summary>
public sealed partial class ServicoDeRepasses
{
    /// <summary>Até quanto tempo para trás o repasse procura produção ainda não repassada (atendimento pago tarde, sessão antiga).</summary>
    private const int MesesParaTras = 12;

    // ───────────── Ajustes ─────────────

    public Task<Resultado<Guid>> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () =>
        {
            ArgumentNullException.ThrowIfNull(ajuste);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == ajuste.ProfissionalId), "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            await RecusarSeJaFechadoAsync(profissional.Id, profissional.Nome, ajuste.Ano, ajuste.Mes, ct).ConfigureAwait(false);
            var novo = AjusteDeRepasse.Criar(profissional.Id, ajuste.Ano, ajuste.Mes, ajuste.Valor, ajuste.Motivo, Autor, Agora);
            Dados.Adicionar(novo);
            Auditar("repasse.ajuste.incluido", nameof(AjusteDeRepasse), novo.Id,
                $"Ajuste no repasse de {GuardiaoDoPeriodo.NomeDoMes(ajuste.Ano, ajuste.Mes).ToLower(PtBr)} de {profissional.Nome}: {Moeda(novo.Valor)}", novo.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () =>
        {
            var ajuste = await ObterAsync(Dados.Consultar<AjusteDeRepasse>().Where(a => a.Id == ajusteId), "Ajuste não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            var chave = ajuste.ChaveDeOrigem;
            if (await Dados.ExisteAsync(Dados.Ler<ItemDaProducaoNoFechamento>().Where(i => i.ChaveDeOrigem == chave && i.EstornadoEm == null), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException(ajuste.Dia is null ? "Este ajuste já está num fechamento: para tirá-lo, reabra o mês." : "Esta correção já está num fechamento: para tirá-la, reabra o fechamento.", "ajuste");
            }

            ajuste.Cancelar(motivo, Autor, Agora);
            Auditar("repasse.ajuste.cancelado", nameof(AjusteDeRepasse), ajuste.Id, $"Ajuste de {Moeda(ajuste.Valor)} cancelado", ajuste.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── Produção fora das guias ─────────────

    /// <summary>O cálculo inteiro do profissional na competência: guias, particular, pacotes, abatimentos e ajustes.</summary>
    private async Task<(CalculoDeRepasse Calculo, IReadOnlyList<AjusteDeRepasse> Ajustes)> CalcularTudoAsync(ProfissionalDaClinica profissional, int ano, int mes, IReadOnlyCollection<RegraDeRepasse> regras,
        IEnumerable<Guia> guiasPendentes, CancellationToken ct)
    {
        var fim = FechamentoDeRepasse.FimDaCompetencia(ano, mes);
        var doConvenio = MotorDeRepasse.Calcular(profissional.Id, guiasPendentes, regras, fim);
        var fechadas = await ChavesFechadasAsync(profissional.Id, ct).ConfigureAwait(false);
        var (producao, foraDoBalcao, deOutros) = await ProducaoParticularAsync(profissional.Id, new DateOnly(ano, mes, 1), fim, fechadas, soDoDia: false, ct).ConfigureAwait(false);
        var (sessoes, sessoesDeOutros) = await SessoesAsync(profissional.Id, fim.AddMonths(-MesesParaTras), fim, fechadas, ct).ConfigureAwait(false);
        var (linhas, deFora) = MotorDoRepasseParticular.Calcular(profissional.Id, producao, sessoes, regras, fim);
        var abatimentos = await AbatimentosAsync(profissional.Id, fim, fechadas, comGlosa: true, ct).ConfigureAwait(false);
        var ajustes = await Dados.ListarAsync(Dados.Ler<AjusteDeRepasse>().Where(a => a.ProfissionalId == profissional.Id && a.Ano == ano && a.Mes == mes && a.CanceladoEm == null)
            .OrderBy(a => a.CriadoEm), ct).ConfigureAwait(false);
        var ajustesLivres = ajustes.Where(a => !fechadas.ContainsKey(a.ChaveDeOrigem)).ToList();
        return (doConvenio with
        {
            Producao = [.. linhas, .. abatimentos, .. ajustesLivres.Select(a => a.ComoLinha())],
            ParticularDeFora = [.. deFora, .. foraDoBalcao, .. deOutros, .. sessoesDeOutros],
        }, ajustesLivres);
    }

    /// <summary>As chaves de origem das linhas que já estão em fechamento que vale, deste profissional.</summary>
    private async Task<Dictionary<string, decimal>> ChavesFechadasAsync(Guid profissionalId, CancellationToken ct) =>
        (await Dados.ListarAsync(
            from item in Dados.Ler<ItemDaProducaoNoFechamento>()
            join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where f.ProfissionalId == profissionalId && f.EstornadoEm == null && item.EstornadoEm == null
            select new { item.ChaveDeOrigem, item.ValorBase }, ct).ConfigureAwait(false))
            .GroupBy(i => i.ChaveDeOrigem, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(i => i.ValorBase), StringComparer.Ordinal);

    /// <summary>A linha de um atendimento deste profissional que está no repasse fechado de outro (médico corrigido depois).</summary>
    private sealed record DeOutroProfissional(string Nome, DateOnly FechadoEm, decimal ValorBase);

    /// <summary>
    /// Das chaves que este cálculo levaria, as que estão em fechamento que vale de OUTRO profissional. O banco aceita cada chave uma
    /// vez só: sem tirá-las aqui, o fechamento inteiro seria recusado.
    /// </summary>
    private async Task<Dictionary<string, DeOutroProfissional>> ChavesDeOutrosAsync(Guid profissionalId, List<string> chaves, CancellationToken ct)
    {
        if (chaves.Count == 0)
        {
            return [];
        }

        var itens = await Dados.ListarAsync(
            from item in Dados.Ler<ItemDaProducaoNoFechamento>()
            join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where chaves.Contains(item.ChaveDeOrigem) && item.EstornadoEm == null && f.EstornadoEm == null && f.ProfissionalId != profissionalId
            select new { item.ChaveDeOrigem, item.ValorBase, f.ProfissionalId, f.FechadoEm }, ct).ConfigureAwait(false);
        if (itens.Count == 0)
        {
            return [];
        }

        var ids = itens.Select(i => i.ProfissionalId).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);
        return itens.ToDictionary(i => i.ChaveDeOrigem, i => new DeOutroProfissional(nomes.GetValueOrDefault(i.ProfissionalId, "outro profissional"), DiaEmBrasilia.De(i.FechadoEm), i.ValorBase),
            StringComparer.Ordinal);
    }

    private static ParticularForaDoRepasse NoRepasseDeOutro(Guid agendamentoId, string paciente, DateOnly data, DeOutroProfissional outro, decimal valor) =>
        new(agendamentoId, paciente, data, valor, MotivoDoParticularDeFora.EmRepasseDeOutro, null) { OutroProfissional = outro.Nome, OutroFechadoEm = outro.FechadoEm };

    /// <summary>
    /// O particular do profissional: os recebimentos vivos do balcão de atendimentos já feitos, ainda não repassados; e, para a
    /// tela dizer a verdade, o atendido do período (de <paramref name="inicio"/> a <paramref name="fim"/>) sem dinheiro e o pago que
    /// ainda não foi atendido. Com <paramref name="soDoDia"/> (o repasse do dia, item 18; início e fim são o dia), só os recebimentos
    /// que podem entrar NAQUELE dia: pagos no dia, ou de atendimento no dia (a data de entrada é a mais tardia das duas).
    /// </summary>
    private async Task<(List<ProducaoParticular> Producao, List<ParticularForaDoRepasse> DeFora, List<ParticularForaDoRepasse> DeOutros)> ProducaoParticularAsync(Guid profissionalId, DateOnly inicio, DateOnly fim,
        Dictionary<string, decimal> fechadas, bool soDoDia, CancellationToken ct)
    {
        var desde = inicio.AddMonths(-MesesParaTras);
        var pares = from r in Dados.Ler<RecebimentoNoBalcao>()
                    join a in Dados.Ler<Agendamento>() on r.AgendamentoId equals a.Id
                    where a.ProfissionalId == profissionalId && a.ConvenioId == null && r.EstornadoEm == null && r.Data <= fim && r.Data >= desde
                    select new { r, a };
        if (soDoDia)
        {
            pares = pares.Where(x => x.r.Data == fim || x.a.Data == fim);
        }

        var recebimentos = await Dados.ListarAsync(
            from x in pares
            let r = x.r
            let a = x.a
            join t in Dados.Ler<Titulo>() on r.TituloId equals t.Id
            select new { r.Id, r.AgendamentoId, r.PacienteId, r.Numero, RecebidoEm = r.Data, r.ValorDaTabela, r.Valor, r.Desconto, a.Data, a.Tipo, a.CodigoDoProcedimento, a.Situacao, a.AtendidoEm, a.TipoDeAtendimentoId, a.TabelaDoConvenioId,
                Momento = r.RecebidoEm, DoExtra = t.ChaveDeOrigem != null && t.ChaveDeOrigem.EndsWith(":extra") },
            ct).ConfigureAwait(false);
        var atendidosSemDinheiro = await Dados.ListarAsync(
            Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.ConvenioId == null && a.Data >= inicio && a.Data <= fim
                && (a.Situacao == SituacaoDoAgendamento.Atendido || a.AtendidoEm != null)
                && !Dados.Ler<RecebimentoNoBalcao>().Any(r => r.AgendamentoId == a.Id && r.EstornadoEm == null)), ct).ConfigureAwait(false);
        // v123 (R3-16): o que falta receber de cada um é o "A receber" do RDO (a mesma regra de preço, num lugar só).
        var aReceber = (await PrevisaoDosHorarios.DaAgendaAsync(Dados, Hoje, atendidosSemDinheiro, ct).ConfigureAwait(false))
            .ToDictionary(h => h.AgendamentoId, h => h.AReceber);

        var agendamentos = recebimentos.Select(r => r.AgendamentoId).Distinct().ToList();
        // v100: o primeiro recebimento vivo da conta do atendimento (também os já repassados e os fora da janela): os seguintes são
        // complemento (a diferença cobrada depois da troca do atendimento) e não repetem a regra de valor fixo. v120: os do extra
        // (procedimento acrescentado) ficam à parte, cada um com os seus itens.
        var vivos = agendamentos.Count == 0
            ? []
            : await Dados.ListarAsync(
                from r in Dados.Ler<RecebimentoNoBalcao>()
                join t in Dados.Ler<Titulo>() on r.TituloId equals t.Id
                where agendamentos.Contains(r.AgendamentoId) && r.EstornadoEm == null
                select new { r.Id, r.AgendamentoId, r.Data, r.Numero, Momento = r.RecebidoEm, DoExtra = t.ChaveDeOrigem != null && t.ChaveDeOrigem.EndsWith(":extra") },
                ct).ConfigureAwait(false);
        var primeiros = vivos.Where(r => !r.DoExtra).GroupBy(r => r.AgendamentoId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Data).ThenBy(r => r.Numero).First().Id);
        var doExtra = vivos.Where(r => r.DoExtra).ToLookup(r => r.AgendamentoId, r => r.Momento);
        var finalizados = agendamentos.Count == 0
            ? []
            : (await Dados.ListarAsync(Dados.Ler<AtendimentoClinico>().Where(c => agendamentos.Contains(c.AgendamentoId) && c.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
                .Select(c => c.AgendamentoId), ct).ConfigureAwait(false)).ToHashSet();
        var procedimentos = (agendamentos.Count == 0
            ? []
            : await Dados.ListarAsync(Dados.Ler<ProcedimentoNoAtendimento>().Where(p => agendamentos.Contains(p.AgendamentoId) && p.Ativo), ct).ConfigureAwait(false)).ToLookup(p => p.AgendamentoId);
        var pacientes = recebimentos.Select(r => r.PacienteId).Concat(atendidosSemDinheiro.Select(a => a.PacienteId)).Distinct().ToList();
        var nomes = pacientes.Count == 0
            ? []
            : (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => pacientes.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        string Paciente(Guid id) => nomes.GetValueOrDefault(id, "Paciente");
        // v122: a linha da consulta leva o nome do tipo de atendimento gravado ("USG Gestação inicial"), o mesmo da Recepção do dia;
        // sem tipo, a natureza ("Exame"). Só o texto: a regra e a chave da linha não mudam.
        var comTipo = recebimentos.Where(r => r.TipoDeAtendimentoId is not null).Select(r => r.TipoDeAtendimentoId!.Value).Distinct().ToList();
        var nomesDosTipos = comTipo.Count == 0
            ? []
            : (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => comTipo.Contains(t.Id)).Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(t => t.Id, t => t.Nome);

        // v120: o médico corrigido depois do fechamento. O que está no repasse de outro fica de fora (e conta como já repassado do
        // recibo, para nunca passar do dinheiro dele).
        var candidatas = recebimentos.SelectMany(r => procedimentos[r.AgendamentoId].Select(p => $"particular:{r.Id:N}:{p.Id:N}").Prepend($"particular:{r.Id:N}:consulta"))
            .Where(chave => !fechadas.ContainsKey(chave)).ToList();
        var deOutro = await ChavesDeOutrosAsync(profissionalId, candidatas, ct).ConfigureAwait(false);

        var producao = new List<ProducaoParticular>();
        var deFora = new List<ParticularForaDoRepasse>();
        var deOutros = new List<ParticularForaDoRepasse>();
        foreach (var r in recebimentos)
        {
            // v120: o repasse fecha por item; o recibo volta só com o que ainda falta.
            var prefixo = $"particular:{r.Id:N}:";
            var jaRepassados = fechadas.Where(f => f.Key.StartsWith(prefixo, StringComparison.Ordinal)).ToDictionary(f => f.Key[prefixo.Length..], f => f.Value, StringComparer.Ordinal);
            var comOutro = deOutro.Where(d => d.Key.StartsWith(prefixo, StringComparison.Ordinal)).ToList();
            foreach (var (chave, outro) in comOutro)
            {
                jaRepassados[chave[prefixo.Length..]] = outro.ValorBase;
            }

            var entrada = r.RecebidoEm > r.Data ? r.RecebidoEm : r.Data;
            if (entrada <= fim && (!soDoDia || entrada == fim))
            {
                deOutros.AddRange(comOutro.GroupBy(d => (d.Value.Nome, d.Value.FechadoEm))
                    .Select(g => NoRepasseDeOutro(r.AgendamentoId, Paciente(r.PacienteId), r.Data, g.First().Value, g.Sum(x => x.Value.ValorBase))));
            }

            var atendido = jaRepassados.Count > 0 || r.Situacao == SituacaoDoAgendamento.Atendido || r.AtendidoEm is not null || finalizados.Contains(r.AgendamentoId);
            if (!atendido)
            {
                if (r.Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou))
                {
                    deFora.Add(new ParticularForaDoRepasse(r.AgendamentoId, Paciente(r.PacienteId), r.Data, r.Valor - r.Desconto, MotivoDoParticularDeFora.AguardandoAtendimento, null));
                }

                continue;
            }

            // v120: o recibo da consulta leva a consulta e o que foi somado nela; o do extra, só o que ELE cobrou. Assim o procedimento
            // acrescentado não entra duas vezes na base nem paga duas vezes o valor fixo.
            var daConta = procedimentos[r.AgendamentoId].Where(p => (p.NoExtra ?? p.AcrescentadoNaRecepcao) == r.DoExtra).ToList();
            var procs = daConta;
            var repetido = false;
            if (r.DoExtra)
            {
                // Recibo sem item novo (o mesmo extra recebido em partes): continua os itens do recibo anterior que teve itens,
                // nunca os marcados depois dele. O valor fixo já contou lá.
                var de = DateTimeOffset.MinValue;
                foreach (var momento in doExtra[r.AgendamentoId].Where(m => m <= r.Momento).Distinct().Order())
                {
                    var novos = daConta.Where(p => p.MarcadoEm > de && p.MarcadoEm <= momento).ToList();
                    repetido = novos.Count == 0;
                    if (!repetido) procs = novos;
                    de = momento;
                }
            }

            var somaDosProcedimentos = procs.Sum(p => p.Valor);
            var itens = new List<ItemDaProducaoParticular>();
            var consulta = Math.Max(0m, (r.ValorDaTabela ?? r.Valor) - somaDosProcedimentos);
            if (!r.DoExtra && (consulta > 0 || procs.Count is 0))
            {
                itens.Add(new ItemDaProducaoParticular("consulta", r.Tipo, r.CodigoDoProcedimento, r.TipoDeAtendimentoId is { } tipo && nomesDosTipos.TryGetValue(tipo, out var nomeDoTipo) ? nomeDoTipo : NomeDoTipo(r.Tipo), 1, consulta,
                    r.TipoDeAtendimentoId));
            }

            itens.AddRange(procs.Select(p => new ItemDaProducaoParticular(p.Id.ToString("N"), null, p.Codigo, p.Descricao, p.Quantidade, p.Valor)));
            producao.Add(new ProducaoParticular(r.AgendamentoId, r.Id, RecebimentoNoBalcao.Formatar(r.RecebidoEm.Year, r.Numero), Paciente(r.PacienteId), r.Data, r.RecebidoEm,
                r.Valor, r.Desconto, itens, r.DoExtra ? repetido : primeiros.TryGetValue(r.AgendamentoId, out var primeiro) && primeiro != r.Id, r.TabelaDoConvenioId) { ItensJaRepassados = jaRepassados, DoExtra = r.DoExtra });
        }

        deFora.AddRange(atendidosSemDinheiro.Select(a => new ParticularForaDoRepasse(a.Id, Paciente(a.PacienteId), a.Data, aReceber.GetValueOrDefault(a.Id), MotivoDoParticularDeFora.AguardandoPagamento, null)));
        return (producao, deFora, deOutros);
    }

    /// <summary>As sessões de pacote realizadas de <paramref name="de"/> a <paramref name="ate"/>, com o pacote pago, ainda não repassadas.</summary>
    private async Task<(List<SessaoDePacoteNaProducao> Sessoes, List<ParticularForaDoRepasse> DeOutros)> SessoesAsync(Guid profissionalId, DateOnly de, DateOnly ate, Dictionary<string, decimal> fechadas, CancellationToken ct)
    {
        var sessoes = (await pacotes.RealizadasAsync(de, ate, profissionalId, ct).ConfigureAwait(false))
            .Where(s => s.ProfissionalId == profissionalId && s.PacotePago && !fechadas.ContainsKey($"pacote:{s.ConsumoId:N}")).ToList();
        if (sessoes.Count == 0)
        {
            return ([], []);
        }

        var deOutro = await ChavesDeOutrosAsync(profissionalId, sessoes.Select(s => $"pacote:{s.ConsumoId:N}").ToList(), ct).ConfigureAwait(false);
        var ids = sessoes.Select(s => s.PacienteId).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        // O tipo de atendimento e a tabela de cada sessão: a regra por tipo e a do convênio sem guia valem também no pacote.
        var agendamentos = sessoes.Select(s => s.AgendamentoId).Distinct().ToList();
        var daAgenda = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => agendamentos.Contains(a.Id))
            .Select(a => new { a.Id, a.TipoDeAtendimentoId, a.TabelaDoConvenioId }), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var deOutros = sessoes.Where(s => deOutro.ContainsKey($"pacote:{s.ConsumoId:N}"))
            .Select(s => NoRepasseDeOutro(s.AgendamentoId, nomes.GetValueOrDefault(s.PacienteId, "Paciente"), s.Data, deOutro[$"pacote:{s.ConsumoId:N}"], s.ValorDaSessao))
            .ToList();
        return (sessoes.Where(s => !deOutro.ContainsKey($"pacote:{s.ConsumoId:N}")).Select(s => new SessaoDePacoteNaProducao(s.ConsumoId, s.AgendamentoId, nomes.GetValueOrDefault(s.PacienteId, "Paciente"), s.Data, s.Pacote, s.CodigoDoProcedimento, s.Tipo, s.ValorDaSessao,
                daAgenda.GetValueOrDefault(s.AgendamentoId)?.TipoDeAtendimentoId, daAgenda.GetValueOrDefault(s.AgendamentoId)?.TabelaDoConvenioId))
            .ToList(), deOutros);
    }

    /// <summary>
    /// O que já foi repassado e depois perdeu o dinheiro: recebimento do particular estornado e glosa em guia repassada sobre o
    /// faturado. Abate no próximo fechamento, uma vez só (a chave "abate:"/"glosa:" fica no fechamento). O repasse do dia (item 18)
    /// leva só o estorno do particular (<paramref name="comGlosa"/> falso): a glosa de convênio fica no mês.
    /// </summary>
    private async Task<List<LinhaDaProducao>> AbatimentosAsync(Guid profissionalId, DateOnly fim, Dictionary<string, decimal> fechadas, bool comGlosa, CancellationToken ct)
    {
        var abatimentos = new List<LinhaDaProducao>();
        var particulares = await Dados.ListarAsync(
            from item in Dados.Ler<ItemDaProducaoNoFechamento>()
            join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where f.ProfissionalId == profissionalId && f.EstornadoEm == null && item.EstornadoEm == null && item.Origem == OrigemDaProducao.Particular
            select item, ct).ConfigureAwait(false);
        var recebimentos = particulares.Select(i => Guid.ParseExact(i.ChaveDeOrigem.Split(':')[1], "N")).Distinct().ToList();
        if (recebimentos.Count > 0)
        {
            var estornados = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => recebimentos.Contains(r.Id) && r.EstornadoEm != null)
                .Select(r => new { r.Id, EstornadoEm = r.EstornadoEm!.Value, r.MotivoDoEstorno }), ct).ConfigureAwait(false)).ToDictionary(r => r.Id);
            // v118 (A1): o atendimento corrigido para outro médico já saiu deste repasse como ajuste; o estorno não desconta de novo.
            var jaRetirados = await RepasseDaCorrecao.JaRetiradosAsync(Dados, profissionalId, particulares.Select(i => i.AgendamentoId).OfType<Guid>().Distinct().ToList(), ct)
                .ConfigureAwait(false);
            foreach (var item in particulares.Where(i => i.AgendamentoId is not { } ag || !jaRetirados.Contains(ag)))
            {
                var id = Guid.ParseExact(item.ChaveDeOrigem.Split(':')[1], "N");
                if (estornados.TryGetValue(id, out var estorno) && DiaEmBrasilia.De(estorno.EstornadoEm) <= fim && !fechadas.ContainsKey($"abate:{item.ChaveDeOrigem}"))
                {
                    abatimentos.Add(MotorDoRepasseParticular.Abater(item.ComoLinha(), OrigemDaProducao.EstornoDoParticular, DiaEmBrasilia.De(estorno.EstornadoEm),
                        $"Recebimento estornado: {estorno.MotivoDoEstorno ?? "sem motivo"}"));
                }
            }
        }

        if (!comGlosa)
        {
            return abatimentos;
        }

        var doFaturado = await Dados.ListarAsync(
            from item in Dados.Ler<ItemDoFechamentoDeRepasse>()
            join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where f.ProfissionalId == profissionalId && f.EstornadoEm == null && item.EstornadoEm == null && item.Base == BaseDoRepasse.Faturado
            select new { item.GuiaId, item.NumeroDaGuia, item.Valor }, ct).ConfigureAwait(false);
        var guias = doFaturado.Select(i => i.GuiaId).Distinct().ToList();
        if (guias.Count > 0)
        {
            var glosadas = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => guias.Contains(g.Id) && g.ValorGlosado > 0 && g.RetornoEm != null && g.RetornoEm <= fim), ct).ConfigureAwait(false);
            foreach (var g in glosadas.Where(g => !fechadas.ContainsKey($"glosa:{g.Id:N}")))
            {
                var repasse = doFaturado.Where(i => i.GuiaId == g.Id).Sum(i => i.Valor);
                if (MotorDoRepasseParticular.AbaterGlosa(g.Id, g.Numero, repasse, g.ValorBaixado ?? g.Valor, g.ValorGlosado ?? 0m, g.RetornoEm!.Value) is { } linha)
                {
                    abatimentos.Add(linha);
                }
            }
        }

        return abatimentos;
    }

    private static string NomeDoTipo(TipoDeAgendamento tipo) => tipo switch
    {
        TipoDeAgendamento.Retorno => "Retorno",
        TipoDeAgendamento.Exame => "Exame",
        TipoDeAgendamento.Sessao => "Sessão",
        _ => "Consulta",
    };
}
