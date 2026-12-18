using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>A auditoria da prévia: as guias fictícias pela conferência e pelo agrupamento de verdade (AuditoriaDasGuias).</summary>
public sealed class AuditoriaDaPrevia(BancoDasGuiasDaPrevia b) : IAuditoriaNaTela
{
    public async Task<ResultadoDaAuditoria> LerAsync(CancellationToken ct = default)
    {
        await Task.Delay(20, ct);
        lock (b.Trava)
        {
            return AuditoriaDasGuias.Montar(b.Guias.Where(g => g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta).OrderBy(g => g.Numero).Select(g =>
            {
                b.Precificar(g);
                var cv = b.ConvenioDe(g.ConvenioId);
                return new GuiaConferida(g.Id, g.Numero, g.PacienteNome, g.DataDoAtendimento, g.ConvenioId, cv.Nome, g.Valor, g.Situacao, Conferencia.Detalhadas(g, cv.Convenio, b.Hoje), b.Avisos(g));
            }).ToList());
        }
    }
}

/// <summary>
/// Os Indicadores da prévia. Glosa e prazo real saem das guias fictícias pela regra de verdade (IndicadoresDeConvenios); o
/// que entrou é fictício como no Início (80 % do previsto de cada dia). A meta
/// é a de <see cref="MetasDaPrevia"/>, pelo cálculo de verdade (CalculoDaMeta, FatiasDaMeta).
/// </summary>
public sealed class IndicadoresDaPrevia(BancoDaPrevia b, BancoDasGuiasDaPrevia guias, IUsuarioAtual usuario, IRelogio relogio,
    MetasDaPrevia metas, ICalendarioDeDiasUteis? calendario = null) : IIndicadoresNaTela
{
    public async Task<MetaDoPeriodo> MetaParaDefinirAsync(TipoDeMeta tipo, CancellationToken ct = default)
    {
        await Task.Delay(20, ct);
        return metas.DoPeriodo(tipo, relogio.Hoje);
    }

    /// <summary>A mesma regra do motor (RegraDoAvisoDeMeta), sobre as metas da prévia; só para quem pode definir.</summary>
    public Task<IReadOnlyList<MetaQueFalta>> MetasQueFaltamAsync(CancellationToken ct = default) =>
        Task.FromResult(usuario.Pode(PermissoesDaAnalise.DefinirMeta) ? metas.QueFaltam() : (IReadOnlyList<MetaQueFalta>)[]);

    public async Task<ResultadoDaAcao> DefinirMetaAsync(TipoDeMeta tipo, decimal? valor, string? motivo, CancellationToken ct = default)
    {
        await Task.Delay(120, ct);
        if (valor is null) return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Valor"] = "Informe a meta em reais, maior que zero." });
        try
        {
            metas.Definir(tipo, valor.Value, motivo, new CDML.Dominio.Financeiro.Autor(usuario.Id, usuario.Nome), relogio.Agora);
            return ResultadoDaAcao.Feito(tipo == TipoDeMeta.Mensal ? "Meta do mês salva." : "Meta da semana salva.");
        }
        catch (CDML.Dominio.Financeiro.RegraVioladaException e)
        {
            var campo = e.Campo is { Length: > 0 } c ? char.ToUpperInvariant(c[0]) + c[1..] : "Valor";
            return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = e.Message });
        }
    }

    private Dictionary<DateOnly, decimal> ReceitaPorDia()
    {
        lock (b.Trava)
        {
            return b.Titulos.Where(t => t.Vencimento <= b.Hoje).GroupBy(t => t.Vencimento).ToDictionary(d => d.Key, d => Math.Round(d.Sum(t => t.Valor) * 0.8m, 2));
        }
    }

    public async Task<IndicadoresNaTela> LerAsync(PeriodoDaAnalise periodo, CancellationToken ct = default)
    {
        var i = IntervaloDaAnalise.De(periodo, relogio.Hoje);
        EntradasDoPeriodo? entradas = null;
        var veOParticular = false;
        if (usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            lock (b.Trava)
            {
                decimal Entrou(DateOnly de, DateOnly ate) => b.Titulos.Where(t => t.Vencimento >= de && t.Vencimento <= ate).GroupBy(t => t.Vencimento).Sum(d => Math.Round(d.Sum(t => t.Valor) * 0.8m, 2));
                entradas = new EntradasDoPeriodo(Entrou(i.Inicio, i.Fim), Entrou(i.AnteriorInicio, i.AnteriorAteOMesmoPonto));
            }
            veOParticular = true;   // v115: sem atraso de paciente (o paciente paga no ato); quem vê o financeiro vê a aba Atendimentos
        }

        IndicadoresDosConvenios? convenios = null;
        decimal? glosaAntes = null;
        if (usuario.Pode(PermissoesDoFaturamento.Ver))
        {
            lock (guias.Trava)
            {
                IndicadoresDosConvenios Ler(DateOnly de, DateOnly ate) => IndicadoresDeConvenios.Montar(
                    guias.Guias.Where(g => g.Situacao != SituacaoDaGuia.Cancelada && g.RetornoEm is { } r && r >= de && r <= ate && g.BaixadaEm is not null && g.ValorBaixado is not null)
                        .Select(g => new RetornoDeGuia(g.ConvenioId, guias.ConvenioDe(g.ConvenioId).Nome, guias.ConvenioDe(g.ConvenioId).Convenio.PrazoDePagamentoEmDias, g.BaixadaEm!.Value, g.RetornoEm!.Value,
                            g.ValorBaixado!.Value, g.ValorGlosado ?? 0m)), de, ate);
                // v122 (A29): na prévia, o atendimento de convênio é a guia fictícia do dia (com guia, então).
                convenios = Ler(i.Inicio, i.Fim) with
                {
                    Atendidos = guias.Guias.Where(g => g.Situacao != SituacaoDaGuia.Cancelada && g.DataDoAtendimento >= i.Inicio && g.DataDoAtendimento <= i.Fim)
                        .GroupBy(g => g.ConvenioId).Select(x => new AtendidosDoConvenio(x.Key, guias.ConvenioDe(x.Key).Nome, x.Count(), x.Count()))
                        .OrderByDescending(a => a.Atendimentos).ThenBy(a => a.Nome, StringComparer.Ordinal).ToList(),
                };
                glosaAntes = Ler(i.AnteriorInicio, i.AnteriorFim).PercentualDeGlosa;
            }
        }

        ReceitaSobreAMeta? meta = null;
        IReadOnlyList<FatiaDaMeta>? contraAMeta = null;
        if (usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            var porDia = ReceitaPorDia();
            if (Ligacoes.IndicadoresSobreOMotor.TipoDoCartao(periodo) is { } tipo)
            {
                var m = metas.DoPeriodo(tipo, relogio.Hoje);
                var realizado = porDia.Where(d => d.Key >= m.Inicio && d.Key <= m.Fim).Sum(d => d.Value);
                meta = new ReceitaSobreAMeta(m, realizado, m.Valor is { } v ? CalculoDaMeta.Calcular(v, realizado, m.Inicio, m.Fim, relogio.Hoje, calendario ?? SoDiasDeSemana.Instancia) : null);
            }

            contraAMeta = FatiasDaMeta.Montar(periodo, relogio.Hoje, porDia, metas.Valores(), calendario ?? SoDiasDeSemana.Instancia);
        }

        return new IndicadoresNaTela(i, entradas, veOParticular, convenios, glosaAntes, meta, contraAMeta, usuario.Pode(PermissoesDaAnalise.DefinirMeta));
    }
}
