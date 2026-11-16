using System.Text.Json;
using System.Text.Json.Serialization;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Especialidades;

/// <summary>Uma especialidade do catálogo: o nome e, para exibição, como se chama quem atende.</summary>
public sealed record EspecialidadeDoCatalogo(string Nome, string? Profissional);

/// <summary>Um exame do catálogo: onde é feito, como vai para a guia, a duração sugerida (só na clínica) e a especialidade sugerida.</summary>
public sealed record ExameDoCatalogo(string Nome, LocalDoAtendimento Onde, TipoDeAgendamento Natureza, int? Duracao, string? Especialidade);

/// <summary>
/// O catálogo inicial do que a clínica atende, lido do arquivo versionado <c>CatalogoInicialDaClinica.json</c> (embutido no
/// assembly). É DADO, fora do código de regra: a clínica confere e muda no cadastro. Nenhum código TUSS, nenhum preparo: a
/// clínica preenche. <see cref="Planejar"/> decide, sem banco, o que falta criar (a mesma conta no serviço e na prévia).
/// </summary>
public sealed class CatalogoInicialDaClinica
{
    public const string Recurso = "CDML.Aplicacao.CatalogoInicialDaClinica.json";

    private static readonly Lazy<CatalogoInicialDaClinica> Embutido = new(() =>
    {
        using var s = typeof(CatalogoInicialDaClinica).Assembly.GetManifestResourceStream(Recurso)
            ?? throw new InvalidOperationException($"O catálogo inicial ({Recurso}) não está embutido no assembly.");
        return Ler(s);
    });

    private CatalogoInicialDaClinica(int versao, IReadOnlyList<EspecialidadeDoCatalogo> especialidades, IReadOnlyList<ExameDoCatalogo> exames)
    {
        Versao = versao;
        Especialidades = especialidades;
        Exames = exames;
    }

    public int Versao { get; }

    public IReadOnlyList<EspecialidadeDoCatalogo> Especialidades { get; }

    public IReadOnlyList<ExameDoCatalogo> Exames { get; }

    /// <summary>O catálogo que vem com o sistema.</summary>
    public static CatalogoInicialDaClinica Padrao => Embutido.Value;

    /// <summary>Lê e confere um catálogo (o embutido ou outro, nos testes). Recusa o que a clínica não conseguiria cadastrar.</summary>
    public static CatalogoInicialDaClinica Ler(Stream json)
    {
        var arquivo = JsonSerializer.Deserialize<Arquivo>(json, Opcoes) ?? throw new InvalidDataException("O catálogo inicial está vazio.");
        var especialidades = (arquivo.Especialidades ?? []).Select(e => new EspecialidadeDoCatalogo(
            EspecialidadeDaClinica.Limpar(e.Nome) ?? throw new InvalidDataException("Há especialidade sem nome no catálogo."), EspecialidadeDaClinica.Limpar(e.Profissional))).ToList();
        var exames = (arquivo.Exames ?? []).Select(x =>
        {
            var nome = (x.Nome ?? string.Empty).Trim();
            var onde = x.Onde switch
            {
                "clinica" => LocalDoAtendimento.NaClinica,
                "parceria" => LocalDoAtendimento.EmParceria,
                _ => throw new InvalidDataException($"\"{nome}\": onde é feito tem de ser \"clinica\" ou \"parceria\"."),
            };
            if (!Enum.TryParse<TipoDeAgendamento>(x.Natureza, out var natureza) || !Enum.IsDefined(natureza))
            {
                throw new InvalidDataException($"\"{nome}\": natureza desconhecida ({x.Natureza}).");
            }

            if (onde == LocalDoAtendimento.NaClinica && x.Duracao is null)
            {
                throw new InvalidDataException($"\"{nome}\": o exame feito na clínica precisa da duração sugerida.");
            }

            return new ExameDoCatalogo(nome, onde, natureza, x.Duracao, EspecialidadeDaClinica.Limpar(x.Especialidade));
        }).ToList();

        var catalogo = new CatalogoInicialDaClinica(arquivo.Versao, especialidades, exames);
        catalogo.Conferir();
        return catalogo;
    }

