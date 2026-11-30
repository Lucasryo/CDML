using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.FileProviders;

namespace CDML.Web.Estaticos;

/// <summary>
/// v98 (plano "páginas grandes", item 8): a versão no nome do arquivo. "css/tokens.css" vira "css/tokens.0a1b2c3d4e.css", com os
/// 10 primeiros dígitos do SHA-256 do conteúdo. Mudou o arquivo, muda o nome: o navegador guarda cada versão por um ano sem
/// perguntar e nunca usa a velha depois de uma publicação. A versão é recalculada quando a data ou o tamanho do arquivo
/// mudam (no desenvolvimento, o CSS editado chega na hora).
/// </summary>
public sealed partial class ArquivosComVersao(IFileProvider arquivos)
{
    public const int TamanhoDaVersao = 10;

    private readonly ConcurrentDictionary<string, (DateTimeOffset Mudou, long Tamanho, string Versao)> _versoes = new(StringComparer.Ordinal);

    /// <summary>O endereço com a versão no nome; sem o arquivo, o próprio endereço (o 404 aparece, nada é escondido).</summary>
    public string Endereco(string caminho)
    {
        ArgumentException.ThrowIfNullOrEmpty(caminho);
        if (Versao(caminho) is not { } versao) return caminho;
        var ponto = caminho.LastIndexOf('.');
        return caminho[..ponto] + "." + versao + caminho[ponto..];
    }

    /// <summary>A versão atual do arquivo (relativo ao wwwroot), ou nula se ele não existe.</summary>
    public string? Versao(string caminho)
    {
        var relativo = caminho.TrimStart('/');
        var arquivo = arquivos.GetFileInfo(relativo);
        if (!arquivo.Exists || arquivo.IsDirectory || relativo.LastIndexOf('.') <= relativo.LastIndexOf('/')) return null;
        if (_versoes.TryGetValue(relativo, out var v) && v.Mudou == arquivo.LastModified && v.Tamanho == arquivo.Length) return v.Versao;
        using var conteudo = arquivo.CreateReadStream();
        var versao = Convert.ToHexString(SHA256.HashData(conteudo))[..TamanhoDaVersao].ToLowerInvariant();
        _versoes[relativo] = (arquivo.LastModified, arquivo.Length, versao);
        return versao;
    }

    /// <summary>O texto de um arquivo do wwwroot (o manual visual lê o tokens.css); nulo se ele não existe.</summary>
    public async Task<string?> LerTextoAsync(string caminho)
    {
        var arquivo = arquivos.GetFileInfo(caminho.TrimStart('/'));
        if (!arquivo.Exists || arquivo.IsDirectory) return null;
        await using var conteudo = arquivo.CreateReadStream();
        using var leitor = new StreamReader(conteudo);
        return await leitor.ReadToEndAsync();
    }

    /// <summary>"/css/tokens.0a1b2c3d4e.css" → ("/css/tokens.css", "0a1b2c3d4e"); nulo se o nome não traz versão.</summary>
    public static (string Caminho, string Versao)? Separar(string? caminho)
    {
        if (string.IsNullOrEmpty(caminho)) return null;
        var m = ComVersao().Match(caminho);
        return m.Success ? (m.Groups["nome"].Value + m.Groups["ext"].Value, m.Groups["versao"].Value) : null;
    }

    [GeneratedRegex(@"^(?<nome>/[^?#]+)\.(?<versao>[0-9a-f]{10})(?<ext>\.[a-z0-9]+)$", RegexOptions.CultureInvariant, 200)]
    private static partial Regex ComVersao();
}
