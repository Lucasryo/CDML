using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Web.Contratos;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A auditoria das guias sobre IConsultasDoFaturamento: só repasse.</summary>
public sealed class AuditoriaSobreOMotor(IConsultasDoFaturamento consultas) : IAuditoriaNaTela
{
    public Task<ResultadoDaAuditoria> LerAsync(CancellationToken ct = default) => consultas.AuditarGuiasAsync(ct);
}

/// <summary>
/// Os Indicadores sobre o motor: o que entrou vem da série do painel (ILeiturasDoPainel), glosa e prazo real vêm de IConsultasDoFaturamento. Nenhuma conta
/// é feita aqui: só se escolhe o intervalo (IntervaloDaAnalise) e se junta. Bloco sem permissão vem nulo. A meta de receita vem
/// pronta de IServicoDeMetas (CalculoDaMeta, FatiasDaMeta).
/// </summary>
public sealed class IndicadoresSobreOMotor(ILeiturasDoPainel leituras, IConsultasDoFaturamento faturamento, IUsuarioAtual usuario, IRelogio relogio,
    IServicoDeMetas? metas = null) : IIndicadoresNaTela
{
    /// <summary>O tipo de meta que o período dos Indicadores mostra no cartão: Semana → semanal, Mês → mensal; Trimestre e Ano, nenhum.</summary>
    public static TipoDeMeta? TipoDoCartao(PeriodoDaAnalise periodo) => periodo switch
    {
        PeriodoDaAnalise.Semana => TipoDeMeta.Semanal,
        PeriodoDaAnalise.Mes => TipoDeMeta.Mensal,
        _ => null
    };

    public Task<MetaDoPeriodo> MetaParaDefinirAsync(TipoDeMeta tipo, CancellationToken ct = default) =>
        Metas.MetaDoPeriodoAsync(tipo, relogio.Hoje, ct);

    public async Task<ResultadoDaAcao> DefinirMetaAsync(TipoDeMeta tipo, decimal? valor, string? motivo, CancellationToken ct = default)
    {
        if (Traducao.Faltando((valor is null, "Valor", "Informe a meta em reais, maior que zero.")) is { } falta) return falta;
        var r = await Metas.DefinirAsync(new NovaMetaDeReceita(tipo, relogio.Hoje, valor!.Value, motivo), ct);
        return Traducao.Acao(r, tipo == TipoDeMeta.Mensal ? "Meta do mês salva." : "Meta da semana salva.");
    }

    public async Task<IReadOnlyList<MetaQueFalta>> MetasQueFaltamAsync(CancellationToken ct = default) =>
        metas is null ? [] : await metas.MetasQueFaltamAsync(ct);

    private IServicoDeMetas Metas => metas ?? throw new InvalidOperationException("A meta de receita pede AddAnalise() no registro.");

    public async Task<IndicadoresNaTela> LerAsync(PeriodoDaAnalise periodo, CancellationToken ct = default)
    {
        var i = IntervaloDaAnalise.De(periodo, relogio.Hoje);
        EntradasDoPeriodo? entradas = null;
        ParticularEmAtraso? particular = null;
        if (usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            var agora = await leituras.SerieAsync(i.Inicio, i.Fim, ct);
            var antes = await leituras.SerieAsync(i.AnteriorInicio, i.AnteriorAteOMesmoPonto, ct);
            entradas = new EntradasDoPeriodo(agora.TotalRecebido, antes.TotalRecebido);
            // v115 (dono, 06/12/2026): o paciente paga no ato; não há "particular em atraso". O bloco fica vazio só para dizer que quem vê o
            // financeiro vê as abas de particular (Atendimentos); nenhuma tela mostra atraso de paciente.
            particular = new ParticularEmAtraso(0m, 0, []);
        }

        IndicadoresDosConvenios? convenios = null;
        decimal? glosaAntes = null;
        if (usuario.Pode(PermissoesDoFaturamento.Ver))
        {
            convenios = await faturamento.IndicadoresDosConveniosAsync(i.Inicio, i.Fim, ct);
            glosaAntes = (await faturamento.IndicadoresDosConveniosAsync(i.AnteriorInicio, i.AnteriorFim, ct)).PercentualDeGlosa;
        }

        ReceitaSobreAMeta? meta = null;
        IReadOnlyList<FatiaDaMeta>? contraAMeta = null;
        if (metas is not null && usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            if (TipoDoCartao(periodo) is { } tipo) meta = await metas.ReceitaSobreAMetaAsync(tipo, ct);
            contraAMeta = await metas.RealizadoContraAMetaAsync(periodo, ct);
        }

        return new IndicadoresNaTela(i, entradas, particular, convenios, glosaAntes, meta, contraAMeta, metas is not null && usuario.Pode(PermissoesDaAnalise.DefinirMeta));
    }
}