    /// <summary>
    /// O que falta criar, dados os nomes que a clínica já tem (ativos ou não, sem diferença de maiúscula). Nunca duplica; o tipo
    /// leva o nome da especialidade como está no cadastro (ou como será criado agora).
    /// </summary>
    public PlanoDoCatalogo Planejar(IEnumerable<string> especialidadesExistentes, IEnumerable<string> tiposExistentes)
    {
        var existentes = especialidadesExistentes.ToList();
        var tipos = tiposExistentes.ToList();
        var novas = Especialidades.Where(e => !existentes.Any(x => EspecialidadeDaClinica.MesmoNome(x, e.Nome))).ToList();
        var jaHaviaEsp = Especialidades.Except(novas).Select(e => e.Nome).ToList();
        string? NomeNoCadastro(string? sugerida) =>
            sugerida is null ? null : existentes.FirstOrDefault(x => EspecialidadeDaClinica.MesmoNome(x, sugerida)) ?? sugerida;
        var novosTipos = Exames.Where(x => !tipos.Any(t => EspecialidadeDaClinica.MesmoNome(t, x.Nome)))
            .Select(x => x with { Especialidade = NomeNoCadastro(x.Especialidade) }).ToList();
        var jaHaviaTipos = Exames.Where(x => tipos.Any(t => EspecialidadeDaClinica.MesmoNome(t, x.Nome))).Select(x => x.Nome).ToList();
        return new PlanoDoCatalogo(novas, jaHaviaEsp, novosTipos, jaHaviaTipos);
    }

    /// <summary>O tipo de atendimento que o exame do catálogo vira (sem código TUSS nem preparo: a clínica preenche).</summary>
    public static TipoDeAtendimentoDaAgenda TipoDe(ExameDoCatalogo exame, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(exame);
        return TipoDeAtendimentoDaAgenda.Criar(exame.Nome, exame.Natureza, exame.Duracao ?? TipoDeAtendimentoDaAgenda.DuracaoDaParceria, exame.Especialidade, null, null,
            autor, agora, exame.Onde);
    }

    private void Conferir()
    {
        if (Especialidades.Count == 0 || Exames.Count == 0)
        {
            throw new InvalidDataException("O catálogo inicial precisa de especialidades e de exames.");
        }

        var repetida = Especialidades.GroupBy(e => e.Nome, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repetida is not null)
        {
            throw new InvalidDataException($"Especialidade repetida no catálogo: {repetida.Key}.");
        }

        var repetido = Exames.GroupBy(e => e.Nome, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repetido is not null)
        {
            throw new InvalidDataException($"Exame repetido no catálogo: {repetido.Key}.");
        }

        foreach (var x in Exames.Where(x => x.Especialidade is not null && !Especialidades.Any(e => EspecialidadeDaClinica.MesmoNome(e.Nome, x.Especialidade))))
        {
            throw new InvalidDataException($"\"{x.Nome}\" sugere a especialidade {x.Especialidade}, que não está no catálogo.");
        }

        // As regras do domínio valem para o catálogo também (nome, tamanho, duração): o que não passaria na tela não entra aqui.
        var autor = new Autor(null, "Catálogo");
        foreach (var e in Especialidades)
        {
            try
            {
                EspecialidadeDaClinica.Criar(e.Nome, e.Profissional, 0, autor, DateTimeOffset.UnixEpoch);
            }
            catch (RegraVioladaException ex)
            {
                throw new InvalidDataException($"Especialidade \"{e.Nome}\": {ex.Message}", ex);
            }
        }

        foreach (var x in Exames)
        {
            try
            {
                TipoDe(x, autor, DateTimeOffset.UnixEpoch);
            }
            catch (RegraVioladaException ex)
            {
                throw new InvalidDataException($"Exame \"{x.Nome}\": {ex.Message}", ex);
            }
        }
    }

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private sealed class Arquivo
    {
        [JsonPropertyName("versao")]
        public int Versao { get; set; }

        [JsonPropertyName("especialidades")]
        public List<EspecialidadeNoArquivo>? Especialidades { get; set; }

        [JsonPropertyName("exames")]
        public List<ExameNoArquivo>? Exames { get; set; }
    }

    private sealed class EspecialidadeNoArquivo
    {
        public string? Nome { get; set; }

        public string? Profissional { get; set; }
    }

    private sealed class ExameNoArquivo
    {
        public string? Nome { get; set; }

        public string? Onde { get; set; }

        public string? Natureza { get; set; }

        public int? Duracao { get; set; }

        public string? Especialidade { get; set; }
    }
}

/// <summary>O que o catálogo cria e o que já existia (pelo nome).</summary>
public sealed record PlanoDoCatalogo(
    IReadOnlyList<EspecialidadeDoCatalogo> EspecialidadesNovas,
    IReadOnlyList<string> EspecialidadesQueJaExistiam,
    IReadOnlyList<ExameDoCatalogo> ExamesNovos,
    IReadOnlyList<string> ExamesQueJaExistiam);
