using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using R = CDML.Dominio.Cobranca;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A auditoria das guias sobre IConsultasDoFaturamento: só repasse.</summary>
public sealed class AuditoriaSobreOMotor(IConsultasDoFaturamento consultas) : IAuditoriaNaTela
{
    public Task<ResultadoDaAuditoria> LerAsync(CancellationToken ct = default) => consultas.AuditarGuiasAsync(ct);
}

/// <summary>
/// Os Indicadores sobre o motor: o que entrou vem da série do painel (ILeiturasDoPainel), o particular em atraso vem da régua
/// (ConsultasDaCobranca, a mesma leitura da tela da régua) e glosa e prazo real vêm de IConsultasDoFaturamento. Nenhuma conta
/// é feita aqui: só se escolhe o intervalo (IntervaloDaAnalise) e se junta. Bloco sem permissão vem nulo.
/// </summary>
public sealed class IndicadoresSobreOMotor(ILeiturasDoPainel leituras, ConsultasDaCobranca cobranca, IConsultasDoFaturamento faturamento, IUsuarioAtual usuario, IRelogio relogio) : IIndicadoresNaTela
{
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
            var p = await cobranca.InadimplenciaAsync(R.OrigemDoTitulo.Particular, null, ct);
            particular = new ParticularEmAtraso(p.Total, p.Devedores, p.Faixas.Select(f => new T.FaixaDeAtraso(f.Nome, f.Devedores, f.Parcelas, f.Valor)).ToList());
        }

        IndicadoresDosConvenios? convenios = null;
        decimal? glosaAntes = null;
        if (usuario.Pode(PermissoesDoFaturamento.Ver))
        {
            convenios = await faturamento.IndicadoresDosConveniosAsync(i.Inicio, i.Fim, ct);
            glosaAntes = (await faturamento.IndicadoresDosConveniosAsync(i.AnteriorInicio, i.AnteriorFim, ct)).PercentualDeGlosa;
        }

        return new IndicadoresNaTela(i, entradas, particular, convenios, glosaAntes);
    }
}
