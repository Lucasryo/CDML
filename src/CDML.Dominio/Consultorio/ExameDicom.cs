using System.Globalization;
using System.Text;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// Um exame de imagem (DICOM) guardado na ficha (dono, 27/11/2026, rodada v84): a clínica põe o zip que sai da máquina, escolhe as
/// imagens e o sistema gera a folha A4 em PDF para imprimir e entregar (também no portal). O zip original NÃO fica: ficam as imagens
/// escolhidas (PNG, <see cref="ImagemDoExameDicom"/>) e o PDF (um anexo da ficha, <see cref="AnexoDoPdfId"/>).
/// </summary>
public sealed class ExameDicom
{
    public const int DescricaoMaxima = 200;
    public const int NomeNoExameMaximo = 200;

    private readonly List<ImagemDoExameDicom> _imagens = [];

    private ExameDicom()
    {
        Descricao = string.Empty;
        Modalidade = string.Empty;
        GuardadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid? AtendimentoId { get; private set; }

    public string Descricao { get; private set; }

    /// <summary>As modalidades do exame (CT, MR, US, CR, DX...), separadas por vírgula.</summary>
    public string Modalidade { get; private set; }

    public DateOnly? DataDoExame { get; private set; }

    /// <summary>1, 2, 4, 6 ou 9 imagens por folha.</summary>
    public int ImagensPorFolha { get; private set; }

    public Guid AnexoDoPdfId { get; private set; }

    /// <summary>O PDF está nos documentos do portal do paciente.</summary>
    public bool NoPortal { get; private set; }

    /// <summary>O nome que vinha no DICOM não batia com a ficha e quem guardou confirmou mesmo assim.</summary>
    public bool PacienteDiferenteConfirmado { get; private set; }

    public string? NomeNoExame { get; private set; }

    public Guid? GuardadoPorId { get; private set; }

    public string GuardadoPorNome { get; private set; }

    public DateTimeOffset GuardadoEm { get; private set; }

    public IReadOnlyList<ImagemDoExameDicom> Imagens => _imagens;

    public static ExameDicom Guardar(Guid pacienteId, Guid? atendimentoId, string? descricao, string? modalidade, DateOnly? dataDoExame, int imagensPorFolha,
        Guid anexoDoPdfId, bool noPortal, bool pacienteDiferenteConfirmado, string? nomeNoExame, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!RegrasDoExameDicom.LayoutsPermitidos.Contains(imagensPorFolha))
        {
            throw new RegraVioladaException("Escolha 1, 2, 4, 6 ou 9 imagens por folha.", "layout");
        }

        return new ExameDicom
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, AtendimentoId = atendimentoId,
            Descricao = Cortar(string.IsNullOrWhiteSpace(descricao) ? "Exame de imagem" : descricao.Trim(), DescricaoMaxima),
            Modalidade = Cortar((modalidade ?? string.Empty).Trim(), 60), DataDoExame = dataDoExame, ImagensPorFolha = imagensPorFolha,
            AnexoDoPdfId = anexoDoPdfId, NoPortal = noPortal, PacienteDiferenteConfirmado = pacienteDiferenteConfirmado,
            NomeNoExame = nomeNoExame is null ? null : Cortar(nomeNoExame, NomeNoExameMaximo),
            GuardadoPorId = autor.Id, GuardadoPorNome = autor.Nome, GuardadoEm = agora,
        };
    }

    public ImagemDoExameDicom AdicionarImagem(string chave, string legenda, int largura, int altura)
    {
        var imagem = ImagemDoExameDicom.Nova(Id, _imagens.Count + 1, chave, legenda, largura, altura);
        _imagens.Add(imagem);
        return imagem;
    }

    public void EnviarAoPortal() => NoPortal = true;

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    private static string Cortar(string s, int max) => s.Length <= max ? s : s[..max];
}

/// <summary>Uma imagem escolhida do exame (PNG guardado), na ordem da folha.</summary>
public sealed class ImagemDoExameDicom
{
    public const int LegendaMaxima = 120;

