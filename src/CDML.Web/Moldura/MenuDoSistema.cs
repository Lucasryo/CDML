namespace CDML.Web.Moldura;

/// <summary>Um item do menu: endereço, rótulo, ícone e a chave da contagem do que pede ação (opcional).</summary>
/// <param name="EmConstrucao">Leva à página honesta de "em construção" desta etapa.</param>
/// <param name="Fase2">Aparece desabilitado, com a marca "fase 2": sem rota, sem tela, sem contador (blazor-f1.md §8).</param>
public sealed record ItemDoMenu(string Href, string Rotulo, string Icone, string? ChaveDaContagem = null, bool EmConstrucao = false, bool Fase2 = false);

/// <summary>Um módulo do trilho (design system v6): nome curto, ícone, o título do painel ao lado e os itens dele.</summary>
public sealed record GrupoDoMenu(string Titulo, string Icone, string Subtitulo, IReadOnlyList<ItemDoMenu> Itens);

/// <summary>Uma ação do comando Ctrl K que não é só "ir para": abre a tela já no formulário.</summary>
public sealed record AcaoDoComando(string Href, string Rotulo, string Icone);

/// <summary>
/// O menu, nos módulos do design system v6 (trilho à esquerda, painel do módulo aberto ao lado); partes da
/// Configuração aparecem e levam a "em construção", para a clínica ver o caminho sem que a tela prometa o que não faz.
/// </summary>
public static class MenuDoSistema
{
    public static readonly IReadOnlyList<GrupoDoMenu> Grupos =
    [
        new("Início", "inicio", "Visão geral", [new("", "Início", "inicio")]),
        new("Recepção", "recepcao", "Atendimento ao paciente",
        [
            new("recepcao", "Recepção do dia", "recepcao"),
            new("recepcao/agenda", "Agenda", "calendario"),
            new("recepcao/pacientes", "Pacientes", "pessoa"),
            new("minha-agenda", "Minha agenda", "relogio"),
        ]),
        new("Faturamento", "guia", "Convênios",
        [
            new("faturamento", "Painel do faturamento", "painel"),
            new("faturamento/guias", "Guias", "guia"),
            new("faturamento/autorizacoes", "Autorizações", "escudo", "autorizacoes"),
            new("faturamento/lotes", "Auditoria e lotes", "lote"),
            new("faturamento/demonstrativos", "Demonstrativos", "arquivo", Fase2: true),
            new("faturamento/glosas", "Glosas e recursos", "atencao", "glosas"),
        ]),
        new("Financeiro", "carteira", "Dinheiro da clínica",
        [
            new("receber", "Contas a receber", "receber", "receber"),
            new("pagar", "Contas a pagar", "pagar", "pagar"),
            new("recorrentes", "Contas recorrentes", "recurso"),
            new("conciliacao", "Conciliação", "conciliar", "conciliacao"),
            new("previsao", "Previsão de caixa", "fluxo"),
            new("fluxo", "Fluxo e resultado", "fluxo"),
            new("repasses", "Repasses", "repasse"),
            new("fechamento", "Fechamento do mês", "cadeado"),
        ]),
        new("Particular", "dinheiro", "Balcão",
        [
            new("caixa", "Caixa do dia", "dinheiro"),
            new("cobranca", "Régua de cobrança", "relogio", "cobranca"),
        ]),
        new("Análise", "barras", "Números",
        [
            new("indicadores", "Indicadores", "barras"),
        ]),
        new("Cadastros", "ajustes", "Configuração",
        [
            new("configuracao/inicial", "Primeira configuração", "roteiro", EmConstrucao: true),
            new("configuracao/convenios", "Convênios e preços", "convenio"),
            new("configuracao/profissionais", "Profissionais da clínica", "pessoa"),
            new("configuracao/cadastros", "Cadastros", "predio"),
            new("acessos", "Usuários e acessos", "usuarios"),
            new("configuracao/integracoes", "Integrações", "conciliar"),
        ]),
    ];

    public static readonly IReadOnlyList<AcaoDoComando> Acoes =
    [
        new("receber?acao=receber", "Registrar recebimento", "receber"),
        new("pagar?acao=lancar", "Lançar conta a pagar", "pagar"),
        new("caixa?acao=abrir", "Abrir o caixa do dia", "dinheiro"),
        new("recorrentes?acao=nova", "Nova conta recorrente", "recurso"),
        new("conciliacao?acao=importar", "Importar extrato", "enviar"),
        new("configuracao/cadastros?aba=contrapartes&acao=nova", "Cadastrar cliente ou fornecedor", "pessoa"),
    ];

    public static IEnumerable<ItemDoMenu> Todos => Grupos.SelectMany(g => g.Itens);

    /// <summary>O item do menu de um endereço (o mais longo que casa), para marcar a página atual.</summary>
    /// <summary>O módulo de um item (o trilho marca este; o painel mostra os itens dele).</summary>
    public static GrupoDoMenu GrupoDe(ItemDoMenu? item) => Grupos.FirstOrDefault(g => item is not null && g.Itens.Contains(item)) ?? Grupos[0];

    /// <summary>Quantas pendências o módulo soma, pelas contagens dos itens dele.</summary>
    public static int Pendencias(GrupoDoMenu grupo, IReadOnlyDictionary<string, int> contagens)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        ArgumentNullException.ThrowIfNull(contagens);
        return grupo.Itens.Sum(i => i.ChaveDaContagem is { } c && contagens.TryGetValue(c, out var n) ? n : 0);
    }

    public static ItemDoMenu? Do(string caminho)
    {
        var c = caminho.Split('?', '#')[0].Trim('/');
        return Todos.Where(i => c == i.Href || (i.Href.Length > 0 && c.StartsWith(i.Href + "/", StringComparison.Ordinal)))
            .OrderByDescending(i => i.Href.Length).FirstOrDefault();
    }
}
