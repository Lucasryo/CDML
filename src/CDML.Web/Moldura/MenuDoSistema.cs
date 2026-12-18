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
            Porta(PortasDaClinica.RecepcaoDoDia, "recepcao", atalho: 'R'),
            Porta(PortasDaClinica.Agenda, "calendario", "pedidos-do-portal", 'A'),
            new("recepcao/pacientes", "Pacientes", "pessoa", Atalho: 'P'),
            // Caixa simples (dono, 26/11/2026): o Caixa virou Entradas e saídas, uma tela só, sem abrir nem fechar. O /caixa antigo leva a ela.
            Porta(PortasDoFinanceiro.EntradasESaidas, "dinheiro", atalho: 'B'),   // v111: com a visão Radar do dia
            Porta(PortasDaClinica.ContatoComPacientes, "chat"),
            new("recepcao/pendencias", "Recados e pendências", "arquivo"),
            // v89 (dono, 28/11/2026): "Vendas" vira "Pacotes"; Orçamentos sai do menu (a rota segue abrindo para link antigo).
            new("pacotes", "Pacotes", "lote"),
        ]),
        // O consultório: o Meu dia (a fila de hoje, chamar e atender, e a semana). O atendimento abre do Meu dia.
        new("Consultório", "estetoscopio", "Atendimento clínico",
        [
            Porta(PortasDaClinica.MeuDia, "estetoscopio", atalho: 'M'),
            // v102 (dono, 02/12/2026): o médico acha o paciente e abre a ficha com o histórico (as evoluções importadas da Amplimed também).
            new("consultorio/pacientes", "Pacientes", "pessoa"),
            new("consultorio/sala", "Procedimentos", "material"),
            Porta(PortasDaClinica.Documentos, "arquivo", atalho: 'D'),
            // Um item só (v88): a mesma tela para a Recepção que anexa e para o Consultório, pela permissão; a rota velha da Recepção acende aqui.
            new("exames/importar", "Exames de imagem", "material", Outros: ["recepcao/exames-de-imagem"]),
        ]),
        new("Financeiro", "carteira", "Dinheiro da clínica",
        [
            Porta(PortasDoFinanceiro.ContasAReceber, "receber", "receber"),
            Porta(PortasDoFinanceiro.ContasAPagar, "pagar", "pagar"),
            // v120 (teste de uso leigo): Repasses sobe para o terceiro lugar. Em 1024 a barra mostra três funções; em quinto, ele
            // ficava no "Mais" e a gestora não o achava. Sem item novo: o menu segue com 30.
            Porta(PortasDoFinanceiro.Repasses, "repasse"),   // v121: com a visão "Valores do repasse"
            // v93 (dono, palavras simples): "Conciliação" vira "Conferir o extrato"; a palavra antiga segue achando a tela no Ctrl K.
            new("conciliacao", "Conferir o extrato", "conciliar", "conciliacao"),
            Porta(PortasDoFinanceiro.FluxoDeCaixa, "fluxo"),
            new("estoque", "Estoque", "material"),
            Porta(PortasDoFinanceiro.Fechamento, "cadeado"),
        ]),
        // Clínica popular, foco no particular: o convênio vem depois. Desligado em "O que a clínica usa?", o setor some.
        new("Convênios", "guia", "Guias e faturamento",
        [
            Porta(PortasDoFinanceiro.Convenios, "guia", "glosas"),
        ]),
        new("Gestão", "escudo", "Números e controle",
        [
            Porta(PortasDaAnaliseEGestao.NumerosERelatorios, "barras"),
            // v122: o resultado do mês e a projeção de caixa; a produção, a agenda e o ranking (só Master e Gerente).
            Porta(PortasDaAnaliseEGestao.ResultadoEProjecao, "sobe"),
            Porta(PortasDaAnaliseEGestao.ProducaoEAgenda, "painel"),
            Porta(PortasDaAnaliseEGestao.Auditoria, "relogio"),
        ]),
        new("Configuração", "ajustes", "Cadastros e ajustes",
        [
            Porta(PortasDaClinica.Equipe, "usuarios"),
            Porta(PortasDoFinanceiro.ServicosEPrecos, "dinheiro"),
            // v93 (adendo A, dono: "tudo perto um do outro"): como a clínica funciona, num lugar só (dados e timbre, horário e
            // feriados, salas, recebimentos). Cada aba aparece para quem abre a tela dela.
            Porta(PortasDaConfiguracao.AClinica, "predio"),
            // v93 (adendo A): Cadastros fica com plano de contas, centros de custo e clientes e fornecedores.
            new("configuracao/cadastros", "Financeiro: cadastros", "carteira"),
            // v93 (palavras simples): "Recursos" vira o nome do pop-out do primeiro dia.
            // v98 item 17: o Manual visual abre pelo "O que a clínica usa" e acende este item (o menu fica com 30).
            new("configuracao/recursos", "O que a clínica usa", "ajustes", Outros: ["configuracao/manual"]),
            Porta(PortasDaAnaliseEGestao.DadosEIntegracoes, "conciliar"),
        ]),
        // Treinamento (dono, 21/11/2026): os vídeos por perfil, para toda a equipe. Não é setor: o pé do trilho ("Ajuda").
        new(Ajuda, "lampada", "Aprender o sistema", [new("treinamento", "Treinamento", "lampada")]),
    ];

    /// <summary>
    /// O item de uma porta juntada (PortasJuntas, uma por área): leva à primeira visão e acende em todas (o mesmo que
    /// <see cref="GrupoDeVisoes.Contem"/>). A porta é a fonte única: aba nova na porta acende o item sem mexer aqui.
    /// </summary>
    private static ItemDoMenu Porta(GrupoDeVisoes g, string icone, string? contagem = null, char? atalho = null) =>
        new(g.Visoes[0].Endereco, g.Nome, icone, contagem, Atalho: atalho, Outros: [.. g.Visoes.Skip(1).Select(v => v.Endereco)]);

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
        // v93 (adendo A): o horário da clínica mora em A clínica › Horário e feriados; o endereço da v91 (Agenda) leva para lá.
        new("configuracao/a-clinica/horario", "Horário da clínica", "calendario", CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.ConfigurarAgenda),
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
        ["pacotes"] = ["pacote", "vender pacote", "sessões", "vendas"],
        ["configuracao/equipe"] = ["profissionais", "médico", "usuários", "acessos", "convidar", "senha"],
        // v93: um lugar só para tudo o que a clínica vende e quanto cobra; os nomes das telas antigas seguem achando a nova.
        ["configuracao/servicos-e-precos"] = ["especialidade", "especialidades", "consulta", "exame", "exames", "procedimento", "procedimentos e sessões", "sessão", "retorno",
            "pacote de sessões", "tabela de preço", "tabela do particular", "preço", "preço do convênio", "convênios e preços", "particular", "tuss", "código"],
        ["configuracao/a-clinica"] = ["dados da clínica", "timbre", "logo", "cnpj", "endereço", "horário da clínica", "feriado", "feriados", "sala", "salas",
            "recebimentos", "forma de pagamento", "maquininha", "pix", "conta do banco", "contas do balcão", "aviso do pacote"],
        ["configuracao/importar"] = ["importar", "planilha", "exportar", "integrações", "whatsapp", "e-mail"],
        ["consultorio/documentos"] = ["receita", "receituário", "atestado", "declaração", "pedido de exame", "laudo", "encaminhamento", "novo documento", "controle especial",
            "conferir documento", "código de conferência"],
        ["consultorio/documentos/emitidos"] = ["documentos emitidos", "imprimir laudo", "imprimir receita", "imprimir atestado", "reimprimir documento"],   // v118
        ["fluxo"] = ["previsão de caixa", "resultado", "dre"],
        ["fechamento"] = ["fechar o mês", "dmed", "contador"],
        ["recepcao/pacientes"] = ["ficha", "cadastro de paciente", "novo paciente", "prontuário"],
        ["recepcao/caixa"] = ["caixa", "entradas", "saídas", "recebimento", "receber do paciente", "pix", "cartão", "dinheiro", "troco", "recibo", "quem lançou", "saída"],
        ["receber"] = ["recebimento", "a receber", "boleto", "inadimplente", "atraso", "devedor", "notas fiscais", "nfs-e"],
        ["pagar"] = ["boleto", "fornecedor", "despesa", "conta de luz", "contas recorrentes", "repete todo mês"],
        ["repasses"] = ["repasse", "pagamento do médico", "comissão"],
        ["repasses/valores"] = ["valor do repasse", "regra de repasse", "quanto o médico recebe", "percentual do médico"],
        ["conciliacao"] = ["conciliação", "conciliar", "extrato", "banco", "ofx"],
        ["configuracao/cadastros"] = ["cadastros", "plano de contas", "centro de custo", "fornecedor", "cliente", "contraparte"],
        ["configuracao/recursos"] = ["recursos", "ligar tela", "desligar tela", "módulos"],
        ["faturamento"] = ["guia", "tiss", "convênio", "carteirinha", "autorização", "lote", "glosa", "recurso de glosa", "faturamento"],
        ["indicadores"] = ["meta", "ticket médio", "faltas", "relatório", "produção", "rdo", "indicadores"],
        ["gestao/resultado"] = ["resultado", "lucro", "sobra", "projeção", "caixa futuro", "dre"],
        ["gestao/producao"] = ["por profissional", "ocupação da agenda", "ranking", "cancelamentos", "dia da semana"],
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
            // v102: Consultório › Pacientes é a porta de quem atende e não vê a Recepção; quem já tem Recepção › Pacientes não ganha a segunda.
            var abrem = grupo.Itens.Where(i => !i.Fase2 && (i.Href != "consultorio/pacientes" || !podeAbrir("recepcao/pacientes")))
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
