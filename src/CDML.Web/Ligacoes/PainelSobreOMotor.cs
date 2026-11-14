using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Telas;
using CDML.Web.Moldura;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O painel da tela lido de IConsultasDoFinanceiro.ObterPainelAsync.</summary>
public sealed class PainelSobreOMotor(IConsultasDoFinanceiro consultas) : IPainelFinanceiro
{
    public async Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default)
    {
        var p = await consultas.ObterPainelAsync(ct);
        var realizado = new List<decimal>();
        var previsto = new List<decimal>();
        decimal r = 0, pr = 0;
        foreach (var d in p.RecebidoDiaADia.OrderBy(x => x.Dia))
        {
            pr += d.Previsto;
            previsto.Add(pr);
            if (d.Dia > p.Hoje) continue;
            r += d.Realizado;
            realizado.Add(r);
        }
        if (realizado.Count < 2) realizado = [0, r];
        if (previsto.Count < 2) previsto = [0, pr];
        var previstoAteHoje = p.RecebidoDiaADia.Where(x => x.Dia <= p.Hoje).Sum(x => x.Previsto);
        var sem = p.Contas.Count == 0 && p.AReceberVencido.Quantidade == 0 && p.APagarHoje.Quantidade == 0 && p.EntradasNoMes == 0 && p.SaidasNoMes == 0;
        return new(sem,
            new(p.AReceberVencido.Valor, p.AReceberVencido.Quantidade, p.AReceberVencido.MaisAntigo, p.APagarHoje.Valor, p.APagarHoje.Quantidade,
                p.SaldoNasContas, p.ExtratoConferidoAte, p.AReceberHoje.Valor, p.AReceberHoje.Quantidade),
            p.Passo is { } passo ? new ProximoPasso(passo.Frase, null, passo.RotuloDoBotao, Destino(passo.Tipo).Endereco is { Length: > 0 } e ? e : null)
                : p.ProximoPasso is null ? null : new ProximoPasso(p.ProximoPasso, null, null, null),
            p.Pendencias.Select(Pendencia).ToList(),
            new(p.EntradasNoMes, p.EntradasPrevistasNoMes, previstoAteHoje, realizado, previsto, p.EntradasNoMes, p.SaidasNoMes, p.ResultadoDeCaixaNoMes),
            p.AReceberDeConvenios.Select(c => new AReceberPorOrigem(c.Nome, c.Valor, c.TemVencido)).ToList(),
            Notou(p.Destaque));
    }

    /// <summary>O tipo da pendência (chave do motor) diz o tom do selo e a tela que resolve.</summary>
    internal static T.Pendencia Pendencia(CDML.Aplicacao.Financeiro.Pendencia p)
    {
        var (tom, endereco) = Destino(p.Tipo);
        return new(tom, p.Etiqueta, p.Frase, p.Valor, p.Acao, endereco, p.Quantidade, p.Titulo, p.Apoio);
    }

    /// <summary>A frase do dia do motor, na forma da tela. Sem frase, nulo: o bloco não aparece.</summary>
    internal static IReadOnlyList<TrechoNotado>? Notou(DestaqueDoDia? d) => d?.Trechos.Select(t => new TrechoNotado(t.Texto, t.Destaque)).ToList();

    /// <summary>Chave estável do motor (TiposDePendencia) → tom do selo e tela que resolve. Vale para pendência e próximo passo.</summary>
    public static (string Tom, string Endereco) Destino(string tipo)
        => tipo switch
        {
            "receber-vencidas" => ("erro", Enderecos.Receber(SituacaoDoTitulo.Vencido)),
            "pagar-vencidas" => ("erro", Enderecos.Pagar(SituacaoDaConta.Vencida)),
            "aprovar" => ("atencao", Enderecos.Pagar(SituacaoDaConta.AguardandoAprovacao)),
            "conciliar" => ("info", "conciliacao"),
            "caixa-aberto" => ("atencao", "caixa"),
            "fechar-mes" => ("atencao", "fechamento"),
            "configurar-pix" => ("info", "configuracao/integracoes?aba=pix"),
            _ => (string.Empty, string.Empty)
        };
}

/// <summary>As contagens do menu (o que pede ação), do mesmo painel.</summary>
public sealed class ContagensSobreOMotor(IConsultasDoFinanceiro consultas) : IContagensDoMenu
{
    public async Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default)
    {
        var p = await consultas.ObterPainelAsync(ct);
        return new Dictionary<string, int>
        {
            ["receber"] = p.AReceberVencido.Quantidade,
            ["pagar"] = p.APagarVencido.Quantidade,
        };
    }
}
