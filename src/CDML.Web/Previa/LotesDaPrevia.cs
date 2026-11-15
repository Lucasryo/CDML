using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>Os lotes fictícios da prévia, guardados enquanto o servidor estiver de pé (a mesma trava das guias).</summary>
public sealed class BancoDosLotesDaPrevia
{
    public List<LoteDeGuias> Lotes { get; } = [];

    public bool Semeado { get; set; }
}

/// <summary>
/// Lotes na prévia, pela regra de verdade (MontagemDoLote, LoteDeGuias e o gerador TISS de verdade, com XSD). Semente: o lote 1
/// do Convênio Fictício A (guia 146) já entregue, o lote 1 da Operadora Exemplo (guia 152) gerado e aguardando entrega; as
/// guias 147, 149 e 150 continuam baixadas sem lote. CNES e CNPJ fictícios, da prévia (Integrações › Dados da clínica).
/// </summary>
public sealed class LotesDaPrevia(BancoDasGuiasDaPrevia b, BancoDosLotesDaPrevia l, BancoDaPrevia clinica, IGeradorDeLoteTiss gerador, IUsuarioAtual usuario, IRelogio relogio)
    : ILotesNaTela
{
    public async Task<PainelDosLotes> LerAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            Semear();
            var c = Clinica();
            var grupos = SemLote().GroupBy(g => (g.ConvenioId, g.Competencia, g.Tipo)).Select(x =>
            {
                var cv = b.ConvenioDe(x.Key.ConvenioId);
                return new GrupoSemLote(cv.Convenio.Id, cv.Nome, x.Key.Competencia, x.Key.Tipo, x.Count(), x.Sum(g => g.ValorBaixado ?? 0m), MontagemDoLote.QuantosLotes(x.Count()),
                    MontagemDoLote.Impedimento(c, cv.Convenio, cv.Nome));
            }).OrderBy(x => x.Convenio, StringComparer.Ordinal).ThenBy(x => x.Competencia).ThenBy(x => x.Tipo).ToList();
            var lotes = l.Lotes.OrderByDescending(x => x.GeradoEm).Select(NaLista).ToList();
            var hoje = relogio.Hoje;
            bool NoMes(DateOnly d) => d.Year == hoje.Year && d.Month == hoje.Month;
            var vivos = lotes.Where(x => x.Situacao != SituacaoDoLote.Cancelado).ToList();
            var aguardando = vivos.Where(x => x.Situacao == SituacaoDoLote.Gerado).ToList();
            return new PainelDosLotes(MontagemDoLote.ImpedimentoDaClinica(c), grupos, lotes,
                new ResumoDosLotes(grupos.Sum(g => g.Guias), grupos.Sum(g => g.Valor), vivos.Count(x => NoMes(DiaEmBrasilia.De(x.GeradoEm))),
                    vivos.Count(x => x.EntregueEm is { } e && NoMes(e)), aguardando.Count, aguardando.Sum(x => x.Valor)));
        }
    }

    public async Task<DetalheDoLote?> DetalharAsync(Guid loteId, CancellationToken ct = default)
    {
        await Task.Delay(20, ct);
        lock (b.Trava)
        {
            Semear();
            if (l.Lotes.FirstOrDefault(x => x.Id == loteId) is not { } lote) return null;
            return new DetalheDoLote(NaLista(lote), lote.Guias.OrderBy(x => x.NumeroDaGuia).Select(x =>
            {
                var g = b.Guias.First(g => g.Id == x.GuiaId);
                return new GuiaNoLote(g.Id, x.NumeroDaGuia, g.PacienteNome, g.DataDoAtendimento, g.NumeroNoPortal, x.Valor);
            }).ToList());
        }
    }

    public Task<Contratos.ArquivoGerado?> ArquivoAsync(Guid loteId, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            Semear();
            var lote = l.Lotes.FirstOrDefault(x => x.Id == loteId);
            return Task.FromResult(lote is null ? null : new Contratos.ArquivoGerado(lote.NomeDoArquivo, "application/xml", lote.Arquivo));
        }
    }

    public async Task<ResultadoDaGeracaoDeLotes> GerarAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            Semear();
            var c = Clinica();
            if (MontagemDoLote.ImpedimentoDaClinica(c) is { } falta) return new(false, falta, []);
            var guias = SemLote().Where(g => pedidos.Count == 0 || pedidos.Any(p => p.ConvenioId == g.ConvenioId && p.Competencia == g.Competencia && p.Tipo == g.Tipo)).ToList();
            if (guias.Count == 0) return new(false, "Não há guia baixada sem lote para gerar.", []);
            try
            {
                var (gerados, falhas) = Gerar(guias, c, relogio.Agora);
                if (falhas.Count > 0) return LotesSobreOMotor.Geracao(Resultado.Falha<LotesGerados>(string.Join('\n', falhas.Prepend("Nenhum lote foi gerado: corrija antes."))));
                l.Lotes.AddRange(gerados);
                return LotesSobreOMotor.Geracao(Resultado.Ok(new LotesGerados(gerados.Select(NaLista).ToList())));
            }
            catch (RegraVioladaException e)
            {
                return new(false, e.Message, []);
            }
        }
    }

    public async Task<ResultadoDaAcao> RegistrarEntregaAsync(Guid loteId, DateOnly? data, string? protocolo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return Fazer(loteId, lote => lote.RegistrarEntrega(data, protocolo, relogio.Hoje, Autor(), relogio.Agora), LotesSobreOMotor.FraseDaEntrega);
    }

    public async Task<ResultadoDaAcao> CancelarAsync(Guid loteId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return Fazer(loteId, lote => lote.Cancelar(motivo, Autor(), relogio.Agora), LotesSobreOMotor.FraseDoCancelamento);
    }

    private ResultadoDaAcao Fazer(Guid loteId, Action<LoteDeGuias> acao, string feito)
    {
        lock (b.Trava)
        {
            Semear();
            if (l.Lotes.FirstOrDefault(x => x.Id == loteId) is not { } lote) return ResultadoDaAcao.Recusado("Lote não encontrado: recarregue a tela.");
            try
            {
                acao(lote);
                return ResultadoDaAcao.Feito(feito);
            }
            catch (RegraVioladaException e) when (e.Campo is { } campo && campo != "lote")
            {
                return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [char.ToUpperInvariant(campo[0]) + campo[1..]] = e.Message });
            }
            catch (RegraVioladaException e)
            {
                return ResultadoDaAcao.Recusado(e.Message);
            }
        }
    }

    private Autor Autor() => new(usuario.Id, usuario.Nome);

    private ClinicaParaTiss Clinica()
    {
        lock (clinica.Trava)
            return new ClinicaParaTiss(clinica.Clinica.RazaoSocial ?? clinica.Clinica.NomeDeExibicao, clinica.Clinica.Cnpj, clinica.Clinica.Cnes);
    }

    private IEnumerable<Guia> SemLote()
    {
        var emLote = l.Lotes.SelectMany(x => x.Guias).Where(x => x.CanceladaEm is null).Select(x => x.GuiaId).ToHashSet();
        return b.Guias.Where(g => g.Situacao == SituacaoDaGuia.Baixada && !emLote.Contains(g.Id));
    }

    /// <summary>Os lotes das guias, pela mesma montagem do serviço. Chamar com a trava.</summary>
    private (List<LoteDeGuias> Lotes, List<string> Falhas) Gerar(IEnumerable<Guia> guias, ClinicaParaTiss c, DateTimeOffset agora, Autor? autor = null)
    {
        var gerados = new List<LoteDeGuias>();
        var falhas = new List<string>();
        var sequencial = l.Lotes.Select(x => x.Sequencial).DefaultIfEmpty(0).Max();
        foreach (var grupo in guias.GroupBy(g => (g.ConvenioId, g.Competencia, g.Tipo)))
        {
            var cv = b.ConvenioDe(grupo.Key.ConvenioId);
            if (MontagemDoLote.Identificacao(c, cv.Convenio) is not { } id)
            {
                falhas.Add(MontagemDoLote.Impedimento(c, cv.Convenio, cv.Nome)!);
                continue;
            }

            var prestador = new PrestadorTiss(id, c.Nome!, c.Cnes!);
            foreach (var parte in MontagemDoLote.Partir(grupo))
            {
                var numero = l.Lotes.Concat(gerados).Where(x => x.ConvenioId == cv.Convenio.Id).Select(x => x.Numero).DefaultIfEmpty(0).Max() + 1;
                sequencial++;
                var (paraTiss, naoTraduzidas) = MontagemDoLote.ParaTiss(numero, sequencial, agora, prestador, new OperadoraTiss(cv.Convenio.RegistroAns, cv.Nome), grupo.Key.Tipo, parte);
                if (paraTiss is null) { falhas.AddRange(naoTraduzidas); continue; }
                var arquivo = gerador.Gerar(paraTiss);
                if (!arquivo.Valido) { falhas.AddRange(MontagemDoLote.Frases(arquivo.Falhas, parte).Select(f => $"{cv.Nome}: {f}")); continue; }
                gerados.Add(LoteDeGuias.Gerar(cv.Convenio.Id, numero, sequencial, grupo.Key.Competencia, grupo.Key.Tipo, parte,
                    new ArquivoDoLote(arquivo.Versao, arquivo.NomeDoArquivo, arquivo.Hash, arquivo.Arquivo), autor ?? Autor(), agora));
            }
        }

        return (gerados, falhas);
    }

    /// <summary>A semente: o lote do Convênio Fictício A já entregue e o da Operadora Exemplo aguardando. Chamar com a trava.</summary>
    private void Semear()
    {
        if (l.Semeado) return;
        l.Semeado = true;
        // Os lotes da semente foram gerados "antes", com os dados fictícios da prévia, mesmo que o CNES seja apagado agora.
        var c = new ClinicaParaTiss("Clínica CDML", "12.ABC.345/01DE-35", "9999999");
        var agora = relogio.Agora;
        var secretaria = new Autor(null, "Camila Rodrigues");
        Guia Guia(long numero) => b.Guias.First(g => g.Numero == numero);
        var (entregue, _) = Gerar([Guia(146)], c, agora.AddDays(-25), secretaria);
        foreach (var lote in entregue) lote.RegistrarEntrega(relogio.Hoje.AddDays(-24), "PRT-2026-000184", relogio.Hoje, secretaria, agora.AddDays(-24));
        l.Lotes.AddRange(entregue);
        l.Lotes.AddRange(Gerar([Guia(152)], c, agora.AddDays(-6), secretaria).Lotes);
    }

    private LoteNaLista NaLista(LoteDeGuias x) => new(x.Id, x.Numero, x.ConvenioId, b.ConvenioDe(x.ConvenioId).Nome, x.Competencia, x.Tipo, x.Quantidade, x.ValorTotal, x.Situacao,
        x.GeradoEm, x.GeradoPorNome, x.NomeDoArquivo, x.Hash, x.EntregueEm, x.Protocolo, x.EntregaRegistradaPorNome, x.CanceladoEm, x.CanceladoPorNome, x.MotivoDoCancelamento);
}
