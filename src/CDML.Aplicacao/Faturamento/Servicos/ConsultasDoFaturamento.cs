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
            var prazo = g.DataDoAtendimento.AddDays(g.PrazoDeEnvio);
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

    private static ItemDeConvenio ParaItem(ConvenioDeFaturamento c, string nome, string categoria, int vigentes, int naoBaixadas) =>
        new(c.Id, c.ContraparteId, nome, c.RegistroAns, c.VersaoTiss, c.PrazoDeRecursoEmDias, c.CodigoDaClinicaNaOperadora, c.Situacao, c.EncerradoEm, c.PrazoDeEnvioEmDias, c.PrazoDePagamentoEmDias, c.ExigeAutorizacao,
            c.ProcedimentosQueExigemAutorizacao, c.CategoriaDeReceitaId, categoria, vigentes, naoBaixadas);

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
