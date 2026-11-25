using CDML.Aplicacao.Portas;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Web.Moldura;

/// <summary>Um item do menu: endereço, rótulo, ícone e a chave da contagem do que pede ação (opcional).</summary>
/// <param name="Fase2">Aparece desabilitado, com a marca "fase 2": sem rota, sem tela, sem contador (blazor-f1.md §8).</param>
/// <param name="Atalho">A letra do atalho "G e a letra" (como no Linear): G R abre a Recepção do dia. Fora de campo de texto.</param>
/// <param name="Outros">
/// Outros endereços que são a MESMA função (o Caixa único, dono 25/11/2026: a gaveta da recepção e o caixa do dia do financeiro).
/// O item marca a página nesses endereços e, para quem não abre o <paramref name="Href"/>, leva ao primeiro deles que abre.
/// </param>
public sealed record ItemDoMenu(string Href, string Rotulo, string Icone, string? ChaveDaContagem = null, bool EmConstrucao = false, bool Fase2 = false, char? Atalho = null,
    IReadOnlyList<string>? Outros = null)
{
    /// <summary>Todos os endereços desta função: o principal e os outros.</summary>
    public IEnumerable<string> Enderecos => Outros is { } o ? o.Prepend(Href) : [Href];

    /// <summary>O atalho como a tela mostra ("G R") e como o leitor de tela anuncia (aria-keyshortcuts "G R").</summary>
    public string? TeclasDoAtalho => Atalho is { } a ? $"G {a}" : null;
}

/// <summary>Uma seção da sidebar: nome curto, ícone, o subtítulo (rótulo do grupo para o leitor de tela) e os itens dela.</summary>
public sealed record GrupoDoMenu(string Titulo, string Icone, string Subtitulo, IReadOnlyList<ItemDoMenu> Itens);

/// <summary>Uma ação do comando Ctrl K que não é só "ir para": abre a tela já no formulário.</summary>
/// <param name="Permissao">A permissão do ato (além da de abrir a tela): sem ela, a ação não aparece no Ctrl K.</param>
public sealed record AcaoDoComando(string Href, string Rotulo, string Icone, string? Permissao = null);

