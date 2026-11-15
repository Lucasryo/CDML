using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// Lotes de guias para os convênios (docs/decisoes/lote-de-guias.md). Junta as guias JÁ BAIXADAS de um convênio, competência
/// e tipo num arquivo XML TISS, valida contra os XSD oficiais e grava o lote, o arquivo e a trilha no mesmo salvamento.
/// Não mexe no recebível (ele nasceu na baixa) nem envia nada: a pessoa entrega o arquivo no portal e registra a entrega.
/// </summary>
public sealed class ServicoDeLotes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IGeradorDeLoteTiss gerador)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeLotes
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>A competência como a pessoa lê ("outubro de 2026").</summary>
    public static string Competencia(DateOnly competencia) => GuardiaoDoPeriodo.NomeDoMes(competencia.Year, competencia.Month).ToLower(PtBr);

    public static string Tipo(TipoDeGuia tipo) => tipo == TipoDeGuia.Consulta ? "consulta" : "SP/SADT";

    // ───────────── Leituras ─────────────

    public async Task<PainelDosLotes> LerAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var clinica = await ClinicaAsync(ct).ConfigureAwait(false);
        var convenios = await ConveniosAsync(ct).ConfigureAwait(false);
        var semLote = await Dados.ListarAsync(GuiasSemLote(Dados.Ler<Guia>())
            .GroupBy(g => new { g.ConvenioId, g.Competencia, g.Tipo })
            .Select(x => new { x.Key.ConvenioId, x.Key.Competencia, x.Key.Tipo, Guias = x.Count(), Valor = x.Sum(g => g.ValorBaixado ?? 0m) }), ct).ConfigureAwait(false);
        var grupos = semLote
            .Select(x => new GrupoSemLote(x.ConvenioId, Nome(convenios, x.ConvenioId), x.Competencia, x.Tipo, x.Guias, x.Valor, MontagemDoLote.QuantosLotes(x.Guias),
                convenios.TryGetValue(x.ConvenioId, out var c) ? MontagemDoLote.Impedimento(clinica, c.Convenio, c.Nome) : "Convênio não encontrado."))
            .OrderBy(x => x.Convenio, StringComparer.Create(PtBr, true)).ThenBy(x => x.Competencia).ThenBy(x => x.Tipo).ToList();

        var lotes = (await Dados.ListarAsync(Dados.Ler<LoteDeGuias>().OrderByDescending(l => l.GeradoEm).Select(Projecao), ct).ConfigureAwait(false))
            .Select(l => NaLista(l, convenios)).ToList();

        var hoje = Hoje;
        var mes = (hoje.Year, hoje.Month);
        bool NoMes(DateOnly d) => (d.Year, d.Month) == mes;
        var vivos = lotes.Where(l => l.Situacao != SituacaoDoLote.Cancelado).ToList();
        var aguardando = vivos.Where(l => l.Situacao == SituacaoDoLote.Gerado).ToList();
        var resumo = new ResumoDosLotes(grupos.Sum(g => g.Guias), grupos.Sum(g => g.Valor), vivos.Count(l => NoMes(DiaEmBrasilia.De(l.GeradoEm))),
            vivos.Count(l => l.EntregueEm is { } e && NoMes(e)), aguardando.Count, aguardando.Sum(l => l.Valor));
        return new PainelDosLotes(MontagemDoLote.ImpedimentoDaClinica(clinica), grupos, lotes, resumo);
    }

    public async Task<DetalheDoLote?> DetalharAsync(Guid loteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var lote = await Dados.PrimeiroAsync(Dados.Ler<LoteDeGuias>().Where(l => l.Id == loteId).Select(Projecao), ct).ConfigureAwait(false);
        if (lote is null) return null;
        var convenios = await ConveniosAsync(ct).ConfigureAwait(false);
        var guias = await Dados.ListarAsync(
            from x in Dados.Ler<GuiaDoLote>()
            join g in Dados.Ler<Guia>() on x.GuiaId equals g.Id
            where x.LoteId == loteId
            orderby x.NumeroDaGuia
            select new GuiaNoLote(g.Id, x.NumeroDaGuia, g.PacienteNome, g.DataDoAtendimento, g.NumeroNoPortal, x.Valor), ct).ConfigureAwait(false);
        return new DetalheDoLote(NaLista(lote, convenios), guias);
    }

    public async Task<ArquivoGerado?> ArquivoAsync(Guid loteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var a = await Dados.PrimeiroAsync(Dados.Ler<LoteDeGuias>().Where(l => l.Id == loteId).Select(l => new { l.NomeDoArquivo, l.Arquivo }), ct).ConfigureAwait(false);
        return a is null ? null : new ArquivoGerado(a.NomeDoArquivo, "application/xml", a.Arquivo);
    }

    // ───────────── Atos ─────────────

    public Task<Resultado<LotesGerados>> GerarAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedidos);
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await GerarUmaVezAsync(pedidos, ct).ConfigureAwait(false);
                }
                catch (RegistroRepetidoException e) when (tentativa < 3 && e.Indice?.Contains("GuiaUmaVez", StringComparison.Ordinal) != true)
                {
                    // Outro envio pegou o mesmo número de lote no mesmo instante: tenta de novo com o próximo.
                    Dados.Descartar();
                }
            }
        }, ct);

    public Task<Resultado> RegistrarEntregaAsync(Guid loteId, DateOnly? data, string? protocolo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            var lote = await ObterAsync(Dados.Consultar<LoteDeGuias>().Where(l => l.Id == loteId), "Lote não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            lote.RegistrarEntrega(data, protocolo, Hoje, Autor, Agora);
            var nome = await NomeDoConvenioAsync(lote.ConvenioId, ct).ConfigureAwait(false);
            Auditar("lote.entregue", nameof(LoteDeGuias), lote.Id,
                $"Lote {lote.Numero} de {nome} entregue no portal em {lote.EntregueEm:dd/MM/yyyy}, protocolo {lote.Protocolo}: {Plural.Contagem(lote.Quantidade, "guia", "guias")}, {Moeda(lote.ValorTotal)}");
            await SalvarOuExplicarAsync(loteId, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> CancelarAsync(Guid loteId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            var lote = await ObterAsync(Dados.Consultar<LoteDeGuias>().Where(l => l.Id == loteId), "Lote não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            lote.Cancelar(motivo, Autor, Agora);
            var nome = await NomeDoConvenioAsync(lote.ConvenioId, ct).ConfigureAwait(false);
            Auditar("lote.cancelado", nameof(LoteDeGuias), lote.Id,
                $"Lote {lote.Numero} de {nome} cancelado antes da entrega: {Plural.Contagem(lote.Quantidade, "guia volta", "guias voltam")} a poder entrar em outro lote",
                lote.MotivoDoCancelamento);
            await SalvarOuExplicarAsync(loteId, ct).ConfigureAwait(false);
        }, ct);

    protected override string FraseDeRepetido(string? indice) =>
        indice?.Contains("GuiaUmaVez", StringComparison.Ordinal) == true || indice?.Contains("LotesDeGuias", StringComparison.Ordinal) == true
            ? "Estas guias já entraram em lote agora há pouco (clique repetido, ou outra pessoa gerou). Recarregue a tela e confira os lotes."
            : base.FraseDeRepetido(indice);

    // ───────────── Peças ─────────────

    private async Task<LotesGerados> GerarUmaVezAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct)
    {
        var clinica = await ClinicaAsync(ct).ConfigureAwait(false);
        if (MontagemDoLote.ImpedimentoDaClinica(clinica) is { } falta)
        {
            throw new RegraVioladaException(falta, string.IsNullOrWhiteSpace(clinica.Cnes) ? "cnes" : "clinica");
        }

        var guias = await Dados.ListarAsync(GuiasSemLote(Dados.Ler<Guia>()), ct).ConfigureAwait(false);
        var escolhidas = pedidos.Count == 0
            ? guias
            : guias.Where(g => pedidos.Any(p => p.ConvenioId == g.ConvenioId && p.Competencia == new DateOnly(g.Competencia.Year, g.Competencia.Month, 1) && p.Tipo == g.Tipo)).ToList();
        if (escolhidas.Count == 0)
        {
            throw new RegraVioladaException("Não há guia baixada sem lote para gerar: as guias deste convênio e competência já estão em lote, ou ainda não foram baixadas.", "guias");
        }

        var convenios = await ConveniosAsync(ct).ConfigureAwait(false);
        var ultimos = (await Dados.ListarAsync(Dados.Ler<LoteDeGuias>().GroupBy(l => l.ConvenioId).Select(x => new { ConvenioId = x.Key, Numero = x.Max(l => l.Numero) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.ConvenioId, x => x.Numero);
        var sequencial = await Dados.PrimeiroAsync(Dados.Ler<LoteDeGuias>().OrderByDescending(l => l.Sequencial).Select(l => (long?)l.Sequencial), ct).ConfigureAwait(false) ?? 0;

        var falhas = new List<string>();
        var gerados = new List<LoteDeGuias>();
        foreach (var grupo in escolhidas.GroupBy(g => (g.ConvenioId, g.Competencia, g.Tipo)).OrderBy(x => x.Key.ConvenioId).ThenBy(x => x.Key.Competencia).ThenBy(x => x.Key.Tipo))
        {
            var (convenioId, competencia, tipo) = grupo.Key;
            if (!convenios.TryGetValue(convenioId, out var cv))
            {
                falhas.Add($"Convênio das guias {string.Join(", ", grupo.Select(g => g.Numero))} não encontrado.");
                continue;
            }

            var identificacao = MontagemDoLote.Identificacao(clinica, cv.Convenio);
            if (identificacao is null)
            {
                falhas.Add(MontagemDoLote.Impedimento(clinica, cv.Convenio, cv.Nome)!);
                continue;
            }

            var prestador = new PrestadorTiss(identificacao, clinica.Nome!.Trim(), clinica.Cnes!.Trim());
            var operadora = new OperadoraTiss(cv.Convenio.RegistroAns, cv.Nome);
            foreach (var parte in MontagemDoLote.Partir(grupo))
            {
                var numero = ultimos[convenioId] = ultimos.GetValueOrDefault(convenioId) + 1;
                sequencial++;
                var (paraTiss, naoTraduzidas) = MontagemDoLote.ParaTiss(numero, sequencial, Agora, prestador, operadora, tipo, parte);
                if (paraTiss is null)
                {
                    falhas.AddRange(naoTraduzidas.Select(f => $"{cv.Nome}: {f}"));
                    continue;
                }

                var arquivo = gerador.Gerar(paraTiss);
                if (!arquivo.Valido)
                {
                    falhas.AddRange(MontagemDoLote.Frases(arquivo.Falhas, parte).Select(f => $"{cv.Nome}: {f}"));
                    continue;
                }

                gerados.Add(LoteDeGuias.Gerar(convenioId, numero, sequencial, competencia, tipo, parte, new ArquivoDoLote(arquivo.Versao, arquivo.NomeDoArquivo, arquivo.Hash, arquivo.Arquivo), Autor, Agora));
            }
        }

        if (falhas.Count > 0)
        {
            // Tudo ou nada: com uma falha, nenhum lote é gravado. A primeira linha resume; as outras dizem qual guia e o quê.
            var cabeca = $"Nenhum lote foi gerado: {Plural.Contagem(falhas.Count, "ponto precisa", "pontos precisam")} de correção antes.";
            throw new RegraVioladaException(string.Join('\n', falhas.Prepend(cabeca)), "guias");
        }

        foreach (var lote in gerados)
        {
            Dados.Adicionar(lote);
            var nome = convenios[lote.ConvenioId].Nome;
            Auditar("lote.gerado", nameof(LoteDeGuias), lote.Id,
                $"Lote {lote.Numero} de {nome} gerado ({Competencia(lote.Competencia)}, {Tipo(lote.Tipo)}): {Plural.Contagem(lote.Quantidade, "guia", "guias")}, {Moeda(lote.ValorTotal)}, arquivo {lote.NomeDoArquivo}. Ainda não entregue ao convênio.");
        }

        try
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }
        catch (RegistroRepetidoException e) when (e.Indice?.Contains("GuiaUmaVez", StringComparison.Ordinal) == true)
        {
            // Outro envio gravou lote para as mesmas guias primeiro (duplo clique, duas pessoas): nada deste entrou.
            Dados.Descartar();
            throw new RegraVioladaException(FraseDeRepetido(e.Indice), "guias");
        }

        return new LotesGerados(gerados.Select(l => new LoteNaLista(l.Id, l.Numero, l.ConvenioId, convenios[l.ConvenioId].Nome, l.Competencia, l.Tipo, l.Quantidade, l.ValorTotal,
            l.Situacao, l.GeradoEm, l.GeradoPorNome, l.NomeDoArquivo, l.Hash, null, null, null, null, null, null)).ToList());
    }

    /// <summary>Concorrência na entrega ou no cancelamento: diz o que a outra pessoa fez, em vez de "tente de novo".</summary>
    private async Task SalvarOuExplicarAsync(Guid loteId, CancellationToken ct)
    {
        try
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }
        catch (GravacaoConcorrenteException)
        {
            Dados.Descartar();
            var agora = await Dados.PrimeiroAsync(Dados.Ler<LoteDeGuias>().Where(l => l.Id == loteId), ct).ConfigureAwait(false);
            if (agora is { Situacao: SituacaoDoLote.Cancelado })
            {
                throw new RegraVioladaException($"Este lote já foi cancelado por {agora.CanceladoPorNome}.", "lote");
            }

            if (agora is { Situacao: SituacaoDoLote.Entregue })
            {
                throw new RegraVioladaException($"A entrega deste lote já foi registrada por {agora.EntregaRegistradaPorNome} (protocolo {agora.Protocolo}).", "lote");
            }

            throw;
        }
    }

    /// <summary>Guias baixadas que não estão em nenhum lote que vale (lote cancelado libera a guia).</summary>
    private IQueryable<Guia> GuiasSemLote(IQueryable<Guia> guias) =>
        guias.Where(g => g.Situacao == SituacaoDaGuia.Baixada && !Dados.Ler<GuiaDoLote>().Any(x => x.GuiaId == g.Id && x.CanceladaEm == null));

    private async Task<ClinicaParaTiss> ClinicaAsync(CancellationToken ct)
    {
        var c = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        return new ClinicaParaTiss(c.RazaoSocial ?? c.NomeDaClinica, c.DocumentoDoRecebedor, c.Cnes);
    }

    private async Task<Dictionary<Guid, (ConvenioDeFaturamento Convenio, string Nome)>> ConveniosAsync(CancellationToken ct)
    {
        var lista = await Dados.ListarAsync(
            from c in Dados.Ler<ConvenioDeFaturamento>()
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            select new { C = c, p.Nome }, ct).ConfigureAwait(false);
        return lista.ToDictionary(x => x.C.Id, x => (x.C, x.Nome));
    }

    private async Task<string> NomeDoConvenioAsync(Guid convenioId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(
            from c in Dados.Ler<ConvenioDeFaturamento>()
            join p in Dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            where c.Id == convenioId
            select p.Nome, ct).ConfigureAwait(false) ?? "convênio";

    private static string Nome(Dictionary<Guid, (ConvenioDeFaturamento Convenio, string Nome)> convenios, Guid id) => convenios.TryGetValue(id, out var c) ? c.Nome : "—";

    private static readonly System.Linq.Expressions.Expression<Func<LoteDeGuias, LoteLido>> Projecao = l => new LoteLido(
        l.Id, l.Numero, l.ConvenioId, l.Competencia, l.Tipo, l.Quantidade, l.ValorTotal, l.GeradoEm, l.GeradoPorNome, l.NomeDoArquivo, l.Hash, l.EntregueEm, l.Protocolo,
        l.EntregaRegistradaPorNome, l.CanceladoEm, l.CanceladoPorNome, l.MotivoDoCancelamento);

    private static LoteNaLista NaLista(LoteLido l, Dictionary<Guid, (ConvenioDeFaturamento Convenio, string Nome)> convenios) => new(
        l.Id, l.Numero, l.ConvenioId, Nome(convenios, l.ConvenioId), l.Competencia, l.Tipo, l.Quantidade, l.ValorTotal,
        l.CanceladoEm is not null ? SituacaoDoLote.Cancelado : l.EntregueEm is not null ? SituacaoDoLote.Entregue : SituacaoDoLote.Gerado,
        l.GeradoEm, l.GeradoPorNome, l.NomeDoArquivo, l.Hash, l.EntregueEm, l.Protocolo, l.EntregaRegistradaPorNome, l.CanceladoEm, l.CanceladoPorNome, l.MotivoDoCancelamento);

    /// <summary>O lote lido do banco sem o arquivo (o XML só vem no download).</summary>
    private sealed record LoteLido(Guid Id, long Numero, Guid ConvenioId, DateOnly Competencia, TipoDeGuia Tipo, int Quantidade, decimal ValorTotal, DateTimeOffset GeradoEm,
        string GeradoPorNome, string NomeDoArquivo, string Hash, DateOnly? EntregueEm, string? Protocolo, string? EntregaRegistradaPorNome, DateTimeOffset? CanceladoEm,
        string? CanceladoPorNome, string? MotivoDoCancelamento);
}
