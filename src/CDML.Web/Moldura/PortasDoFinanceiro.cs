namespace CDML.Web.Moldura;

/// <summary>
/// As portas juntadas do Financeiro, do Faturamento e dos preços (Financeiro CDML, v88, "Tudo até segunda"): cada tela continua na
/// rota dela e ganha a barra de abas da porta (PortaComVisoes); o menu mostra um item só por porta. Arquivo só do Financeiro (lição 9).
/// </summary>
public static class PortasDoFinanceiro
{
    /// <summary>Contas a pagar + Contas recorrentes (a recorrente também nasce no "Nova conta", com "Repete todo mês").</summary>
    public static readonly GrupoDeVisoes ContasAPagar = new("pagar", "Contas a pagar",
    [
        new("contas", "Contas", "pagar"),
        new("recorrentes", "Recorrentes", "recorrentes"),
    ]);

    /// <summary>Contas a receber + as NFS-e do particular + a Régua de cobrança.</summary>
    public static readonly GrupoDeVisoes ContasAReceber = new("receber", "Contas a receber",
    [
        new("contas", "Contas", "receber"),
        new("notas", "Notas fiscais", "notas-fiscais"),
        new("regua", "Régua de cobrança", "cobranca"),
    ]);

    /// <summary>Fluxo de caixa: o realizado (Fluxo e resultado) e o previsto (Previsão de caixa).</summary>
    public static readonly GrupoDeVisoes FluxoDeCaixa = new("fluxo-de-caixa", "Fluxo de caixa",
    [
        new("realizado", "Realizado e resultado", "fluxo"),
        new("previsto", "Previsto", "previsao"),
    ]);

    /// <summary>Fechamento do mês + a DMED, que é anual.</summary>
    public static readonly GrupoDeVisoes Fechamento = new("fechamento", "Fechamento do mês",
    [
        new("mes", "Fechamento do mês", "fechamento"),
        new("dmed", "DMED (anual)", "dmed"),
    ]);

    /// <summary>
    /// Pacotes de sessões (v89, dono: "Vendas" vira "Pacotes", só a venda de pacotes). Orçamentos saiu do menu e das portas: a rota
    /// recepcao/orcamentos continua abrindo para quem tem o link, e o recurso Orçamentos nasce desligado. O endereço "vendas" da
    /// v88 abre os Pacotes. Uma visão só: a porta não desenha abas.
    /// </summary>
    public static readonly GrupoDeVisoes Pacotes = new("pacotes", "Pacotes",
    [
        new("pacotes", "Pacotes", "pacotes"),
    ]);

    /// <summary>O nome da v88, para o MenuDoSistema (do Design) até ele trocar a referência para <see cref="Pacotes"/>.</summary>
    public static GrupoDeVisoes Vendas => Pacotes;

    /// <summary>Convênios: painel, guias, autorizações, lotes e glosas (o grupo some do menu sem convênio ativo).</summary>
    public static readonly GrupoDeVisoes Convenios = new("convenios", "Convênios",
    [
        new("painel", "Painel", "faturamento"),
        new("guias", "Guias", "faturamento/guias"),
        new("autorizacoes", "Autorizações", "faturamento/autorizacoes"),
        new("lotes", "Auditoria e lotes", "faturamento/lotes"),
        new("glosas", "Glosas e recursos", "faturamento/glosas"),
    ]);

    /// <summary>Serviços e preços: o que a clínica atende e quanto custa (rota nova "configuracao/servicos-e-precos" = Especialidades).</summary>
    public static readonly GrupoDeVisoes ServicosEPrecos = new("servicos-e-precos", "Serviços e preços",
    [
        new("especialidades", "Especialidades e exames", "configuracao/servicos-e-precos"),
        new("procedimentos", "Procedimentos e sessões", "configuracao/procedimentos"),
        new("particular", "Tabela do particular", "configuracao/particular"),
        new("convenios", "Convênios e preços", "configuracao/convenios"),
    ]);

    public static IReadOnlyList<GrupoDeVisoes> Todos { get; } = [ContasAPagar, ContasAReceber, FluxoDeCaixa, Fechamento, Pacotes, Convenios, ServicosEPrecos];

    /// <summary>As rotas da porta Convênios: saem do menu quando a clínica não tem convênio em uso (o endereço continua abrindo).</summary>
    public static bool EDoConvenio(string endereco) => Convenios.Contem(endereco);

    /// <summary>
    /// A clínica usa convênio: há algum que não está encerrado (o pausado ainda tem guias no ciclo). Clínica só do particular, ou com
    /// todos encerrados: a porta Convênios sai do menu, do Ctrl K e da barra de baixo.
    /// </summary>
    public static bool UsaConvenio(IEnumerable<CDML.Dominio.Faturamento.SituacaoDoConvenio> situacoes) =>
        situacoes.Any(s => s != CDML.Dominio.Faturamento.SituacaoDoConvenio.Encerrado);

    /// <summary>O menu sem a porta Convênios; setor que fica sem item que abra some.</summary>
    public static IReadOnlyList<GrupoDoMenu> SemOsConvenios(IReadOnlyList<GrupoDoMenu> grupos)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        return grupos.Select(g => g with { Itens = g.Itens.Where(i => !EDoConvenio(i.Href)).ToList() }).Where(g => g.Itens.Any(i => !i.Fase2)).ToList();
    }
}
