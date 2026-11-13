namespace CDML.Web.Moldura;

/// <summary>Um item do menu: endereço, rótulo, ícone e a chave da contagem do que pede ação (opcional).</summary>
/// <param name="EmConstrucao">Leva à página honesta de "em construção" desta etapa.</param>
/// <param name="Fase2">Aparece desabilitado, com a marca "fase 2": sem rota, sem tela, sem contador (blazor-f1.md §8).</param>
public sealed record ItemDoMenu(string Href, string Rotulo, string Icone, string? ChaveDaContagem = null, bool EmConstrucao = false, bool Fase2 = false);

public sealed record GrupoDoMenu(string Titulo, IReadOnlyList<ItemDoMenu> Itens);

/// <summary>Uma ação do comando Ctrl K que não é só "ir para": abre a tela já no formulário.</summary>
public sealed record AcaoDoComando(string Href, string Rotulo, string Icone);

/// <summary>
/// O menu lateral, nos grupos do design v2: o Financeiro primeiro (é a etapa 1); Faturamento e partes da
/// Configuração aparecem e levam a "em construção", para a clínica ver o caminho sem que a tela prometa o que não faz.
/// </summary>
public static class MenuDoSistema
{
    public static readonly IReadOnlyList<GrupoDoMenu> Grupos =
    [
        new("Principal", [new("", "Painel", "painel")]),
        new("Financeiro",
        [
            new("receber", "Contas a receber", "receber", "receber"),
            new("pagar", "Contas a pagar", "pagar", "pagar"),
            new("recorrentes", "Contas recorrentes", "recurso"),
            new("conciliacao", "Conciliação", "conciliar", "conciliacao"),
            new("caixa", "Caixa do dia", "dinheiro"),
            new("previsao", "Previsão de caixa", "fluxo"),
            new("fluxo", "Fluxo e resultado", "fluxo"),
            new("repasses", "Repasses", "repasse", EmConstrucao: true),
            new("fechamento", "Fechamento do mês", "cadeado"),
        ]),
        new("Cobrança", [new("cobranca", "Régua de cobrança", "relogio", "cobranca")]),
        new("Faturamento",
        [
            new("faturamento", "Painel do faturamento", "painel"),
            new("faturamento/guias", "Guias", "guia"),
            new("faturamento/lotes", "Lotes e glosas", "lote", Fase2: true),
        ]),
        new("Configuração",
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
    public static ItemDoMenu? Do(string caminho)
    {
        var c = caminho.Split('?', '#')[0].Trim('/');
        return Todos.Where(i => c == i.Href || (i.Href.Length > 0 && c.StartsWith(i.Href + "/", StringComparison.Ordinal)))
            .OrderByDescending(i => i.Href.Length).FirstOrDefault();
    }
}
