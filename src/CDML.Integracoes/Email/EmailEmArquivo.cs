using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.Email;

/// <summary>
/// Modo Arquivo: cada e-mail vira um .eml (abre em qualquer leitor de e-mail) na pasta configurada,
/// com o nome tirado da chave de idempotência. A mesma chave não grava duas vezes: devolve o mesmo
/// identificador, como o provedor faria. Nada sai da máquina.
/// </summary>
public sealed class EmailEmArquivo : IEnvioDeEmail
{
    private const string RemetenteDeHomologacao = "CDML (homologação) <homologacao@cdml.invalid>";

    private readonly OpcoesDeEmail _opcoes;
    private readonly IRelogio _relogio;

    public EmailEmArquivo(IOptions<OpcoesDeEmail> opcoes, IRelogio relogio)
    {
        _opcoes = opcoes.Value;
        _relogio = relogio;
    }

    public bool Configurado => !string.IsNullOrWhiteSpace(_opcoes.Arquivo.Pasta);

    public async Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        if (!Configurado)
        {
            return new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null, "O modo Arquivo do e-mail está sem pasta (Email:Arquivo:Pasta).");
        }

        var problema = ConferenciaDeMensagem.Problema(mensagem);
        if (problema is not null)
        {
            return new RespostaDeEmail(DesfechoExterno.Recusado, null, problema);
        }

        try
        {
            var pasta = _opcoes.Arquivo.Pasta!;
            Directory.CreateDirectory(pasta);
            var nome = NomeDoArquivo(mensagem.ChaveDeIdempotencia);
            var caminho = Path.Combine(pasta, nome);
            var identificador = "arquivo:" + nome;
            if (File.Exists(caminho))
            {
                return new RespostaDeEmail(DesfechoExterno.Sucesso, identificador, "Já gravado antes com esta chave; não foi gravado de novo.");
            }

            var conteudo = MontarEml(mensagem, _opcoes.Remetente ?? RemetenteDeHomologacao, _relogio.Agora);
            await using (var arquivo = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await arquivo.WriteAsync(Encoding.ASCII.GetBytes(conteudo), ct).ConfigureAwait(false);
            }

            return new RespostaDeEmail(DesfechoExterno.Sucesso, identificador, "Gravado em arquivo (homologação): não foi enviado.");
        }
        catch (IOException) when (File.Exists(Path.Combine(_opcoes.Arquivo.Pasta!, NomeDoArquivo(mensagem.ChaveDeIdempotencia))))
        {
            return new RespostaDeEmail(DesfechoExterno.Sucesso, "arquivo:" + NomeDoArquivo(mensagem.ChaveDeIdempotencia), "Já gravado antes com esta chave; não foi gravado de novo.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "Não consegui gravar o e-mail na pasta de homologação: " + ex.Message);
        }
    }

    /// <summary>Nome legível e seguro: a chave sem caracteres estranhos, mais um resumo para não colidir.</summary>
    public static string NomeDoArquivo(string chave)
    {
        var legivel = new string(chave.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').Take(80).ToArray());
        var resumo = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chave)))[..12].ToLowerInvariant();
        return $"{legivel}-{resumo}.eml";
    }

    /// <summary>Mensagem MIME (RFC 5322/2045): texto e HTML alternativos, anexos em base64, tudo em ASCII.</summary>
    public static string MontarEml(MensagemDeEmail m, string remetente, DateTimeOffset quando)
    {
        ArgumentNullException.ThrowIfNull(m);
        var fronteiraMista = "misto-" + Guid.NewGuid().ToString("N");
        var fronteiraAlternativa = "alt-" + Guid.NewGuid().ToString("N");
        var eml = new StringBuilder();
        void Linha(string texto) => eml.Append(texto).Append("\r\n");

        Linha("From: " + Cabecalho(remetente));
        Linha("To: " + m.Para);
        if (m.ResponderPara is not null)
        {
            Linha("Reply-To: " + m.ResponderPara);
        }

        Linha("Subject: " + Cabecalho(m.Assunto));
        Linha("Date: " + quando.ToString("ddd, dd MMM yyyy HH:mm:ss ", CultureInfo.InvariantCulture) + quando.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", string.Empty, StringComparison.Ordinal));
        Linha($"Message-ID: <{Guid.NewGuid():N}@cdml.invalid>");
        Linha("X-CDML-Chave-De-Idempotencia: " + Cabecalho(m.ChaveDeIdempotencia));
        Linha("X-CDML-Modo: arquivo (homologacao, nao enviado)");
        Linha("MIME-Version: 1.0");
        Linha($"Content-Type: multipart/mixed; boundary=\"{fronteiraMista}\"");
        Linha(string.Empty);
        Linha("--" + fronteiraMista);
        Linha($"Content-Type: multipart/alternative; boundary=\"{fronteiraAlternativa}\"");
        Linha(string.Empty);
        Parte(eml, fronteiraAlternativa, "text/plain; charset=utf-8", null, Encoding.UTF8.GetBytes(m.CorpoTexto ?? string.Empty));
        Parte(eml, fronteiraAlternativa, "text/html; charset=utf-8", null, Encoding.UTF8.GetBytes(m.CorpoHtml ?? string.Empty));
        Linha("--" + fronteiraAlternativa + "--");
        foreach (var anexo in m.Anexos ?? [])
        {
            Parte(eml, fronteiraMista, anexo.TipoDeConteudo, anexo.NomeDoArquivo, anexo.Conteudo);
        }

        Linha("--" + fronteiraMista + "--");
        return eml.ToString();
    }

    private static void Parte(StringBuilder eml, string fronteira, string tipo, string? nomeDoArquivo, byte[] conteudo)
    {
        eml.Append("--").Append(fronteira).Append("\r\n");
        if (nomeDoArquivo is null)
        {
            eml.Append("Content-Type: ").Append(tipo).Append("\r\n");
        }
        else
        {
            var nome = Cabecalho(nomeDoArquivo).Replace("\"", "'", StringComparison.Ordinal);
            eml.Append("Content-Type: ").Append(tipo).Append("; name=\"").Append(nome).Append("\"\r\n");
            eml.Append("Content-Disposition: attachment; filename=\"").Append(nome).Append("\"\r\n");
        }

        eml.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        var base64 = Convert.ToBase64String(conteudo);
        for (var i = 0; i < base64.Length; i += 76)
        {
            eml.Append(base64, i, Math.Min(76, base64.Length - i)).Append("\r\n");
        }
    }

    /// <summary>Cabeçalho com acento vai em RFC 2047 (=?utf-8?B?...?=); sem acento, como está. Quebra de linha nunca entra.</summary>
    private static string Cabecalho(string texto)
    {
        var limpo = texto.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        return limpo.All(c => c is >= ' ' and <= '~')
            ? limpo
            : "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(limpo)) + "?=";
    }
}