/// <summary>
/// O menu, numa sidebar só (pedido do dono, 16/11/2026): cada módulo é uma seção recolhível com os itens embaixo. Todo item
/// leva a uma tela de verdade; o que ainda não existe aparece só como "fase 2", desabilitado.
/// </summary>
public static class MenuDoSistema
{
    /// <summary>
    /// A navegação por SETOR (dono, 25/11/2026, proposta aprovada, opção A): o trilho à esquerda mostra os setores, e a barra do
    /// topo, as funções do setor da tela aberta. O Particular entrou na Recepção, com um Caixa só; Usuários e acessos foi para a
    /// Gestão; Cadastros virou Configuração. O Treinamento não é setor: mora no pé do trilho ("Ajuda"). A ordem das funções é a do
    /// uso do dia: a barra mostra as primeiras e o resto vai para "Mais". Nenhum endereço mudou.
    /// </summary>
    public static readonly IReadOnlyList<GrupoDoMenu> Grupos =
    [
        new("Início", "inicio", "Visão geral", [new("", "Início", "inicio", Atalho: 'I'), new("recados", "Recados", "sino")]),
        new("Recepção", "recepcao", "Atendimento ao paciente",
        [
            new("recepcao", "Recepção do dia", "recepcao", Atalho: 'R'),
            new("recepcao/agenda", "Agenda", "calendario", Atalho: 'A'),
            new("recepcao/pacientes", "Pacientes", "pessoa", Atalho: 'P'),
            // O Caixa único (dono, 25/11/2026): a gaveta da recepção e, para quem só opera o caixa do financeiro, o caixa do dia.
            new("recepcao/caixa", "Caixa", "dinheiro", Atalho: 'B', Outros: ["caixa"]),
            new("recepcao/pedidos-do-portal", "Pedidos do portal", "calendario", "pedidos-do-portal"),
            new("recepcao/orcamentos", "Orçamentos", "dinheiro"),
            new("pacotes", "Pacotes", "lote"),
            new("recepcao/pendencias", "Recados e pendências", "arquivo"),
            // Dono, 22/11/2026: CRM + Retenção numa tela só (/recepcao/crm redireciona para cá).
            new("recepcao/retencao", "Pacientes para voltar", "retencao"),
            new("recepcao/conversas", "Conversas", "chat"),
            new("recepcao/rodada", "Rodada do dia", "sino"),
            new("recepcao/salas", "Salas e painel", "predio"),
            new("cobranca", "Régua de cobrança", "relogio", "cobranca"),
        ]),
        // O consultório (v7 §c): o Meu dia (a fila de hoje, chamar e atender) e a agenda da semana. O atendimento abre do Meu dia;
        // a ficha do paciente (pacientes/{id}) abre do atendimento. O profissional não vê a Recepção.
        new("Consultório", "estetoscopio", "Atendimento clínico",
        [
            new("consultorio", "Meu dia", "estetoscopio", Atalho: 'M'),
            new("minha-agenda", "Minha agenda", "calendario"),
            new("consultorio/sala", "Procedimentos", "material"),
            new("consultorio/documentos", "Documentos", "arquivo", Atalho: 'D'),
            new("consultorio/conferir", "Conferir documento", "escudo"),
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
            new("estoque", "Estoque", "material"),
            new("notas-fiscais", "Notas fiscais", "arquivo"),
            new("fechamento", "Fechamento do mês", "cadeado"),
            new("dmed", "DMED", "arquivo"),
        ]),
        // Clínica popular, foco no particular (rumo v7, 16/11/2026): o convênio vem depois do particular e do financeiro.
        new("Faturamento", "guia", "Convênios",
        [
            new("faturamento", "Painel do faturamento", "painel"),
            new("faturamento/guias", "Guias", "guia"),
            new("faturamento/autorizacoes", "Autorizações", "escudo", "autorizacoes"),
            new("faturamento/lotes", "Auditoria e lotes", "lote"),
            new("faturamento/glosas", "Glosas e recursos", "atencao", "glosas"),
        ]),
        new("Análise", "barras", "Números",
        [
            new("indicadores", "Indicadores", "barras"),
            new("relatorios", "Relatórios", "arquivo"),
        ]),
        // A gestão: quem leu o prontuário (LGPD, núcleo clínico 18/11) e quem entra no sistema (usuários e acessos).
        new("Gestão", "escudo", "Controle e LGPD",
        [
            new("gestao/leituras-do-prontuario", "Quem leu o prontuário", "escudo"),
            new("acessos", "Usuários e acessos", "usuarios"),
        ]),
        new("Configuração", "ajustes", "Cadastros e ajustes",
        [
            new("configuracao/inicial", "Primeira configuração", "roteiro"),
            new("configuracao/convenios", "Convênios e preços", "convenio"),
            new("configuracao/particular", "Tabela do particular", "dinheiro"),
            new("configuracao/profissionais", "Profissionais da clínica", "pessoa"),
            new("configuracao/especialidades", "Especialidades e exames", "estetoscopio"),
            new("configuracao/cadastros", "Cadastros", "predio"),
            new("configuracao/recursos", "Recursos", "ajustes"),
            new("configuracao/integracoes", "Integrações", "conciliar"),
            new("configuracao/importar", "Importar planilhas", "arquivo"),
            new("configuracao/exportar", "Exportar os dados", "baixar"),
        ]),
        // Treinamento (dono, 21/11/2026): os vídeos por perfil, para toda a equipe. Não é setor: o pé do trilho ("Ajuda").
        new(Ajuda, "lampada", "Aprender o sistema", [new("treinamento", "Treinamento", "lampada")]),
    ];

    /// <summary>O grupo do Treinamento: fica no pé do trilho, não entre os setores.</summary>
    public const string Ajuda = "Treinamento";

    /// <summary>Os setores do trilho (todos os grupos menos o da ajuda).</summary>
    public static IEnumerable<GrupoDoMenu> Setores(IEnumerable<GrupoDoMenu> grupos) => grupos.Where(g => g.Titulo != Ajuda);

    public static readonly IReadOnlyList<AcaoDoComando> Acoes =
    [
        new("receber?acao=receber", "Registrar recebimento", "receber", Fin.Receber),
        new("pagar?acao=lancar", "Lançar conta a pagar", "pagar", Fin.Lancar),
        new("caixa?acao=abrir", "Abrir o caixa", "dinheiro", Fin.OperarCaixa),
        new("recorrentes?acao=nova", "Nova conta recorrente", "recurso", Fin.Lancar),
        new("conciliacao?acao=importar", "Importar extrato", "enviar", Fin.Conciliar),
        new("configuracao/cadastros?aba=contrapartes&acao=nova", "Cadastrar cliente ou fornecedor", "pessoa", Fin.EditarCadastros),
    ];

