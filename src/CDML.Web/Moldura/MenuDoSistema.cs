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

/// <summary>Um setor: nome curto (no trilho), ícone, o subtítulo (para o leitor de tela) e as funções dele (na barra do topo).</summary>
public sealed record GrupoDoMenu(string Titulo, string Icone, string Subtitulo, IReadOnlyList<ItemDoMenu> Itens);

/// <summary>Uma ação do comando Ctrl K que não é só "ir para": abre a tela já no formulário.</summary>
/// <param name="Permissao">A permissão do ato (além da de abrir a tela): sem ela, a ação não aparece no Ctrl K.</param>
public sealed record AcaoDoComando(string Href, string Rotulo, string Icone, string? Permissao = null);

/// <summary>
/// O menu do sistema: os setores e as funções de cada um. Todo item leva a uma tela de verdade; o que ainda não existe
/// (Fase2) não aparece.
/// </summary>
public static class MenuDoSistema
{
    /// <summary>
    /// A navegação por SETOR (dono, 25/11/2026, opção A): o trilho à esquerda mostra os setores, e a barra do topo, as funções do
    /// setor da tela aberta. v88 (dono, 28/11/2026, "Tudo até segunda"): o menu caiu de 55 para 30 itens, juntando telas que
    /// respondem à mesma pergunta. Cada tela juntada continua na rota dela (favorito, aviso e sino seguem) e mostra as abas da
    /// porta (PortaComVisoes); o item do menu leva à primeira visão que a pessoa abre e fica aceso em todas (<see cref="ItemDoMenu.Outros"/>).
    /// Primeira configuração saiu do menu: fica no cartão "Termine a configuração" do Início.
    /// </summary>
    public static readonly IReadOnlyList<GrupoDoMenu> Grupos =
    [
        new("Início", "inicio", "Visão geral", [new("", "Início", "inicio", Atalho: 'I'), new("recados", "Recados", "sino")]),
        new("Recepção", "recepcao", "Atendimento ao paciente",
        [
            new("recepcao", "Recepção do dia", "recepcao", Atalho: 'R', Outros: ["recepcao/mesa", "recepcao/salas"]),
            new("recepcao/agenda", "Agenda", "calendario", "pedidos-do-portal", Atalho: 'A', Outros: ["recepcao/pedidos-do-portal"]),
            new("recepcao/pacientes", "Pacientes", "pessoa", Atalho: 'P'),
            // Caixa simples (dono, 26/11/2026): o Caixa virou Entradas e saídas, uma tela só, sem abrir nem fechar. O /caixa antigo leva a ela.
            new("recepcao/caixa", "Entradas e saídas", "dinheiro", Atalho: 'B'),
            new("recepcao/rodada", "Contato com pacientes", "chat", Outros: ["recepcao/conversas", "recepcao/retencao"]),
            new("recepcao/pendencias", "Recados e pendências", "arquivo"),
            new("recepcao/orcamentos", "Vendas", "lote", Outros: ["pacotes"]),
            // Rodada v84: a mesma tela do Consultório, para a Recepção que anexa (o Profissional não ganha o setor Recepção).
            new("recepcao/exames-de-imagem", "Exames de imagem", "material"),
        ]),
        // O consultório: o Meu dia (a fila de hoje, chamar e atender, e a semana). O atendimento abre do Meu dia.
        new("Consultório", "estetoscopio", "Atendimento clínico",
        [
            new("consultorio", "Meu dia", "estetoscopio", Atalho: 'M', Outros: ["minha-agenda"]),
            new("consultorio/sala", "Procedimentos", "material"),
            new("consultorio/documentos", "Documentos", "arquivo", Atalho: 'D', Outros: ["consultorio/conferir"]),
            new("exames/importar", "Exames de imagem", "material"),
        ]),
        new("Financeiro", "carteira", "Dinheiro da clínica",
        [
            new("receber", "Contas a receber", "receber", "receber", Outros: ["cobranca", "notas-fiscais"]),
            new("pagar", "Contas a pagar", "pagar", "pagar", Outros: ["recorrentes"]),
            new("conciliacao", "Conciliação", "conciliar", "conciliacao"),
            new("fluxo", "Fluxo de caixa", "fluxo", Outros: ["previsao"]),
            new("repasses", "Repasses", "repasse"),
            new("estoque", "Estoque", "material"),
            new("fechamento", "Fechamento do mês", "cadeado", Outros: ["dmed"]),
        ]),
        // Clínica popular, foco no particular: o convênio vem depois. Desligado em "O que a clínica usa?", o setor some.
        new("Convênios", "guia", "Guias e faturamento",
        [
            new("faturamento", "Convênios", "guia", "glosas", Outros: ["faturamento/guias", "faturamento/autorizacoes", "faturamento/lotes", "faturamento/glosas"]),
        ]),
        new("Gestão", "escudo", "Números e controle",
        [
            new("indicadores", "Números e relatórios", "barras", Outros: ["relatorios"]),
            new("gestao/auditoria", "Auditoria", "relogio", Outros: ["gestao/leituras-do-prontuario"]),
        ]),
        new("Configuração", "ajustes", "Cadastros e ajustes",
        [
            new("configuracao/profissionais", "Equipe", "usuarios", Outros: ["acessos"]),
            new("configuracao/particular", "Serviços e preços", "dinheiro", Outros: ["configuracao/especialidades", "configuracao/convenios"]),
            new("configuracao/cadastros", "Cadastros", "predio"),
            new("configuracao/recursos", "Recursos", "ajustes"),
            new("configuracao/importar", "Dados e integrações", "conciliar", Outros: ["configuracao/exportar", "configuracao/integracoes"]),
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
        new("recepcao/caixa?acao=saida", "Lançar saída", "pagar", CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.ReceberNoBalcao),
        new("exames/importar?acao=importar", "Importar exame (DICOM)", "enviar", CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Anexar),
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
        ["exames/importar"] = ["dicom", "imagem", "imagens", "raio x", "raio-x", "tomografia", "ressonância", "ultrassom", "exame de imagem", "zip do exame"],
        ["consultorio"] = ["atender", "chamar paciente", "consulta", "atendimento", "evolução", "prontuário", "minha agenda", "semana"],
        ["recepcao/agenda"] = ["agendar", "marcar consulta", "horário", "encaixe", "remarcar", "desmarcar", "bloquear horário", "pedidos do portal"],
        // v88: as telas juntadas continuam achadas pelo nome de antes.
        ["recepcao"] = ["chegada", "check-in", "fila", "espera", "receber", "faltou", "mesa do dia", "profissionais do dia", "linha do tempo", "retornos",
            "imprevisto", "atraso do médico", "salas", "painel de chamada", "chegou sem horário"],
        ["recepcao/rodada"] = ["rodada do dia", "confirmar", "whatsapp", "conversas", "pacientes para voltar", "retenção", "crm"],
        ["recepcao/orcamentos"] = ["orçamento", "pacotes", "pacote", "vender pacote"],
        ["configuracao/profissionais"] = ["profissionais", "médico", "usuários", "acessos", "convidar", "senha"],
        ["configuracao/particular"] = ["tabela do particular", "preço", "especialidades", "exames", "convênios e preços", "tuss"],
        ["configuracao/importar"] = ["importar", "planilha", "exportar", "integrações", "pix", "e-mail"],
        ["consultorio/documentos"] = ["receita", "receituário", "atestado", "declaração", "pedido de exame", "laudo", "encaminhamento", "novo documento", "controle especial",
            "conferir documento", "código de conferência"],
        ["fluxo"] = ["previsão de caixa", "resultado", "dre"],
        ["fechamento"] = ["fechar o mês", "dmed", "contador"],
        ["recepcao/pacientes"] = ["ficha", "cadastro de paciente", "novo paciente", "prontuário"],
        ["recepcao/caixa"] = ["caixa", "entradas", "saídas", "recebimento", "receber do paciente", "pix", "cartão", "dinheiro", "troco", "recibo", "quem lançou", "saída"],
        ["receber"] = ["recebimento", "a receber", "cobrar", "boleto", "inadimplente", "régua de cobrança", "atraso", "devedor", "notas fiscais", "nfs-e"],
        ["pagar"] = ["boleto", "fornecedor", "despesa", "conta de luz", "contas recorrentes", "repete todo mês"],
        ["repasses"] = ["repasse", "pagamento do médico", "comissão"],
        ["faturamento"] = ["guia", "tiss", "convênio", "carteirinha", "autorização", "lote", "glosa", "recurso de glosa", "faturamento"],
        ["indicadores"] = ["meta", "ticket médio", "faltas", "relatório", "produção", "rdo", "indicadores"],
        ["gestao/auditoria"] = ["quem fez", "quem leu o prontuário", "lgpd", "leituras"],
        ["recados"] = ["recado", "mensagem", "aviso"],
    };

    public static IEnumerable<ItemDoMenu> Todos => Grupos.SelectMany(g => g.Itens);

    /// <summary>
    /// O menu de quem está na tela: só o item cuja tela a pessoa pode abrir (a permissão é a que a PRÓPRIA tela exige,
    /// <see cref="PermissaoDasTelas"/>; nunca o nome do perfil). O item "fase 2" (sem tela) fica só no módulo que sobrou
    /// com algum item de verdade; setor sem item que abra some do trilho. Vale para o trilho, a barra do topo e o Ctrl K.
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

    /// <summary>O primeiro item que abre de verdade (o setor, no trilho e na barra do celular, leva a ele).</summary>
    public static ItemDoMenu Entrada(GrupoDoMenu grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        return grupo.Itens.FirstOrDefault(i => !i.Fase2) ?? grupo.Itens[0];
    }

    /// <summary>O setor de um item (o trilho marca este e a barra do topo mostra as funções dele).</summary>
    public static GrupoDoMenu GrupoDe(ItemDoMenu? item) => GrupoDe(item, Grupos);

    /// <summary>O módulo de um item entre os que a pessoa vê (o primeiro, se o item não está entre eles).</summary>
    public static GrupoDoMenu GrupoDe(ItemDoMenu? item, IReadOnlyList<GrupoDoMenu> grupos)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        return grupos.FirstOrDefault(g => item is not null && g.Itens.Contains(item)) ?? (grupos.Count > 0 ? grupos[0] : Grupos[0]);
    }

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
        // A folha A4 de um exame DICOM (consultorio/dicom/exame/{id}/folha) é de Exames de imagem, não do Meu dia.
        if (c.StartsWith("consultorio/dicom/", StringComparison.Ordinal)) c = "exames/importar";
        return Todos.Select(i => (Item: i, Casa: i.Enderecos.Where(e => c == e || (e.Length > 0 && c.StartsWith(e + "/", StringComparison.Ordinal)))
                .Select(e => e.Length).DefaultIfEmpty(-1).Max()))
            .Where(x => x.Casa >= 0).OrderByDescending(x => x.Casa).Select(x => x.Item).FirstOrDefault();
    }
}
