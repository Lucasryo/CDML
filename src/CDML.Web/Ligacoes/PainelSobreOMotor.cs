using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Telas;
using CDML.Web.Moldura;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// O painel da tela lido de IConsultasDoFinanceiro.ObterPainelAsync. A fila "Precisa de você" ganha, no fim, a meta de receita
/// que falta (IServicoDeMetas.MetasQueFaltamAsync, pela RegraDoAvisoDeMeta), só para quem pode defini-la. Antes dela, v115: a glosa com
/// prazo de recurso correndo e os repasses do mês que acabou a fechar (IPendenciasDaGestao), cada um para quem vê aquela área.
/// </summary>
public sealed class PainelSobreOMotor(IConsultasDoFinanceiro consultas, CDML.Aplicacao.Analise.IServicoDeMetas? metas = null,
    CDML.Aplicacao.Analise.Resumo.IPendenciasDaGestao? daGestao = null) : IPainelFinanceiro
{
    public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default) => LerAsync(true, ct);

    public Task<PainelDoFinanceiro> LerParaOSinoAsync(int ano, int mes, CancellationToken ct = default) => LerAsync(false, ct);

    private async Task<PainelDoFinanceiro> LerAsync(bool comOsAlertasDoDinheiro, CancellationToken ct)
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
                p.SaldoNasContas, p.ExtratoConferidoAte, p.AReceberHoje.Valor, p.AReceberHoje.Quantidade,
                p.PacientesEmAberto?.Valor ?? 0m, p.PacientesEmAberto?.Quantidade ?? 0),
            p.Passo is { } passo ? new ProximoPasso(passo.Frase, null, passo.RotuloDoBotao, Destino(passo.Tipo).Endereco is { Length: > 0 } e ? e : null)
                : p.ProximoPasso is null ? null : new ProximoPasso(p.ProximoPasso, null, null, null),
            [.. p.Pendencias.Select(Pendencia), .. (daGestao is null ? [] : (await daGestao.ListarAsync(comOsAlertasDoDinheiro, ct)).Select(Pendencia)),
             .. (metas is null ? [] : (await metas.MetasQueFaltamAsync(ct)).Select(PendenciaDeMeta))],
            new(p.EntradasNoMes, p.EntradasPrevistasNoMes, previstoAteHoje, realizado, previsto, p.EntradasNoMes, p.SaidasNoMes, p.ResultadoDeCaixaNoMes),
            p.AReceberDeConvenios.Select(c => new AReceberPorOrigem(c.Nome, c.Valor, c.TemVencido)).ToList(),
            Notou(p.Destaque));
    }

    /// <summary>O tipo da pendência (chave do motor) diz o tom do selo e a tela que resolve.</summary>
    internal static T.Pendencia Pendencia(CDML.Aplicacao.Financeiro.Pendencia p)
    {
        var (tom, endereco) = Destino(p.Tipo);
        // v118 (M7): o pedido de mescla leva ao cadastro (o mais antigo), com a mescla pronta para conferir.
        if (p.Tipo == CDML.Aplicacao.Financeiro.TiposDePendencia.MesclasPedidas && p.ReferenciaId is { } pacienteId) endereco = $"recepcao/pacientes?paciente={pacienteId}&acao=mesclar";
        return new(tom, p.Etiqueta, p.Frase, p.Valor, p.Acao, endereco, p.Quantidade, p.Titulo, p.Apoio);
    }

    /// <summary>A meta que falta, como linha da fila: leva direto ao formulário da meta em Indicadores.</summary>
    internal static T.Pendencia PendenciaDeMeta(CDML.Aplicacao.Analise.MetaQueFalta m)
    {
        var titulo = CDML.Aplicacao.Analise.RegraDoAvisoDeMeta.Titulo(m);
        var apoio = CDML.Aplicacao.Analise.RegraDoAvisoDeMeta.Apoio(m);
        return new("atencao", "Meta", $"{titulo}. {apoio}.", null, "Definir meta", Enderecos.DefinirMeta(m.Tipo), 1, titulo, apoio);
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
            "fechar-mes" => ("atencao", "fechamento"),
            "configurar-pix" => ("info", "configuracao/a-clinica/recebimentos"),
            "glosas-com-prazo" => ("atencao", "faturamento/glosas"),
            "repasses-a-fechar" => ("atencao", "repasses?visao=mes"),
            "atendidos-sem-conta" => ("atencao", "receber"),
            "devolver-a-pacientes" => ("atencao", "receber"),
            "pagar-vencendo" => ("atencao", "pagar"),
            "mesclas-pedidas" => ("atencao", "recepcao/pacientes"),
            _ => (string.Empty, string.Empty)
        };
}

/// <summary>
/// As contagens do menu (o que pede ação): as do financeiro, do mesmo painel; as do faturamento, das filas de
/// autorizações (sem senha, vencidas e vencendo) e de glosas (em recurso com prazo vencendo ou vencido). Cada módulo só é
/// lido por quem pode vê-lo: quem é só do faturamento não fica sem número por causa do financeiro, e vice-versa.
/// </summary>
public sealed class ContagensSobreOMotor(IConsultasDoFinanceiro consultas, CDML.Aplicacao.Faturamento.IConsultasDoFaturamento faturamento, CDML.Aplicacao.Portas.IUsuarioAtual usuario,
    CDML.Aplicacao.Portal.IServicoDosPedidosDoPortal? pedidos = null) : IContagensDoMenu
{
    public async Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default)
    {
        var contagens = new Dictionary<string, int>();
        if (usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            var p = await consultas.ObterPainelAsync(ct);
            contagens["receber"] = p.AReceberVencido.Quantidade;
            contagens["pagar"] = p.APagarVencido.Quantidade;
        }

        if (usuario.Pode(CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver))
        {
            contagens["autorizacoes"] = (await faturamento.ListarAutorizacoesAsync(ct)).Resumo.PedemAcao;
            contagens["glosas"] = (await faturamento.ListarGlosasAsync(ct)).Resumo.PedemAcao;
            contagens["envio"] = (await faturamento.PrazosDeEnvioAsync(ct)).PedemAcao;
        }

        // Os pedidos do portal que esperam a recepção (dono, 22/11/2026); zero para quem não vê a recepção.
        if (pedidos is not null) contagens["pedidos-do-portal"] = await pedidos.EsperamARecepcaoAsync(ct);

        return contagens;
    }
}