    /// <summary>
    /// Rumo ao 9 (avaliação v41: "receita" não achava nada). As palavras do dia da clínica que levam a uma tela cujo nome não
    /// as tem. O Ctrl K casa o termo com o rótulo E com estas palavras; quando casa só pela palavra, mostra a palavra ao lado,
    /// para a pessoa saber por que a tela apareceu. Só telas que a pessoa pode abrir (o filtro é o mesmo do menu).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Sinonimos = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["consultorio/documentos"] = ["receita", "receituário", "atestado", "declaração", "pedido de exame", "laudo", "encaminhamento", "novo documento", "controle especial"],
        ["consultorio"] = ["atender", "chamar paciente", "consulta", "atendimento", "evolução", "prontuário"],
        ["recepcao/agenda"] = ["agendar", "marcar consulta", "horário", "encaixe", "remarcar", "desmarcar"],
        ["recepcao"] = ["chegada", "check-in", "fila", "espera"],
        ["recepcao/pacientes"] = ["ficha", "cadastro de paciente", "novo paciente", "prontuário"],
        ["recepcao/caixa"] = ["recebimento", "receber do paciente", "pix", "cartão", "dinheiro", "troco", "recibo"],
        ["caixa"] = ["caixa", "fechar o caixa", "abrir o caixa", "sangria", "recibo"],
        ["receber"] = ["recebimento", "a receber", "cobrar", "boleto", "inadimplente"],
        ["pagar"] = ["boleto", "fornecedor", "despesa", "conta de luz"],
        ["cobranca"] = ["atraso", "devedor", "inadimplente", "cobrar"],
        ["repasses"] = ["repasse", "pagamento do médico", "comissão"],
        ["fechamento"] = ["fechar o mês"],
        ["faturamento/guias"] = ["guia", "tiss", "convênio", "carteirinha"],
        ["faturamento/glosas"] = ["glosa", "recurso"],
        ["relatorios"] = ["relatório", "produção"],
        ["indicadores"] = ["meta", "ticket médio", "faltas"],
        ["recados"] = ["recado", "mensagem", "aviso"],
    };

    public static IEnumerable<ItemDoMenu> Todos => Grupos.SelectMany(g => g.Itens);

    /// <summary>
    /// O menu de quem está na tela: só o item cuja tela a pessoa pode abrir (a permissão é a que a PRÓPRIA tela exige,
    /// <see cref="PermissaoDasTelas"/>; nunca o nome do perfil). O item "fase 2" (sem tela) fica só no módulo que sobrou
    /// com algum item de verdade; módulo sem item que abra some da sidebar. Vale para a sidebar e o Ctrl K.
    /// </summary>
    public static IReadOnlyList<GrupoDoMenu> VisiveisPara(IUsuarioAtual usuario) => VisiveisPara(href => PermissaoDasTelas.PodeAbrir(usuario, href));

    /// <summary>O mesmo filtro, com a pergunta "pode abrir este endereço?" vinda de fora (os testes usam).</summary>
    public static IReadOnlyList<GrupoDoMenu> VisiveisPara(Func<string, bool> podeAbrir)
    {
        ArgumentNullException.ThrowIfNull(podeAbrir);
        var visiveis = new List<GrupoDoMenu>();
        foreach (var grupo in Grupos)
        {
            // A função com outros endereços (o Caixa único) aparece para quem abre qualquer um deles e leva ao que a pessoa abre.
            var abrem = grupo.Itens.Where(i => !i.Fase2)
                .Select(i => i.Enderecos.FirstOrDefault(podeAbrir) is { } e ? (e == i.Href ? i : i with { Href = e }) : null)
                .OfType<ItemDoMenu>().ToList();
            if (abrem.Count == 0) continue;
            visiveis.Add(grupo with { Itens = abrem });
        }

        return visiveis;
    }

    /// <summary>As ações do Ctrl K que a pessoa pode fazer: abre a tela e tem a permissão do ato.</summary>
    public static IReadOnlyList<AcaoDoComando> AcoesPara(IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return Acoes.Where(a => PermissaoDasTelas.PodeAbrir(usuario, a.Href) && (a.Permissao is null || usuario.Pode(a.Permissao))).ToList();
    }

    /// <summary>O primeiro item que abre de verdade (o ícone da seção, com a sidebar recolhida, leva a ele).</summary>
    public static ItemDoMenu Entrada(GrupoDoMenu grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        return grupo.Itens.FirstOrDefault(i => !i.Fase2) ?? grupo.Itens[0];
    }

    /// <summary>A seção de um item (a sidebar abre esta e marca o item).</summary>
    public static GrupoDoMenu GrupoDe(ItemDoMenu? item) => GrupoDe(item, Grupos);

    /// <summary>O módulo de um item entre os que a pessoa vê (o primeiro, se o item não está entre eles).</summary>
    public static GrupoDoMenu GrupoDe(ItemDoMenu? item, IReadOnlyList<GrupoDoMenu> grupos)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        return grupos.FirstOrDefault(g => item is not null && g.Itens.Contains(item)) ?? (grupos.Count > 0 ? grupos[0] : Grupos[0]);
    }

    /// <summary>
    /// Os itens que a sidebar desenha SOLTOS, sem cabeçalho de grupo (pedido do dono, 17/11/2026: "side bar de início sem
    /// sentido"). Grupo com um item só (entre os que a pessoa vê) vira esse item; grupo cujo item tem o mesmo nome do grupo
    /// (Início › Início, Recados) vira os itens dele, um embaixo do outro, para o nome não se repetir. Vazio: o grupo é
    /// acordeão (aberto) ou pop-out (recolhido). Vale aberto e recolhido; recolhido, o item solto só leva e mostra a dica.
    /// </summary>
    public static IReadOnlyList<ItemDoMenu> ItensSoltos(GrupoDoMenu grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var abrem = grupo.Itens.Where(i => !i.Fase2).ToList();
        if (abrem.Count == 0) return [];
        if (grupo.Itens.Count == 1) return abrem;
        // Só grupo pequeno (até 2 itens, como Início › Início e Recados) vira itens soltos. Grupo grande com um item de mesmo nome
        // (Cadastros › Cadastros) continua grupo, com o título (D041, dossiê 20/11: os itens de Cadastros ficavam soltos no fim).
        return grupo.Itens.Count <= MaximoDeSoltosNoTrilho && grupo.Itens.Any(i => i.Rotulo == grupo.Titulo) ? abrem : [];
    }

    /// <summary>
    /// Os itens soltos no trilho (sidebar recolhida, 88 px). Lá cada item solto é um ícone com o nome por baixo, e nome longo
    /// não cabe ("Primeira configuração" saía "eira configur"; defeito D3 da v11). Por isso o trilho só solta grupo de até
    /// dois itens (Início e Recados; o grupo de um item mostra o nome do grupo). Grupo maior, como Cadastros, vira um ícone
    /// com o nome do grupo e o pop-out com os itens, igual aos outros módulos.
    /// </summary>
    public static IReadOnlyList<ItemDoMenu> ItensSoltosNoTrilho(GrupoDoMenu grupo)
    {
        var soltos = ItensSoltos(grupo);
        return soltos.Count <= MaximoDeSoltosNoTrilho ? soltos : [];
    }

    /// <summary>Até quantos itens soltos o trilho mostra antes de agrupar no pop-out.</summary>
    public const int MaximoDeSoltosNoTrilho = 2;

    /// <summary>Quantas pendências o módulo soma, pelas contagens dos itens dele.</summary>
    public static int Pendencias(GrupoDoMenu grupo, IReadOnlyDictionary<string, int> contagens)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        ArgumentNullException.ThrowIfNull(contagens);
        return grupo.Itens.Sum(i => i.ChaveDaContagem is { } c && contagens.TryGetValue(c, out var n) ? n : 0);
    }

    /// <summary>O item do menu de um endereço (o mais longo que casa), para marcar a página atual.</summary>
    public static ItemDoMenu? Do(string caminho)
    {
        var c = caminho.Split('?', '#')[0].Trim('/');
        // A ficha do paciente (pacientes/{id}) mora em Recepção › Pacientes; quem não vê a Recepção cai no Meu dia (MainLayout).
        if (c.StartsWith("pacientes/", StringComparison.Ordinal)) c = "recepcao/pacientes";
        return Todos.Select(i => (Item: i, Casa: i.Enderecos.Where(e => c == e || (e.Length > 0 && c.StartsWith(e + "/", StringComparison.Ordinal)))
                .Select(e => e.Length).DefaultIfEmpty(-1).Max()))
            .Where(x => x.Casa >= 0).OrderByDescending(x => x.Casa).Select(x => x.Item).FirstOrDefault();
    }
}
