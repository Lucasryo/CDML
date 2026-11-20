using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Modelos;

/// <summary>Um modelo de evolução do catálogo: a especialidade, o nome e os campos (os próprios e os comuns, nessa ordem).</summary>
public sealed record ModeloDoCatalogo(Guid Id, string Especialidade, string Nome, IReadOnlyList<CampoNaTela> Campos);

/// <summary>
/// Os modelos de evolução por especialidade (fase 2 da nova evolução, dono, 20/11/2026): DADO, não código. Um JSON versionado
/// embutido (<c>CatalogoDeModelosDeEvolucao.json</c>), como o catálogo inicial das especialidades. A tela oferece o modelo da
/// especialidade e "Trocar modelo" entre os 12; na primeira gravação, o modelo vira um <see cref="ModeloDeFicha"/> da
/// especialidade (vale para todos os profissionais dela), que a clínica ajusta em Meus modelos, sem programador. A ficha
/// preenchida copia os campos como estavam (o modelo pode mudar depois; a evolução assinada não).
/// Os campos clínicos são proposta: revisão clínica pendente.
/// </summary>
public sealed class CatalogoDeModelosDeEvolucao
{
    public const string Recurso = "CDML.Aplicacao.CatalogoDeModelosDeEvolucao.json";

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNameCaseInsensitive = true };

    private static readonly Lazy<CatalogoDeModelosDeEvolucao> Embutido = new(() =>
    {
        using var s = typeof(CatalogoDeModelosDeEvolucao).Assembly.GetManifestResourceStream(Recurso)
            ?? throw new InvalidOperationException($"O catálogo de modelos de evolução ({Recurso}) não está embutido no assembly.");
        return Ler(s);
    });

    private CatalogoDeModelosDeEvolucao(int versao, IReadOnlyList<ModeloDoCatalogo> modelos)
    {
        Versao = versao;
        Modelos = modelos;
    }

    public int Versao { get; }

    public IReadOnlyList<ModeloDoCatalogo> Modelos { get; }

    /// <summary>O catálogo que vem com o sistema.</summary>
    public static CatalogoDeModelosDeEvolucao Padrao => Embutido.Value;

    /// <summary>O modelo da especialidade (sem diferença de maiúsculas); nulo quando o catálogo não tem.</summary>
    public ModeloDoCatalogo? Da(string? especialidade) =>
        especialidade is null ? null : Modelos.FirstOrDefault(m => string.Equals(m.Especialidade, especialidade.Trim(), StringComparison.OrdinalIgnoreCase));

    public ModeloDoCatalogo? PorId(Guid id) => Modelos.FirstOrDefault(m => m.Id == id);

    /// <summary>O modelo gravado nasceu deste catálogo (mesmo nome e especialidade): serve a qualquer profissional que o escolha.</summary>
    public bool EhDoCatalogo(string? nome, string? especialidade) =>
        Modelos.Any(m => string.Equals(m.Nome, nome, StringComparison.OrdinalIgnoreCase) && string.Equals(m.Especialidade, especialidade, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Junta o catálogo aos modelos gravados que a pessoa vê (uma regra, para o motor e a prévia): os do catálogo que ainda não
    /// viraram modelo gravado entram na lista ("Trocar modelo" entre as 12); sem modelo próprio de evolução, o sugerido passa a
    /// ser o da especialidade do profissional (o gravado do catálogo, senão o do catálogo).
    /// </summary>
    public (IReadOnlyList<ModeloDeFichaNaTela> Modelos, Dictionary<UsoDoModeloDeFicha, Guid> Sugerido) Juntar(
        IReadOnlyList<ModeloDeFichaNaTela> gravados, IReadOnlyDictionary<UsoDoModeloDeFicha, Guid> sugerido, string? especialidade)
    {
        ArgumentNullException.ThrowIfNull(gravados);
        ArgumentNullException.ThrowIfNull(sugerido);
        var deEvolucao = gravados.Where(m => m.Uso == UsoDoModeloDeFicha.Evolucao).ToList();
        var doCatalogo = Modelos
            .Where(c => !deEvolucao.Any(g => string.Equals(g.Nome, c.Nome, StringComparison.OrdinalIgnoreCase) && string.Equals(g.Especialidade, c.Especialidade, StringComparison.OrdinalIgnoreCase)))
            .Select(c => new ModeloDeFichaNaTela(c.Id, UsoDoModeloDeFicha.Evolucao, c.Nome, c.Especialidade, false, c.Campos));
        var novoSugerido = new Dictionary<UsoDoModeloDeFicha, Guid>(sugerido);
        if (!deEvolucao.Any(m => m.Meu))
        {
            var daEspecialidade = deEvolucao.FirstOrDefault(g => EhDoCatalogo(g.Nome, g.Especialidade) && string.Equals(g.Especialidade, especialidade, StringComparison.OrdinalIgnoreCase))?.Id
                ?? Da(especialidade)?.Id;
            if (daEspecialidade is { } id) novoSugerido[UsoDoModeloDeFicha.Evolucao] = id;
        }

        return ([.. gravados, .. doCatalogo], novoSugerido);
    }

    /// <summary>
    /// O que a triagem já mediu, pelo nome do campo do modelo (uma regra para o motor e para a tela): peso, altura, IMC (do peso e
    /// da altura), glicemia e pressão. Só o medido; sem triagem, vazio (nunca um palpite).
    /// </summary>
    public static IReadOnlyDictionary<string, string> JaMedido(decimal? peso, int? altura, int? glicemia, int? sistolica, int? diastolica)
    {
        var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        var medido = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (peso is { } p) medido["Peso"] = p.ToString("0.##", pt);
        if (altura is { } a) medido["Altura"] = a.ToString(pt);
        if (Dominio.Consultorio.RegrasDosSinais.Imc(peso, altura) is { } imc) medido["IMC"] = imc.ToString("0.#", pt);
        if (glicemia is { } g) medido["Glicemia"] = g.ToString(pt);
        if (sistolica is { } s && diastolica is { } d) medido["Pressão arterial"] = $"{s}/{d} mmHg";
        return medido;
    }

    /// <summary>Lê e confere um catálogo (o embutido ou outro, nos testes): campos com nome e tipo, nenhuma especialidade repetida.</summary>
    public static CatalogoDeModelosDeEvolucao Ler(Stream json)
    {
        var arquivo = JsonSerializer.Deserialize<Arquivo>(json, Opcoes) ?? throw new InvalidDataException("O catálogo de modelos de evolução está vazio.");
        var comuns = (arquivo.Comuns ?? []).Select(Campo).ToList();
        var modelos = (arquivo.Modelos ?? []).Select(m =>
        {
            var esp = (m.Especialidade ?? string.Empty).Trim();
            if (esp.Length == 0) throw new InvalidDataException("Há modelo de evolução sem especialidade no catálogo.");
            var nome = string.IsNullOrWhiteSpace(m.Nome) ? $"Evolução · {esp}" : m.Nome.Trim();
            var campos = (m.Campos ?? []).Select(Campo).Concat(comuns).ToList();
            // O domínio confere nome, tamanho e tipo de cada campo do mesmo jeito que no cadastro (falha aqui, não na tela).
            _ = ModeloDeFicha.Criar(Guid.Empty, UsoDoModeloDeFicha.Evolucao, nome, esp, campos.Select(c => ((string?)c.Rotulo, c.Tipo, c.Unidade)), DateTimeOffset.UnixEpoch);
            return new ModeloDoCatalogo(IdDe(arquivo.Versao, esp), esp, nome, campos);
        }).ToList();
        if (modelos.GroupBy(m => m.Especialidade, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } repetida)
        {
            throw new InvalidDataException($"A especialidade \"{repetida.Key}\" tem mais de um modelo no catálogo.");
        }

        return new CatalogoDeModelosDeEvolucao(arquivo.Versao, modelos);
    }

    /// <summary>O Id estável do modelo do catálogo (versão + especialidade): a tela o oferece antes de existir no banco.</summary>
    public static Guid IdDe(int versao, string especialidade)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"cdml:catalogo-de-modelos-de-evolucao:v{versao}:{especialidade.Trim().ToUpperInvariant()}"));
        return new Guid(bytes.AsSpan(0, 16));
    }

    private static CampoNaTela Campo(CampoDoArquivo c)
    {
        var tipo = c.Tipo switch
        {
            null or "Texto" => TipoDeCampo.Texto,
            "SimNao" => TipoDeCampo.SimNao,
            "Numero" => TipoDeCampo.Numero,
            _ => throw new InvalidDataException($"\"{c.Rotulo}\": o tipo tem de ser Texto, SimNao ou Numero."),
        };
        return new CampoNaTela((c.Rotulo ?? string.Empty).Trim(), tipo, string.IsNullOrWhiteSpace(c.Unidade) ? null : c.Unidade.Trim());
    }

    private sealed record Arquivo(string? Sobre, int Versao, List<CampoDoArquivo>? Comuns, List<ModeloDoArquivo>? Modelos);

    private sealed record ModeloDoArquivo(string? Especialidade, string? Nome, List<CampoDoArquivo>? Campos);

    private sealed record CampoDoArquivo(string? Rotulo, string? Tipo, string? Unidade);
}
