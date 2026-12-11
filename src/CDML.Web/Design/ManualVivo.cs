using System.Globalization;
using System.Text.RegularExpressions;

namespace CDML.Web.Design;

/// <summary>Um token de cor com o valor de cada tema (já sem var(): o hex, ou o valor cru quando não é hex).</summary>
public sealed record TokenDeCor(string Nome, string Claro, string Escuro);

/// <summary>Uma família de cores do manual: o título, para que serve e os prefixos dos tokens que entram nela.</summary>
public sealed record GrupoDeCor(string Titulo, string Uso, IReadOnlyList<string> Prefixos);

/// <summary>Um par texto/fundo (ou contorno/fundo) com o contraste mínimo: 4,5 para texto, 3 para contorno e ícone (AA).</summary>
public sealed record ParDeContraste(string Frente, string Fundo, double Minimo, string Onde);

/// <summary>O contraste medido de um par nos dois temas; nulo quando um dos lados não é hex.</summary>
public sealed record ContrasteMedido(ParDeContraste Par, double? Claro, double? Escuro)
{
    public bool Passa => Claro >= Par.Minimo && Escuro >= Par.Minimo;
}

/// <summary>
/// v98 (plano "páginas grandes", item 17): o manual vivo, num lugar só. As cores vêm do próprio tokens.css (nada copiado à mão),
/// os componentes aparecem desenhados pelo código de verdade, e as palavras são as mesmas da regra "palavra" do
/// tools/conferir-padroes.py. Os testes (ManualVisualTests) reprovam token sem família, par sem contraste AA, componente novo
/// fora do manual e palavra que divergir da regra.
/// </summary>
public static partial class ManualVivo
{
    public static readonly IReadOnlyList<GrupoDeCor> Grupos =
    [
        new("Ação", "A lagoa: botão principal, link, foco e seleção. A única cor de ação.", ["--cor-acao", "--cor-sobre-acao", "--cor-foco"]),
        new("Texto e números", "O grafite do texto, o suave para apoio e o valor em destaque.", ["--cor-texto", "--cor-valor"]),
        new("Fundo e superfícies", "A tela branca, a névoa das faixas, o véu atrás do pop-out.", ["--cor-fundo", "--cor-superficie", "--cor-hover", "--cor-sobreposicao", "--cor-veu"]),
        new("Fio", "O contorno de 1 px no lugar da sombra; o forte para campo e trilho.", ["--cor-borda", "--cor-fio"]),
        new("Estados", "Sucesso, atenção, erro e informação. Sempre com texto ou ícone, nunca só a cor.", ["--cor-sucesso", "--cor-atencao", "--cor-erro", "--cor-info", "--cor-neutro"]),
        new("Prazos", "Vencido, vence hoje e a vencer, nas listas de contas e guias.", ["--cor-vencido", "--cor-avencer", "--cor-hoje", "--cor-sobre-hoje", "--cor-sobre-vivo"]),
        new("Dinheiro que entra e sai", "Entrada, saída e o que acabou de entrar (a barra do dia).", ["--cor-entrada", "--cor-saida", "--cor-entrou", "--cor-barra"]),
        new("Destaque", "O cartão em destaque e o número-herói do painel.", ["--cor-destaque", "--cor-heroi"]),
        new("Menu", "O trilho dos setores e o item ativo (fundo, nunca faixa lateral).", ["--cor-nav"]),
        new("Convênio", "A origem do atendimento por convênio, nas listas.", ["--cor-origem-convenio"]),
        new("Carregando", "O esqueleto enquanto a lista chega.", ["--cor-esqueleto"]),
        new("Imagem médica", "O fundo preto do exame DICOM e os rótulos sobre ele.", ["--cor-imagem-medica"]),
        new("Marca", "O azul-marinho do logo: o único marinho permitido, e só no logo.", ["--cor-marca", "--cor-logo"]),
    ];

