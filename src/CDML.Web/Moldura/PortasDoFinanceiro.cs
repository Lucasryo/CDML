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

    /// <summary>Contas a receber + as NFS-e do particular.</summary>
    public static readonly GrupoDeVisoes ContasAReceber = new("receber", "Contas a receber",
    [
        new("contas", "Contas", "receber"),
        new("notas", "Notas fiscais", "notas-fiscais"),
    ]);

    /// <summary>v121 (dono): Repasses + Valores do repasse (a tabela de valores por atendimento, no molde de Serviços e preços).</summary>
    public static readonly GrupoDeVisoes Repasses = new("repasses", "Repasses",
    [
        new("fechamento", "Fechamento", "repasses"),
        new("valores", "Valores do repasse", "repasses/valores"),
    ]);

    /// <summary>Fluxo de caixa: o realizado (Fluxo e resultado) e o previsto (Previsão de caixa).</summary>
    public static readonly GrupoDeVisoes FluxoDeCaixa = new("fluxo-de-caixa", "Fluxo de caixa",
    [
        new("realizado", "Realizado e resultado", "fluxo"),
        new("previsto", "Previsto", "previsao"),
        new("mes-que-vem", "O mês que vem aí", EnderecoDoMesQueVem),   // v111
    ]);

    public const string EnderecoDoMesQueVem = "o-mes-que-vem";

    /// <summary>A porta do Fluxo de caixa com ou sem "O mês que vem aí" (v111: o recurso desligado tira a aba).</summary>
    public static GrupoDeVisoes FluxoDeCaixaCom(bool mesQueVemLigado) =>
        mesQueVemLigado ? FluxoDeCaixa : FluxoDeCaixa with { Visoes = [.. FluxoDeCaixa.Visoes.Where(v => v.Endereco != EnderecoDoMesQueVem)] };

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

    /// <summary>
    /// v93 (dono, adendo B; desenho do Design, seção 3): a porta Convênios num lugar só. O Painel do faturamento fica como 1ª aba
    /// (nada sai); depois o cadastro do convênio (que saiu de Serviços e preços) e o TISS. A aba "Preços" é um atalho para Serviços
    /// e preços (a tela é de lá: não entra no grupo, para nenhuma tela ficar em duas portas); ver <see cref="AbasDosConvenios"/>.
    /// </summary>
    public static readonly GrupoDeVisoes Convenios = new("convenios", "Convênios",
    [
        new("painel", "Painel", "faturamento"),
        new("convenios", "Convênios", "configuracao/convenios"),
        new("autorizacoes", "Autorizações", "faturamento/autorizacoes"),
        new("guias", "Guias", "faturamento/guias"),
        // v107: os atendimentos de convênio cuja guia não nasceu, com o motivo e o código para completar (antes, só pelo sino).
        new("sem-guia", "Sem guia", "faturamento/atendimentos-sem-guia"),
        new("lotes", "Lotes", "faturamento/lotes"),
        new("glosas", "Glosas", "faturamento/glosas"),
    ]);

    /// <summary>O id da aba "Preços" da porta Convênios (o atalho para Serviços e preços).</summary>
    public const string AbaDePrecos = "precos";

    /// <summary>O cadastro do convênio (a aba Convênios): fica no menu mesmo sem convênio em uso, para criar o primeiro.</summary>
    public const string CadastroDosConvenios = "configuracao/convenios";

    /// <summary>
    /// As abas da porta Convênios, na ordem: Painel, Convênios, Preços (Serviços e preços, filtrado pelo convênio escolhido) e o
    /// TISS. Sem TISS (o convênio escolhido não é operadora ANS, ou a clínica não tem nenhum convênio ANS em uso): só Convênios e
    /// Preços, porque cartão e assistência não têm guia.
    /// </summary>
    public static IReadOnlyList<VisaoDaPorta> AbasDosConvenios(Guid? convenioId = null, bool comTiss = true)
    {
        var sufixo = convenioId is { } id ? $"?convenio={id}" : string.Empty;
        var cadastro = new VisaoDaPorta("convenios", "Convênios", CadastroDosConvenios + sufixo);
        var precos = new VisaoDaPorta(AbaDePrecos, "Preços", "configuracao/servicos-e-precos" + sufixo);
        if (!comTiss) return [cadastro, precos];
        return [Convenios.Visoes[0], cadastro, precos, .. Convenios.Visoes.Skip(2)];
    }

    /// <summary>A clínica tem algum convênio ANS em uso (não encerrado)? Sem nenhum, a porta não mostra as abas do TISS.</summary>
    public static bool TemTiss(IEnumerable<(CDML.Dominio.Faturamento.SituacaoDoConvenio Situacao, bool EhOperadoraAns)> convenios) =>
        convenios.Any(c => c.EhOperadoraAns && c.Situacao != CDML.Dominio.Faturamento.SituacaoDoConvenio.Encerrado);

    /// <summary>Serviços e preços (v93): o que a clínica atende e quanto custa, com o preço do particular e dos convênios, numa tela só.</summary>
    public static readonly GrupoDeVisoes ServicosEPrecos = new("servicos-e-precos", "Serviços e preços",
    [
        // v93 (dono): uma tela só, sem abas. As rotas antigas (especialidades, procedimentos, particular) redirecionam para ela.
        new("servicos", "Serviços e preços", "configuracao/servicos-e-precos"),
    ]);

    /// <summary>
    /// v111 (dono: "a conta não bate"): Entradas e saídas ganha a visão "Radar do dia", que confere o dia e aponta o que não fecha.
    /// O Radar só aparece para quem vê o financeiro (a permissão da própria tela) e com o recurso ligado (<see cref="EntradasESaidasCom"/>).
    /// </summary>
    public static readonly GrupoDeVisoes EntradasESaidas = new("entradas-e-saidas", "Entradas e saídas",
    [
        new("lancamentos", "Entradas e saídas", "recepcao/caixa"),
        new("radar", "Radar do dia", EnderecoDoRadar),
    ]);

    public const string EnderecoDoRadar = "radar-do-dia";

    /// <summary>A porta de Entradas e saídas com ou sem o Radar (o recurso desligado tira a aba; com uma aba só, a barra some).</summary>
    public static GrupoDeVisoes EntradasESaidasCom(bool radarLigado) =>
        radarLigado ? EntradasESaidas : EntradasESaidas with { Visoes = [.. EntradasESaidas.Visoes.Where(v => v.Endereco != EnderecoDoRadar)] };

    public static IReadOnlyList<GrupoDeVisoes> Todos { get; } = [ContasAPagar, ContasAReceber, Repasses, FluxoDeCaixa, Fechamento, Pacotes, Convenios, ServicosEPrecos, EntradasESaidas];

    /// <summary>
    /// As rotas do TISS da porta Convênios: saem do menu quando a clínica não tem convênio em uso (o endereço continua abrindo). O
    /// cadastro do convênio fica (<see cref="SemOsConvenios"/>), senão a clínica só do particular não teria onde criar o primeiro.
    /// </summary>
    public static bool EDoConvenio(string endereco) =>
        Convenios.Contem(endereco) && !CadastroDosConvenios.Equals(endereco.Split('?', '#')[0].Trim('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A clínica usa convênio: há algum que não está encerrado (o pausado ainda tem guias no ciclo). Clínica só do particular, ou com
    /// todos encerrados: a porta Convênios sai do menu, do Ctrl K e da barra de baixo.
    /// </summary>
    public static bool UsaConvenio(IEnumerable<CDML.Dominio.Faturamento.SituacaoDoConvenio> situacoes) =>
        situacoes.Any(s => s != CDML.Dominio.Faturamento.SituacaoDoConvenio.Encerrado);

    /// <summary>
    /// O menu sem o TISS: o item da porta Convênios passa a abrir só o cadastro dos convênios (para criar o primeiro); outro item
    /// que só abre TISS sai; setor que fica sem item que abra some.
    /// </summary>
    public static IReadOnlyList<GrupoDoMenu> SemOsConvenios(IReadOnlyList<GrupoDoMenu> grupos)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        static ItemDoMenu? SemTiss(ItemDoMenu i)
        {
            if (!i.Enderecos.Any(EDoConvenio)) return i;
            var restam = i.Enderecos.Where(e => !EDoConvenio(e)).ToList();
            return restam.Count == 0 ? null : i with { Href = restam[0], Outros = restam.Skip(1).ToList() };
        }

        return grupos.Select(g => g with { Itens = g.Itens.Select(SemTiss).OfType<ItemDoMenu>().ToList() }).Where(g => g.Itens.Any(i => !i.Fase2)).ToList();
    }
}