    private ImagemDoExameDicom()
    {
        Chave = string.Empty;
        Legenda = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ExameId { get; private set; }

    public int Ordem { get; private set; }

    /// <summary>A chave do arquivo no armazenamento (não é caminho de disco).</summary>
    public string Chave { get; private set; }

    public string Legenda { get; private set; }

    public int Largura { get; private set; }

    public int Altura { get; private set; }

    internal static ImagemDoExameDicom Nova(Guid exameId, int ordem, string chave, string legenda, int largura, int altura) => new()
    {
        Id = Guid.NewGuid(), ExameId = exameId, Ordem = ordem, Chave = chave,
        Legenda = legenda.Length <= LegendaMaxima ? legenda : legenda[..LegendaMaxima], Largura = largura, Altura = altura,
    };
}

/// <summary>
/// As regras do exame DICOM, puras e num lugar só: limites (zip, arquivos, descompressão), a conferência do paciente (nome e
/// nascimento do DICOM × ficha), a marcação padrão das miniaturas e a divisão em folhas.
/// </summary>
public static class RegrasDoExameDicom
{
    public const long ZipMaximo = 500L * 1024 * 1024;
    public const int ArquivosMaximos = 2000;

    /// <summary>Bomba de descompressão: o total descompactado e a razão de cada arquivo.</summary>
    public const long DescompactadoMaximo = 4L * 1024 * 1024 * 1024;
    public const int RazaoMaxima = 200;

    /// <summary>Um arquivo DICOM sozinho não passa disto (limite de memória da leitura).</summary>
    public const long ArquivoMaximo = 400L * 1024 * 1024;

    public const int MiniaturaLadoMaximo = 1024;
    public const int MarcadasMaximas = 48;
    public const int QuadrosChave = 5;

    /// <summary>Séries maiores que isto (e TC/RM) vêm só com uma amostra marcada quando o total passa de <see cref="MarcadasMaximas"/>.</summary>
    public const int SerieGrande = 12;

    public static readonly TimeSpan ImportacaoEsquecida = TimeSpan.FromHours(2);

    public static IReadOnlyList<int> LayoutsPermitidos { get; } = [1, 2, 4, 6, 9];

    /// <summary>
    /// O nome do DICOM (PN: "SOBRENOME^NOME^MEIO", ou "NOME SOBRENOME") bate com o da ficha: as mesmas palavras, sem acento e em
    /// qualquer ordem; ou todas as do exame (pelo menos duas) estão no nome da ficha (o nome abreviado da máquina). Nascimento: se os
    /// dois têm, têm de ser iguais. Sem nome no exame não há o que conferir (bate).
    /// </summary>
    public static bool PacienteBate(string? nomeNoExame, DateOnly? nascimentoNoExame, string nomeNaFicha, DateOnly? nascimentoNaFicha)
    {
        if (nascimentoNoExame is { } ne && nascimentoNaFicha is { } nf && ne != nf)
        {
            return false;
        }

        var doExame = Palavras(nomeNoExame);
        if (doExame.Count == 0)
        {
            return true;
        }

        var daFicha = Palavras(nomeNaFicha);
        return doExame.SetEquals(daFicha) || (doExame.Count >= 2 && doExame.IsSubsetOf(daFicha));
    }

    /// <summary>O nome do DICOM como se lê: "SILVA^ANA^MARIA" vira "ANA MARIA SILVA".</summary>
    public static string? NomeLegivel(string? pn)
    {
        if (string.IsNullOrWhiteSpace(pn))
        {
            return null;
        }

        var partes = pn.Split('=')[0].Split('^').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (partes.Count == 0)
        {
            return null;
        }

        return partes.Count == 1 ? partes[0] : string.Join(' ', partes.Skip(1).Append(partes[0]));
    }

    public static string AvisoDePacienteDiferente(string nomeNoExame, DateOnly? nascimentoNoExame, string nomeNaFicha, DateOnly? nascimentoNaFicha) =>
        $"O exame é de {nomeNoExame.ToUpperInvariant()}{Nascimento(nascimentoNoExame)}; a ficha é de {nomeNaFicha.ToUpperInvariant()}{Nascimento(nascimentoNaFicha)}. "
        + "Confira antes de guardar.";