    public static readonly IReadOnlyList<ParDeContraste> Pares =
    [
        new("--cor-texto", "--cor-fundo", 4.5, "Texto na tela"),
        new("--cor-texto", "--cor-superficie-2", 4.5, "Texto na faixa e no cabeçalho da tabela"),
        new("--cor-texto-suave", "--cor-fundo", 4.5, "Texto de apoio"),
        new("--cor-texto-suave", "--cor-superficie-2", 4.5, "Texto de apoio na faixa"),
        new("--cor-acao-texto", "--cor-fundo", 4.5, "Link"),
        new("--cor-sobre-acao", "--cor-acao", 4.5, "Botão principal"),
        new("--cor-acao-texto", "--cor-acao-suave", 4.5, "Item selecionado"),
        new("--cor-sucesso-texto", "--cor-sucesso-fundo", 4.5, "Aviso e selo de sucesso"),
        new("--cor-atencao-texto", "--cor-atencao-fundo", 4.5, "Aviso e selo de atenção"),
        new("--cor-erro-texto", "--cor-erro-fundo", 4.5, "Aviso e selo de erro"),
        new("--cor-info-texto", "--cor-info-fundo", 4.5, "Aviso de informação"),
        new("--cor-neutro-texto", "--cor-neutro-fundo", 4.5, "Selo neutro"),
        new("--cor-vencido-texto", "--cor-vencido-fundo", 4.5, "Prazo vencido"),
        new("--cor-hoje-texto", "--cor-hoje-fundo", 4.5, "Vence hoje"),
        new("--cor-avencer-texto", "--cor-avencer-fundo", 4.5, "A vencer"),
        new("--cor-entrou-texto", "--cor-entrou-fundo", 4.5, "Acabou de entrar"),
        new("--cor-destaque-texto", "--cor-destaque-fundo", 4.5, "Cartão em destaque"),
        new("--cor-nav-texto-ativo", "--cor-nav-fundo-ativo", 4.5, "Item ativo do menu"),
        new("--cor-origem-convenio-texto", "--cor-origem-convenio-fundo", 4.5, "Origem convênio"),
        new("--cor-sobre-hoje", "--cor-hoje-vivo", 4.5, "Número sobre o amarelo de hoje"),
        new("--cor-sobre-vivo", "--cor-vencido-vivo", 4.5, "Número sobre o vermelho de vencido"),
        new("--cor-borda-controle", "--cor-fundo", 3, "Contorno de campo"),
        new("--cor-foco", "--cor-fundo", 3, "Anel de foco"),
        new("--cor-erro", "--cor-fundo", 3, "Ícone de erro"),
    ];

    /// <summary>As trocas da regra "palavra" (tools/conferir-padroes.py), na mesma ordem e com o mesmo texto: "evite → use".</summary>
    public static readonly IReadOnlyList<string> Palavras =
    [
        "contraparte → cliente ou fornecedor",
        "competência → mês",
        "vigência/vigente → vale desde/valendo",
        "conciliação → conferir o extrato",
        "estorno/estornar → devolução/devolver",
        "baixar a guia/guia baixada → registrar a guia/guia registrada",
        "inadimplência → em atraso",
        "TUSS → código (\"o código TUSS do convênio\")",
        "CBO → código da profissão (CBO)",
        "natureza → tipo",
        "especialidade → tipo de atendimento ou profissional",
        "retorno grátis → o retorno é um tipo de atendimento com preço próprio",
    ];

    /// <summary>Como o sistema escreve (regras do dono). Curtas: cada uma cabe numa linha.</summary>
    public static readonly IReadOnlyList<(string Regra, string Exemplo)> ComoEscrever =
    [
        ("O botão diz o que faz, com o verbo.", "Receber R$ 180,00 · Marcar como faltou"),
        ("O erro diz o que fazer, junto do campo.", "Falta o CPF para emitir a nota."),
        ("Vazio, carregando e falha têm caras diferentes.", "Nenhuma conta vence esta semana. · Os dados não foram lidos."),
        ("A tela diz a verdade: pronto não é enviado.", "Pronta para enviar · Enviada em 30/11"),
        ("Sem parágrafo explicativo: o rótulo basta.", "Vence em 3 dias"),
        ("Sem dado de paciente em aviso, relato ou registro.", "R-20261130-1402-7KQ2"),
    ];

