using System.Text.Json;
using CDML.Aplicacao.Treinamento;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Infraestrutura.Treinamento;

/// <summary>
/// O catálogo dos vídeos numa pasta do servidor (Treinamento__Pasta; padrão /var/lib/cdml/treinamento): catalogo.json e os
/// arquivos ao lado. Lido de novo só quando o catalogo.json muda (data de modificação): trocar os vídeos não pede reinício.
/// Arquivo ausente ou inválido: lista vazia e um aviso no registro, nunca uma tela quebrada. Um arquivo só é entregue se o
/// catálogo o cita e ele fica DENTRO da pasta (sem "..", sem caminho absoluto, sem atalho para fora).
/// </summary>
public sealed class CatalogoDoTreinamentoEmPasta : ICatalogoDoTreinamento
{
    public const string ChaveDaPasta = "Treinamento:Pasta";
    public const string PastaPadrao = "/var/lib/cdml/treinamento";
    public const string NomeDoCatalogo = "catalogo.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly string _pasta;
    private readonly ILogger _log;
    private readonly object _trava = new();
    private (DateTime Modificado, bool Instalado, IReadOnlyList<VideoDoTreinamento> Videos)? _lido;

    public CatalogoDoTreinamentoEmPasta(string pasta, ILogger<CatalogoDoTreinamentoEmPasta>? log = null)
    {
        _pasta = Path.GetFullPath(string.IsNullOrWhiteSpace(pasta) ? PastaPadrao : pasta);
        _log = log ?? NullLogger<CatalogoDoTreinamentoEmPasta>.Instance;
    }

    public bool Instalado => Ler().Instalado;

    public IReadOnlyList<VideoDoTreinamento> Videos() => Ler().Videos;

    public string? Caminho(string id, ArquivoDoTreinamento arquivo)
    {
        var video = Videos().FirstOrDefault(v => v.Id == id);
        var nome = arquivo switch
        {
            ArquivoDoTreinamento.Video => video?.Video,
            ArquivoDoTreinamento.Poster => video?.Poster,
            ArquivoDoTreinamento.Legendas => video?.Legendas,
            _ => null,
        };
        return DentroDaPasta(nome);
    }

    /// <summary>O caminho completo do nome relativo, só se ele existe, é arquivo comum e fica dentro da pasta (inclusive depois de seguir atalhos).</summary>
    public string? DentroDaPasta(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || Path.IsPathRooted(nome) || nome.Contains("..", StringComparison.Ordinal) || nome.Contains('\\', StringComparison.Ordinal)) return null;
        var raiz = _pasta.EndsWith(Path.DirectorySeparatorChar) ? _pasta : _pasta + Path.DirectorySeparatorChar;
        var completo = Path.GetFullPath(Path.Combine(_pasta, nome));
        if (!completo.StartsWith(raiz, StringComparison.Ordinal)) return null;
        var info = new FileInfo(completo);
        if (!info.Exists) return null;
        if (info.LinkTarget is not null)
        {
            var alvo = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
            if (alvo is null || !Path.GetFullPath(alvo).StartsWith(raiz, StringComparison.Ordinal)) return null;
        }

        return completo;
    }

    private (DateTime Modificado, bool Instalado, IReadOnlyList<VideoDoTreinamento> Videos) Ler()
    {
        var arquivo = Path.Combine(_pasta, NomeDoCatalogo);
        DateTime modificado;
        try
        {
            modificado = File.Exists(arquivo) ? File.GetLastWriteTimeUtc(arquivo) : DateTime.MinValue;
        }
        catch (IOException)
        {
            modificado = DateTime.MinValue;
        }
        catch (UnauthorizedAccessException)
        {
            modificado = DateTime.MinValue;
        }

        lock (_trava)
        {
            if (_lido is { } l && l.Modificado == modificado) return l;
            var novo = modificado == DateTime.MinValue ? (modificado, false, (IReadOnlyList<VideoDoTreinamento>)[]) : LerDoArquivo(arquivo, modificado);
            _lido = novo;
            return novo;
        }
    }

    private (DateTime, bool, IReadOnlyList<VideoDoTreinamento>) LerDoArquivo(string arquivo, DateTime modificado)
    {
        try
        {
            using var fluxo = File.OpenRead(arquivo);
            var itens = JsonSerializer.Deserialize<List<ItemDoCatalogo>>(fluxo, Json) ?? [];
            var videos = itens
                .Where(i => !string.IsNullOrWhiteSpace(i.Id) && !string.IsNullOrWhiteSpace(i.Titulo) && !string.IsNullOrWhiteSpace(i.Video))
                .GroupBy(i => i.Id!.Trim(), StringComparer.Ordinal).Select(g => g.First())
                .Select(i => new VideoDoTreinamento(i.Id!.Trim(), i.Titulo!.Trim(), Vazio(i.Resumo),
                    (i.Perfis ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList(), Vazio(i.Categoria), i.Ordem,
                    Math.Max(0, i.DuracaoEmSegundos), i.Video!.Trim(), Vazio(i.Poster), Vazio(i.Legendas)))
                .ToList();
            return (modificado, true, videos);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _log.CatalogoIlegivel(arquivo, e.Message);
            return (modificado, false, []);
        }
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private sealed class ItemDoCatalogo
    {
        public string? Id { get; set; }
        public string? Titulo { get; set; }
        public string? Resumo { get; set; }
        public List<string>? Perfis { get; set; }
        public string? Categoria { get; set; }
        public int Ordem { get; set; }
        public int DuracaoEmSegundos { get; set; }
        public string? Video { get; set; }
        public string? Poster { get; set; }
        public string? Legendas { get; set; }
    }
}

internal static partial class RegistrosDoTreinamento
{
    [LoggerMessage(EventId = 7601, Level = LogLevel.Warning, Message = "Catálogo do treinamento ilegível em {Arquivo}: {Erro}. A aba mostra que os vídeos não foram instalados.")]
    public static partial void CatalogoIlegivel(this ILogger log, string arquivo, string erro);
}

public static class RegistroDoTreinamentoNaInfraestrutura
{
    public static IServiceCollection AddTreinamentoNaInfraestrutura(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var pasta = configuracao[CatalogoDoTreinamentoEmPasta.ChaveDaPasta] ?? CatalogoDoTreinamentoEmPasta.PastaPadrao;
        servicos.TryAddSingleton<ICatalogoDoTreinamento>(sp =>
            new CatalogoDoTreinamentoEmPasta(pasta, sp.GetService<ILogger<CatalogoDoTreinamentoEmPasta>>()));
        return servicos;
    }
}
