using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Faturamento.Servicos;

#pragma warning disable CA1304, CA1311, CA1862 // ToUpper dentro de expressão traduzida para SQL (upper do PostgreSQL).

/// <summary>Leituras do faturamento para as telas: lista de guias, detalhe com a trilha, convênios com a tabela e totais.</summary>
public sealed class ConsultasDoFaturamento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IConsultasDoFaturamento
{
    private sealed class GuiaNaLista
    {
        public Guid Id { get; init; }

        public long Numero { get; init; }

        public TipoDeGuia Tipo { get; init; }

        public Guid ConvenioId { get; init; }

        public string Convenio { get; init; } = string.Empty;

        public string Paciente { get; init; } = string.Empty;

        public string? Carteirinha { get; init; }

        public DateOnly DataDoAtendimento { get; init; }

        public DateOnly Competencia { get; init; }

        public decimal Valor { get; init; }

        public SituacaoDaGuia Situacao { get; init; }

        public string? NumeroNoPortal { get; init; }

        public DateOnly? BaixadaEm { get; init; }

        public int PrazoDeEnvio { get; init; }
    }

    public async Task<ListaDeGuias> ListarGuiasAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var q = Filtrar(filtro);
        if (filtro.Situacao is { } s)
        {
            q = q.Where(g => g.Situacao == s);
        }

        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 1, 500);
        var pagina = Math.Max(1, filtro.Pagina);
        var ordenada = q.OrderBy(g => g.DataDoAtendimento).ThenBy(g => g.Numero);
        List<GuiaNaLista> itens;
        Dictionary<Guid, int> pendencias;
        int total;
        decimal valor;
        if (filtro.SoComPendencia)
        {
            // Só rascunho e pronta têm conferência; a contagem é feita aqui, com as regras da conferência.
            var candidatas = await Dados.ListarAsync(ordenada.Where(g => g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta), ct).ConfigureAwait(false);
            pendencias = await ContarPendenciasAsync(candidatas.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
            var comPendencia = candidatas.Where(g => pendencias.GetValueOrDefault(g.Id) > 0).ToList();
            total = comPendencia.Count;
            valor = comPendencia.Sum(g => g.Valor);
            itens = comPendencia.Skip((pagina - 1) * tamanho).Take(tamanho).ToList();
        }
        else
        {
            total = await Dados.ContarAsync(q, ct).ConfigureAwait(false);
            valor = await Dados.SomarAsync(q.Select(g => g.Valor), ct).ConfigureAwait(false);
            itens = await Dados.ListarAsync(ordenada.Skip((pagina - 1) * tamanho).Take(tamanho), ct).ConfigureAwait(false);
            pendencias = await ContarPendenciasAsync(itens.Where(g => g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta).Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
        }

        var hoje = Hoje;
        var linhas = itens.Select(g =>
        {
            var prazo = RegraDoPrazoDeEnvio.Prazo(g.DataDoAtendimento, g.PrazoDeEnvio);
            var semBaixa = g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta;
            return new LinhaDaGuia(g.Id, g.Numero, g.Tipo, g.ConvenioId, g.Convenio, g.Paciente, g.DataDoAtendimento, g.Competencia, g.Valor, g.Situacao,
                Conferencia.Rotulo(g.Situacao), g.NumeroNoPortal, g.BaixadaEm, prazo, semBaixa ? Math.Max(0, hoje.DayNumber - g.DataDoAtendimento.DayNumber) : null,
                semBaixa && prazo < hoje, pendencias.GetValueOrDefault(g.Id));
        }).ToList();
        return new ListaDeGuias(new Pagina<LinhaDaGuia>(linhas, total, pagina, tamanho), valor);
    }

    /// <summary>Quantas pendências cada guia (rascunho ou pronta) tem, pelas regras da conferência e com os preços já gravados.</summary>
    private async Task<Dictionary<Guid, int>> ContarPendenciasAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var guias = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => ids.Contains(g.Id)), ct).ConfigureAwait(false);
        var convenioIds = guias.Select(g => g.ConvenioId).Distinct().ToList();
        var convenios = (await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => convenioIds.Contains(c.Id)), ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var hoje = Hoje;
        return guias.ToDictionary(g => g.Id, g => convenios.TryGetValue(g.ConvenioId, out var c) ? Conferencia.Detalhadas(g, c, hoje).Count : 0);
    }

    public async Task<DetalheDaGuia?> ObterGuiaAsync(Guid guiaId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var g = await Dados.PrimeiroAsync(Dados.Ler<Guia>().Where(x => x.Id == guiaId), ct).ConfigureAwait(false);
        if (g is null)
        {
            return null;
        }

        var convenio = await Dados.PrimeiroAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == g.ConvenioId), ct).ConfigureAwait(false);
        var nome = convenio is null ? "—" : await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == convenio.ContraparteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "—";
        var conferencia = convenio is not null && g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta
            ? await ConferenciaCompleta.ConferirAsync(Dados, g, convenio, Hoje, ct).ConfigureAwait(false)
            : null;
        var pendencias = conferencia?.Pendencias ?? [];
        var historico = await Dados.ListarAsync(Dados.Ler<RegistroDeAuditoria>().Where(r => r.EntidadeId == guiaId).OrderBy(r => r.Id)
            .Select(r => new EventoDoHistorico(r.Momento, r.UsuarioNome, r.Resumo, r.Motivo)), ct).ConfigureAwait(false);
        return new DetalheDaGuia(g.Id, g.Numero, g.Tipo, g.ConvenioId, nome, g.PacienteId, g.PacienteNome, g.Carteirinha, g.ValidadeDaCarteirinha, g.DataDoAtendimento,
            g.Competencia, g.Profissional, g.SenhaDaAutorizacao, g.DataDaAutorizacao, g.ValidadeDaSenha, g.TipoDeConsulta, g.TipoDeAtendimento, g.AtendimentoRecemNato,
            g.IndicacaoDeAcidente, g.RegimeDeAtendimento, g.CaraterDoAtendimento, g.IndicacaoClinica, g.Observacao,
            g.Itens.Select(i => new ItemNaGuia(i.CodigoTuss, i.CodigoTabela, i.Descricao, i.Quantidade, i.ValorUnitario, i.Valor)).ToList(), g.Valor, g.Situacao, Conferencia.Rotulo(g.Situacao),
            g.NumeroNoPortal, g.BaixadaEm, g.BaixadaPorNome, g.TituloId, g.ValorPago, g.ValorGlosado, g.MotivoDaGlosa, g.MotivoDaPerda, pendencias, historico, g.CriadaPorNome, g.CriadaEm,
            conferencia?.Detalhes ?? [], conferencia?.Avisos ?? []);
    }

    public async Task<IReadOnlyList<ItemDeConvenio>> ListarConveniosAsync(bool incluirEncerrados = false, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var hoje = Hoje;
        var q = Dados.Ler<ConvenioDeFaturamento>();
        if (!incluirEncerrados)
        {
            q = q.Where(c => c.Situacao != SituacaoDoConvenio.Encerrado);
        }

        var lista = await Dados.ListarAsync(
            from c in q
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            join cat in Dados.Ler<Categoria>() on c.CategoriaDeReceitaId equals cat.Id
            orderby p.Nome
            select new
            {
                C = c,
                Nome = p.Nome,
                Categoria = cat.Nome,
                Vigentes = Dados.Ler<PrecoDeProcedimento>().Count(x => x.ConvenioId == c.Id && x.VigenteDe <= hoje && (x.VigenteAte == null || x.VigenteAte >= hoje)),
                NaoBaixadas = Dados.Ler<Guia>().Count(g => g.ConvenioId == c.Id && (g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta)),
            }, ct).ConfigureAwait(false);
        return lista.Select(x => ParaItem(x.C, x.Nome, x.Categoria, x.Vigentes, x.NaoBaixadas)).ToList();
    }

    public async Task<DetalheDoConvenio?> ObterConvenioAsync(Guid convenioId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var item = (await ListarConveniosAsync(true, ct).ConfigureAwait(false)).FirstOrDefault(c => c.ConvenioId == convenioId);
        if (item is null)
        {
            return null;
        }

        var hoje = Hoje;
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDeProcedimento>().Where(p => p.ConvenioId == convenioId).OrderBy(p => p.CodigoTuss).ThenByDescending(p => p.VigenteDe), ct).ConfigureAwait(false);
        var tabela = new List<LinhaDaTabela>();
        foreach (var p in precos)
        {
            tabela.Add(new LinhaDaTabela(p.Id, p.CodigoTuss, p.CodigoTabela, p.Descricao, p.Valor, p.VigenteDe, p.VigenteAte, p.VigenteEm(hoje),
                await ServicoDeConvenios.PrecoUsadoAsync(Dados, p, ct).ConfigureAwait(false), p.CriadoPorNome, p.CriadoEm, p.EncerradoPorNome, p.EncerradoEm));
        }

        return new DetalheDoConvenio(item, tabela);
    }

    public async Task<IReadOnlyList<TotalPorSituacaoDaGuia>> TotaisPorSituacaoAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var grupos = (await Dados.ListarAsync(Filtrar(filtro).GroupBy(g => g.Situacao).Select(x => new { Situacao = x.Key, Qtd = x.Count(), Valor = x.Sum(g => g.Valor) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Situacao);
        return Enum.GetValues<SituacaoDaGuia>()
            .Select(s => grupos.TryGetValue(s, out var x) ? new TotalPorSituacaoDaGuia(s, Conferencia.Rotulo(s), x.Qtd, x.Valor) : new TotalPorSituacaoDaGuia(s, Conferencia.Rotulo(s), 0, 0m))
            .ToList();
    }

    public async Task<FilaDasAutorizacoes> ListarAutorizacoesAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var guias = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta), ct).ConfigureAwait(false);
        var convenios = await ConveniosDasGuiasAsync(guias, ct).ConfigureAwait(false);
        var hoje = Hoje;
        return FilaDeAutorizacoes.Montar(guias.Where(g => convenios.ContainsKey(g.ConvenioId))
            .Select(g => FilaDeAutorizacoes.Linha(g, convenios[g.ConvenioId].Convenio, convenios[g.ConvenioId].Nome, hoje)).OfType<LinhaDeAutorizacao>());
    }

    public async Task<PrazosDeEnvio> PrazosDeEnvioAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var abertas = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta), ct).ConfigureAwait(false);
        if (abertas.Count == 0) return new PrazosDeEnvio(0, 0, []);
        var ids = abertas.Select(g => g.ConvenioId).Distinct().ToList();
        var convenios = await Dados.ListarAsync(
            from c in Dados.Ler<ConvenioDeFaturamento>()
            join p in Dados.Ler<CDML.Dominio.Cadastros.Contraparte>() on c.ContraparteId equals p.Id
            where ids.Contains(c.Id)
            select new { c.Id, c.PrazoDeEnvioEmDias, p.Nome }, ct).ConfigureAwait(false);
        var porId = convenios.ToDictionary(c => c.Id);
        var guias = abertas.Where(g => porId.ContainsKey(g.ConvenioId)).Select(g =>
        {
            var c = porId[g.ConvenioId];
            var prazo = RegraDoPrazoDeEnvio.Prazo(g.DataDoAtendimento, c.PrazoDeEnvioEmDias);
            return new GuiaNoPrazoDeEnvio(g.Id, g.Numero, g.PacienteNome, c.Nome, g.DataDoAtendimento, prazo, RegraDoPrazoDeEnvio.Situacao(prazo, Hoje));
        }).Where(g => g.Situacao != SituacaoDoPrazoDeEnvio.NoPrazo).OrderBy(g => g.Prazo).ThenBy(g => g.Numero).ToList();
        return new PrazosDeEnvio(guias.Count(g => g.Situacao == SituacaoDoPrazoDeEnvio.Vencido), guias.Count(g => g.Situacao == SituacaoDoPrazoDeEnvio.Vencendo), guias);
    }

    public async Task<FilaDeGlosasERecursos> ListarGlosasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var recursos = Dados.Ler<RecursoDeGlosa>();
        var guias = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.Situacao == SituacaoDaGuia.Glosada || g.Situacao == SituacaoDaGuia.EmRecurso || g.Situacao == SituacaoDaGuia.Perda
            || recursos.Any(r => r.GuiaId == g.Id)), ct).ConfigureAwait(false);
        var convenios = await ConveniosDasGuiasAsync(guias, ct).ConfigureAwait(false);
        var ids = guias.Select(g => g.Id).ToList();
        var recursoDa = (await Dados.ListarAsync(Dados.Ler<RecursoDeGlosa>().Where(r => ids.Contains(r.GuiaId)), ct).ConfigureAwait(false)).ToDictionary(r => r.GuiaId);

        // A data da perda está na trilha (a guia guarda o motivo e quem aprovou): o último "guia.perda" de cada guia.
        var perdidas = guias.Where(g => g.Situacao == SituacaoDaGuia.Perda).Select(g => (Guid?)g.Id).ToList();
        var perdaEm = new Dictionary<Guid, DateOnly>();
        if (perdidas.Count > 0)
        {
            var fuso = Agora.Offset;
            foreach (var r in await Dados.ListarAsync(Dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == AcaoDePerda && perdidas.Contains(r.EntidadeId)).OrderBy(r => r.Id)
                .Select(r => new { r.EntidadeId, r.Momento }), ct).ConfigureAwait(false))
            {
                perdaEm[r.EntidadeId!.Value] = DateOnly.FromDateTime(r.Momento.ToOffset(fuso).DateTime);
            }
        }

        var hoje = Hoje;
        return FilaDeGlosas.Montar(guias.Where(g => convenios.ContainsKey(g.ConvenioId))
            .Select(g => FilaDeGlosas.Linha(g, convenios[g.ConvenioId].Convenio, convenios[g.ConvenioId].Nome, hoje, perdaEm.TryGetValue(g.Id, out var em) ? em : null,
                recursoDa.GetValueOrDefault(g.Id))).OfType<LinhaDeGlosa>(), hoje);
    }

    public async Task<ResultadoDaAuditoria> AuditarGuiasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var guias = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta).OrderBy(g => g.Numero), ct).ConfigureAwait(false);
        var convenios = await ConveniosDasGuiasAsync(guias, ct).ConfigureAwait(false);
        var hoje = Hoje;
        var conferidas = new List<GuiaConferida>();
        foreach (var g in guias.Where(g => convenios.ContainsKey(g.ConvenioId)))
        {
            // A conferência inteira, como no detalhe da guia: preço da tabela vigente, pendências e avisos.
            var (convenio, nome) = convenios[g.ConvenioId];
            var c = await ConferenciaCompleta.ConferirAsync(Dados, g, convenio, hoje, ct).ConfigureAwait(false);
            conferidas.Add(new GuiaConferida(g.Id, g.Numero, g.PacienteNome, g.DataDoAtendimento, g.ConvenioId, nome, c.Valor, g.Situacao, c.Detalhes, c.Avisos));
        }

        return AuditoriaDasGuias.Montar(conferidas);
    }

    public async Task<IndicadoresDosConvenios> IndicadoresDosConveniosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var retornos = await Dados.ListarAsync(
            from g in Dados.Ler<Guia>()
            join c in Dados.Ler<ConvenioDeFaturamento>() on g.ConvenioId equals c.Id
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            where g.Situacao != SituacaoDaGuia.Cancelada && g.RetornoEm != null && g.RetornoEm >= de && g.RetornoEm <= ate && g.BaixadaEm != null && g.ValorBaixado != null
            select new { g.ConvenioId, p.Nome, c.PrazoDePagamentoEmDias, g.BaixadaEm, g.RetornoEm, g.ValorBaixado, g.ValorGlosado }, ct).ConfigureAwait(false);
        var atendidos = await Dados.ListarAsync(
            CDML.Aplicacao.Analise.RegraDosAtendimentos.SoConvenio(CDML.Aplicacao.Analise.RegraDosAtendimentos.NoPeriodo(Dados.Ler<CDML.Dominio.Recepcao.Agendamento>(), de, ate))
                .Where(a => a.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Atendido)
                .GroupBy(a => a.ConvenioId!.Value)
                .Select(g => new { ConvenioId = g.Key, Atendimentos = g.Count(), ComGuia = g.Count(a => a.GuiaId != null) }), ct).ConfigureAwait(false);
        var ids = atendidos.Select(a => a.ConvenioId).ToList();
        var nomes = ids.Count == 0 ? [] : (await Dados.ListarAsync(
            from c in Dados.Ler<ConvenioDeFaturamento>().Where(c => ids.Contains(c.Id))
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            select new { c.Id, p.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
        return IndicadoresDeConvenios.Montar(
            retornos.Select(r => new RetornoDeGuia(r.ConvenioId, r.Nome, r.PrazoDePagamentoEmDias, r.BaixadaEm!.Value, r.RetornoEm!.Value, r.ValorBaixado!.Value, r.ValorGlosado ?? 0m)), de, ate)
            with
            {
                Atendidos = atendidos.Select(a => new AtendidosDoConvenio(a.ConvenioId, nomes.GetValueOrDefault(a.ConvenioId, "Convênio sem cadastro"), a.Atendimentos, a.ComGuia))
                    .OrderByDescending(a => a.Atendimentos).ThenBy(a => a.Nome, StringComparer.Ordinal).ToList(),
            };
    }

    /// <summary>O verbo da trilha quando a glosa é dada como perda (o mesmo que o ServicoDeGuias grava).</summary>
    public const string AcaoDePerda = "guia.perda";

    /// <summary>O verbo da trilha quando a autorização é informada pela fila de Autorizações.</summary>
    public const string AcaoDeAutorizacao = "guia.autorizacao";

    private async Task<Dictionary<Guid, (ConvenioDeFaturamento Convenio, string Nome)>> ConveniosDasGuiasAsync(List<Guia> guias, CancellationToken ct)
    {
        var ids = guias.Select(g => g.ConvenioId).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var lista = await Dados.ListarAsync(
            from c in Dados.Ler<ConvenioDeFaturamento>()
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            where ids.Contains(c.Id)
            select new { C = c, p.Nome }, ct).ConfigureAwait(false);
        return lista.ToDictionary(x => x.C.Id, x => (x.C, x.Nome));
    }

    private static ItemDeConvenio ParaItem(ConvenioDeFaturamento c, string nome, string categoria, int vigentes, int naoBaixadas) =>
        new(c.Id, c.ContraparteId, nome, c.RegistroAns, c.VersaoTiss, c.PrazoDeRecursoEmDias, c.CodigoDaClinicaNaOperadora, c.Situacao, c.EncerradoEm, c.PrazoDeEnvioEmDias, c.PrazoDePagamentoEmDias, c.ExigeAutorizacao,
            c.ProcedimentosQueExigemAutorizacao, c.CategoriaDeReceitaId, categoria, vigentes, naoBaixadas, c.EhOperadoraAns);

    /// <summary>O filtro comum da lista e dos totais (sem a situação).</summary>
    private IQueryable<GuiaNaLista> Filtrar(FiltroDeGuias filtro)
    {
        var hoje = Hoje;
        var q =
            from g in Dados.Ler<Guia>()
            join c in Dados.Ler<ConvenioDeFaturamento>() on g.ConvenioId equals c.Id
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            select new GuiaNaLista
            {
                Id = g.Id,
                Numero = g.Numero,
                Tipo = g.Tipo,
                ConvenioId = g.ConvenioId,
                Convenio = p.Nome,
                Paciente = g.PacienteNome,
                Carteirinha = g.Carteirinha,
                DataDoAtendimento = g.DataDoAtendimento,
                Competencia = g.Competencia,
                Valor = g.ValorBaixado ?? g.Itens.Sum(i => (i.ValorUnitario ?? 0m) * i.Quantidade),
                Situacao = g.Situacao,
                NumeroNoPortal = g.NumeroNoPortal,
                BaixadaEm = g.BaixadaEm,
                PrazoDeEnvio = c.PrazoDeEnvioEmDias,
            };
        if (filtro.ConvenioId is { } convenio)
        {
            q = q.Where(g => g.ConvenioId == convenio);
        }

        if (filtro.Tipo is { } tipo)
        {
            q = q.Where(g => g.Tipo == tipo);
        }

        if (filtro.Competencia is { } competencia)
        {
            var mes = new DateOnly(competencia.Year, competencia.Month, 1);
            q = q.Where(g => g.Competencia == mes);
        }

        if (filtro.AtendimentoDe is { } de)
        {
            q = q.Where(g => g.DataDoAtendimento >= de);
        }

        if (filtro.AtendimentoAte is { } ate)
        {
            q = q.Where(g => g.DataDoAtendimento <= ate);
        }

        if (filtro.BaixadaDe is { } baixadaDe)
        {
            q = q.Where(g => g.BaixadaEm != null && g.BaixadaEm >= baixadaDe);
        }

        if (filtro.BaixadaAte is { } baixadaAte)
        {
            q = q.Where(g => g.BaixadaEm != null && g.BaixadaEm <= baixadaAte);
        }

        if (filtro.SoComPrazoDeEnvioVencido)
        {
            q = q.Where(g => (g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta) && g.DataDoAtendimento.AddDays(g.PrazoDeEnvio) < hoje);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var termo = filtro.Busca.Trim().ToUpperInvariant();
            var numero = long.TryParse(termo, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1;
            q = q.Where(g => g.Paciente.ToUpper().Contains(termo) || g.Numero == numero || (g.NumeroNoPortal != null && g.NumeroNoPortal.ToUpper().Contains(termo))
                || (g.Carteirinha != null && g.Carteirinha.Contains(termo)));
        }

        return q;
    }
}
