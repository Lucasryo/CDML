using System.Security.Cryptography;
using CDML.Aplicacao.Portas;

namespace CDML.Infraestrutura.Arquivos;

/// <summary>
/// Guarda arquivos numa pasta local (configuração "Arquivos:Pasta"). O nome no disco é o SHA-256
/// do conteúdo, em subpastas pelos 4 primeiros caracteres: o mesmo arquivo enviado duas vezes
/// ocupa um lugar só. Nunca sobrescreve e nunca apaga. A chave devolvida é o próprio SHA-256.
/// O nome original e o tipo ficam no banco (no anexo), não no disco.
/// </summary>
public sealed class ArmazenamentoEmDisco : IArmazenamentoDeArquivos
{
    private readonly string _pasta;

    public ArmazenamentoEmDisco(string pasta)
    {
        if (string.IsNullOrWhiteSpace(pasta))
        {
            throw new InvalidOperationException("Falta a pasta dos arquivos: defina Arquivos__Pasta.");
        }

        // B49: a pasta nasce na primeira gravação, não aqui. Este objeto é singleton e entra em várias telas (Documentos,
        // anexos, comprovantes): sem Arquivos__Pasta numa instalação sem escrita ao lado do executável, criar a pasta aqui
        // derrubava a tela ao abrir, mesmo sem ninguém gravar nada. Agora só a gravação falha, com o erro dela.
        _pasta = Path.GetFullPath(pasta);
    }

    public async Task<ArquivoGuardado> GuardarAsync(Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        Directory.CreateDirectory(_pasta);
        var temporario = Path.Combine(_pasta, $".recebendo-{Guid.NewGuid():N}");
        string sha;
        long tamanho;
        try
        {
            using (var destino = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int lidos;
                while ((lidos = await conteudo.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    hash.AppendData(buffer, 0, lidos);
                    await destino.WriteAsync(buffer.AsMemory(0, lidos), ct).ConfigureAwait(false);
                }

                tamanho = destino.Length;
                sha = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }

            var final = Caminho(sha);
            Directory.CreateDirectory(Path.GetDirectoryName(final)!);
            if (!File.Exists(final))
            {
                try
                {
                    File.Move(temporario, final, overwrite: false);
                }
                catch (IOException) when (File.Exists(final))
                {
                    // Outra gravação do mesmo conteúdo chegou antes: o arquivo já está lá, igual.
                }
            }
        }
        finally
        {
            if (File.Exists(temporario))
            {
                File.Delete(temporario);
            }
        }

        return new ArquivoGuardado(sha, Path.GetFileName(nomeOriginal), tipoDeConteudo, tamanho, sha);
    }

    public Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(chave) || chave.Length != 64 || !chave.All(char.IsAsciiHexDigitLower))
        {
            return Task.FromResult<Stream?>(null);
        }

        var caminho = Caminho(chave);
        Stream? resultado = File.Exists(caminho) ? new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true) : null;
        return Task.FromResult(resultado);
    }

    private string Caminho(string sha) => Path.Combine(_pasta, sha[..2], sha[2..4], sha);
}