    /// <summary>Os componentes desenhados na tela do manual (o teste confere que cada um aparece em ManualVisual.razor).</summary>
    public static readonly IReadOnlyList<string> Mostrados =
    [
        "Botao", "Aviso", "Selo", "Icone", "Dica", "CampoTexto", "AreaDeTexto", "CampoDinheiro", "CampoSegmentado", "Interruptor", "Medidor",
        "AnelDeProgresso", "Passos", "Esqueleto", "EstadoVazio", "VazioDoFiltro", "Valor", "Variacao",
        "Logotipo", "CabecalhoDaPagina", "ParteSegura",
    ];

    /// <summary>Os que dependem de dados, de diálogo, da moldura ou da folha A4: ficam nas telas e nos testes delas.</summary>
    public static readonly IReadOnlyDictionary<string, string> NasTelas = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Abas"] = "lista com contagem", ["PixConferido"] = "receber no balcão e pacotes (Design/Pix)", ["AjudaDaTela"] = "o ? de cada tela", ["AssinaturaDaFolha"] = "folha A4",
        ["BarraDeFiltros"] = "lista", ["Busca"] = "lista", ["Calendario"] = "agenda", ["CamadaDeDialogos"] = "moldura", ["GuardaDoDigitado"] = "sem desenho: o digitado que volta depois da queda (v113; Atendimento e Novo documento)",
        ["Campo"] = "moldura dos campos (já aparece em cada campo)", ["CampoData"] = "formulário", ["EscolhaDoDia"] = "título do dia da Recepção do dia e da Agenda (v103)", ["CampoEscolha"] = "formulário",
        ["CampoSelecao"] = "formulário", ["CartaoDaPessoa"] = "ficha", ["CartaoEmDestaque"] = "painel", ["Celula"] = "tabela", ["CelulaEditavel"] = "tabela (v113: o preço em Serviços e preços, o mínimo do Estoque)",
        ["ChipDePrazo"] = "contas", ["ConferidosDoFluxo"] = "guia", ["Contagem"] = "abas", ["DetalheNoLugar"] = "pop-out",
        ["FaixaDeAcao"] = "lista", ["FalhaAoCarregar"] = "a falha de verdade (os testes reprovam tela aberta em falha)", ["FalhaDeApoio"] = "a falha de uma leitura de apoio (filtro, campo)", ["FaixaDeIndicadores"] = "painel", ["Filtro"] = "lista", ["Flutuante"] = "pop-out",
        ["FluxoGuiado"] = "guia", ["GraficoDeBarras"] = "análise", ["GraficoLinha"] = "análise", ["Indicador"] = "painel",
        ["InstalarApp"] = "moldura", ["LinhasLeves"] = "extrato (v113: acima de 150 linhas, só as que estão à vista)", ["LinhaDeTendencia"] = "análise", ["LinhaDoResumo"] = "pop-out", ["MaisAcoes"] = "pop-out",
        ["MenuDaLinha"] = "lista", ["MenuDeChip"] = "lista", ["OSistemaNotou"] = "painel", ["Paginacao"] = "lista",
        ["PilulasDoFluxo"] = "guia", ["ListaDeEscolha"] = "guia (v108: pacientes de hoje, modelos)", ["GradeDeOpcoes"] = "guia (v108: tipo de documento)", ["EscolhaDeHorario"] = "guia (v108: Agendar e Remarcar)", ["PopOut"] = "pop-out", ["RecursoDesligado"] = "recursos", ["ResumoDaAcao"] = "pop-out",
        ["ParDaFolha"] = "folha A4 (o paciente em linha corrida)", ["RodapeDaClinica"] = "folha A4", ["SeletorDePeriodo"] = "análise",
        ["SugestaoDoFluxo"] = "guia", ["TabelaExtrato"] = "extrato", ["TimbreDaFolha"] = "folha A4",
        ["TitulosDoPopout"] = "pop-out", ["Trilha"] = "painel (Trilha viva)", ["VistaNoLugar"] = "pop-out",
    };

    /// <summary>O tokens.css embutido no build (o mesmo arquivo do wwwroot): vale quando o servido não é achado.</summary>
    public static string? TokensEmbutidos()
    {
        using var s = typeof(ManualVivo).Assembly.GetManifestResourceStream("Manual.tokens.css");
        if (s is null) return null;
        using var leitor = new StreamReader(s);
        return leitor.ReadToEnd();
    }

    /// <summary>A família de um token: o prefixo mais longo que casa (o token inteiro ou o prefixo seguido de "-").</summary>
    public static GrupoDeCor? GrupoDe(string token) => Grupos
        .SelectMany(g => g.Prefixos.Select(p => (g, p)))
        .Where(x => token == x.p || token.StartsWith(x.p + "-", StringComparison.Ordinal))
        .OrderByDescending(x => x.p.Length)
        .Select(x => x.g)
        .FirstOrDefault();

    /// <summary>
    /// Lê os tokens de cor do tokens.css nos dois temas. Cada bloco vale na ordem do arquivo; o do escuro só no escuro, o de
    /// movimento e o de @media nunca (não trazem cor). var(--x) é resolvido; o que não é hex fica como está.
    /// </summary>
    public static IReadOnlyList<TokenDeCor> LerCores(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        var semComentario = Comentario().Replace(css, string.Empty);
        var claro = new Dictionary<string, string>(StringComparer.Ordinal);
        var escuro = new Dictionary<string, string>(StringComparer.Ordinal);
        var ordem = new List<string>();
        foreach (Match bloco in Bloco().Matches(semComentario))
        {
            var seletor = bloco.Groups["seletor"].Value.Trim();
            if (seletor.Contains('@', StringComparison.Ordinal) || seletor.Contains("movimento", StringComparison.Ordinal)) continue;
            var soEscuro = seletor.Contains("\"escuro\"", StringComparison.Ordinal);
            foreach (Match d in Declaracao().Matches(bloco.Groups["corpo"].Value))
            {
                var (nome, valor) = (d.Groups["nome"].Value, d.Groups["valor"].Value.Trim());
                if (!ordem.Contains(nome)) ordem.Add(nome);
                escuro[nome] = valor;
                if (!soEscuro) claro[nome] = valor;
            }
        }
        return ordem.Select(n => new TokenDeCor(n, Resolver(claro, n), Resolver(escuro, n))).ToList();
    }

    /// <summary>Mede cada par nos dois temas.</summary>
    public static IReadOnlyList<ContrasteMedido> Medir(IReadOnlyList<TokenDeCor> cores)
    {
        var porNome = cores.ToDictionary(c => c.Nome, StringComparer.Ordinal);
        double? Em(ParDeContraste p, Func<TokenDeCor, string> tema) =>
            porNome.TryGetValue(p.Frente, out var a) && porNome.TryGetValue(p.Fundo, out var b) ? Contraste(tema(a), tema(b)) : null;
        return Pares.Select(p => new ContrasteMedido(p, Em(p, c => c.Claro), Em(p, c => c.Escuro))).ToList();
    }

    /// <summary>O contraste WCAG entre duas cores hex (#RGB ou #RRGGBB); nulo se uma não é hex.</summary>
    public static double? Contraste(string a, string b)
    {
        if (Luminancia(a) is not { } la || Luminancia(b) is not { } lb) return null;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double? Luminancia(string cor)
    {
        if (!Hex().IsMatch(cor)) return null;
        var h = cor[1..];
        if (h.Length == 3) h = string.Concat(h.Select(c => new string(c, 2)));
        double Canal(int i)
        {
            var c = int.Parse(h.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal(0) + 0.7152 * Canal(2) + 0.0722 * Canal(4);
    }

    private static string Resolver(Dictionary<string, string> tema, string nome)
    {
        var valor = tema.GetValueOrDefault(nome, string.Empty);
        for (var i = 0; i < 10 && Var().Match(valor) is { Success: true } m; i++) valor = tema.GetValueOrDefault(m.Groups[1].Value, valor);
        return valor;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline, 1000)] private static partial Regex Comentario();
    [GeneratedRegex(@"(?<seletor>[^{}]+)\{(?<corpo>[^{}]*)\}", RegexOptions.None, 1000)] private static partial Regex Bloco();
    [GeneratedRegex(@"(?<nome>--cor-[a-z0-9-]+)\s*:\s*(?<valor>[^;]+);", RegexOptions.None, 1000)] private static partial Regex Declaracao();
    [GeneratedRegex(@"^var\((--[a-z0-9-]+)\)$", RegexOptions.None, 1000)] private static partial Regex Var();
    [GeneratedRegex(@"^#([0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$", RegexOptions.None, 1000)] private static partial Regex Hex();
}