    /// <summary>
    /// Quais imagens vêm marcadas: todas, se o total cabe em <see cref="MarcadasMaximas"/>; senão, as séries pequenas que não são TC/RM
    /// inteiras e, nas grandes, uma amostra igualmente espaçada, até o limite. Devolve, por série, os índices marcados.
    /// </summary>
    public static IReadOnlyList<IReadOnlySet<int>> Marcadas(IReadOnlyList<(string Modalidade, int Imagens)> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var total = series.Sum(s => s.Imagens);
        if (total <= MarcadasMaximas)
        {
            return series.Select(s => (IReadOnlySet<int>)Enumerable.Range(0, s.Imagens).ToHashSet()).ToList();
        }

        bool Grande((string Modalidade, int Imagens) s) => s.Imagens > SerieGrande || s.Modalidade is "CT" or "MR" or "PT" or "NM";
        var resultado = new IReadOnlySet<int>[series.Count];
        var restam = MarcadasMaximas;
        for (var i = 0; i < series.Count; i++)
        {
            if (Grande(series[i]))
            {
                continue;
            }

            var n = Math.Min(series[i].Imagens, Math.Max(0, restam));
            resultado[i] = Enumerable.Range(0, n).ToHashSet();
            restam -= n;
        }

        var grandes = Enumerable.Range(0, series.Count).Where(i => resultado[i] is null).ToList();
        foreach (var i in grandes)
        {
            var cota = grandes.Count == 0 ? 0 : Math.Max(1, restam / grandes.Count);
            resultado[i] = Amostra(series[i].Imagens, Math.Min(cota, Math.Max(0, restam)));
            restam -= resultado[i].Count;
        }

        return resultado;
    }

    /// <summary><paramref name="quantas"/> posições igualmente espaçadas entre 0 e <paramref name="total"/> − 1 (primeira e última incluídas).</summary>
    public static IReadOnlySet<int> Amostra(int total, int quantas)
    {
        if (total <= 0 || quantas <= 0)
        {
            return new HashSet<int>();
        }

        if (quantas >= total)
        {
            return Enumerable.Range(0, total).ToHashSet();
        }

        if (quantas == 1)
        {
            return new HashSet<int> { total / 2 };
        }

        return Enumerable.Range(0, quantas).Select(k => (int)Math.Round(k * (total - 1) / (double)(quantas - 1))).ToHashSet();
    }

    /// <summary>As imagens em folhas do layout (1, 2, 4, 6 ou 9 por folha).</summary>
    public static IReadOnlyList<IReadOnlyList<T>> EmFolhas<T>(IReadOnlyList<T> imagens, int porFolha)
    {
        ArgumentNullException.ThrowIfNull(imagens);
        if (!LayoutsPermitidos.Contains(porFolha))
        {
            throw new RegraVioladaException("Escolha 1, 2, 4, 6 ou 9 imagens por folha.", "layout");
        }

        return imagens.Chunk(porFolha).Select(c => (IReadOnlyList<T>)c).ToList();
    }

    /// <summary>Colunas e linhas da grade de cada layout (folha A4 em pé).</summary>
    public static (int Colunas, int Linhas) Grade(int porFolha) => porFolha switch
    {
        1 => (1, 1),
        2 => (1, 2),
        4 => (2, 2),
        6 => (2, 3),
        9 => (3, 3),
        _ => throw new RegraVioladaException("Escolha 1, 2, 4, 6 ou 9 imagens por folha.", "layout"),
    };

    /// <summary>O CPF só com os 6 dígitos do meio ("***.314.015-**"): separa homônimos sem expor o documento inteiro. Nulo sem CPF de 11 dígitos.</summary>
    public static string? CpfMascarado(string? documento)
    {
        var d = new string((documento ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return d.Length == 11 ? $"***.{d[3..6]}.{d[6..9]}-**" : null;
    }

    private static string Nascimento(DateOnly? d) => d is { } n ? $" (nasc. {n.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})" : string.Empty;

    private static HashSet<string> Palavras(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            return [];
        }

        var sb = new StringBuilder();
        foreach (var c in nome.Split('=')[0].Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
        }

        // Partículas ("DE", "DA", "DOS"...) ficam de fora: a máquina costuma tirá-las.
        string[] particulas = ["DE", "DA", "DO", "DAS", "DOS", "E"];
        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !particulas.Contains(p)).ToHashSet(StringComparer.Ordinal);
    }
}
