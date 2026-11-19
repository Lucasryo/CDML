using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.Email;

/// <summary>
/// Modo Smtp: envio de verdade por SMTP (587 com STARTTLS), a partir do endereço "não responda" da clínica (decisão do dono,
/// 19/11/2026). O e-mail leva os cabeçalhos de mensagem automática (Auto-Submitted), para leitores e respostas automáticas
/// saberem que ninguém lê a resposta. Três respostas, como manda o CLAUDE.md: aceito, recusado (código 5xx do servidor ou
/// destinatário recusado) e "não sei" (rede, tempo esgotado, 4xx). Sem repetição automática: SMTP não tem idempotência.
/// A senha do SMTP nunca vai para log nem para a mensagem de erro.
/// </summary>
public sealed class EmailPorSmtp(IOptions<OpcoesDeEmail> opcoes, ILogger<EmailPorSmtp> log) : IEnvioDeEmail
{
    private static readonly Action<ILogger, int, Exception?> LogRecusaDoDestinatario =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(1, "SmtpDestinatarioRecusado"), "E-mail recusado pelo servidor SMTP para o destinatário (código {Codigo}).");

    private static readonly Action<ILogger, int, Exception?> LogRecusa =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(2, "SmtpRecusado"), "E-mail recusado pelo servidor SMTP (código {Codigo}).");

    private static readonly Action<ILogger, string, Exception?> LogIncerto =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(3, "SmtpIncerto"), "Envio por SMTP sem resposta clara ({Tipo}).");

    private readonly OpcoesDeEmail _opcoes = opcoes.Value;

    /// <summary>Servidor e remetente bastam no Postfix local; num servidor externo, também usuário e senha.</summary>
    public bool Configurado =>
        !string.IsNullOrWhiteSpace(_opcoes.Smtp.Servidor) && !string.IsNullOrWhiteSpace(_opcoes.Remetente)
        && (_opcoes.Smtp.Local || (!string.IsNullOrWhiteSpace(_opcoes.Smtp.Usuario) && !string.IsNullOrWhiteSpace(_opcoes.Smtp.Senha)));

    public async Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        if (!Configurado)
        {
            return new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null,
                "O SMTP não está configurado (Email:Smtp:Servidor e Email:Remetente; usuário e senha num servidor externo).");
        }

        var problema = ConferenciaDeMensagem.Problema(mensagem);
        if (problema is not null) return new RespostaDeEmail(DesfechoExterno.Recusado, null, problema);

        using var email = Montar(mensagem, _opcoes.Remetente!);
        using var cliente = new SmtpClient(_opcoes.Smtp.Servidor!, _opcoes.Smtp.Porta)
        {
            EnableSsl = _opcoes.Smtp.TlsLigado,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = string.IsNullOrWhiteSpace(_opcoes.Smtp.Usuario) ? null : new NetworkCredential(_opcoes.Smtp.Usuario, _opcoes.Smtp.Senha),
            Timeout = Math.Max(5, _opcoes.Smtp.TempoLimiteEmSegundos) * 1000,
        };

        try
        {
            await cliente.SendMailAsync(email, ct).ConfigureAwait(false);
            return new RespostaDeEmail(DesfechoExterno.Sucesso, email.Headers["Message-ID"], null);
        }
        catch (SmtpFailedRecipientException ex) when (Permanente(ex.StatusCode))
        {
            LogRecusaDoDestinatario(log, (int)ex.StatusCode, null);
            return new RespostaDeEmail(DesfechoExterno.Recusado, null, "O servidor de e-mail recusou o destinatário.");
        }
        catch (SmtpException ex) when (Permanente(ex.StatusCode))
        {
            LogRecusa(log, (int)ex.StatusCode, null);
            return new RespostaDeEmail(DesfechoExterno.Recusado, null, "O servidor de e-mail recusou o envio.");
        }
        catch (Exception ex) when (ex is SmtpException or IOException or InvalidOperationException or TimeoutException)
        {
            LogIncerto(log, ex.GetType().Name, null);
            return new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "Não foi possível confirmar o envio.");
        }
    }

    /// <summary>5xx é recusa permanente; 4xx (ocupado, tente depois) e falha de conexão não dizem nada: "não sei".</summary>
    private static bool Permanente(SmtpStatusCode codigo) => (int)codigo is >= 500 and < 600;

    internal static MailMessage Montar(MensagemDeEmail m, string remetente)
    {
        var email = new MailMessage
        {
            From = new MailAddress(remetente),
            Subject = m.Assunto,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            HeadersEncoding = Encoding.UTF8,
            Body = m.CorpoTexto,
            IsBodyHtml = false,
        };
        email.To.Add(new MailAddress(m.Para));
        if (!string.IsNullOrWhiteSpace(m.ResponderPara)) email.ReplyToList.Add(new MailAddress(m.ResponderPara));
        email.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(m.CorpoHtml, Encoding.UTF8, MediaTypeNames.Text.Html));
        // Mensagem automática (RFC 3834): leitores e respostas automáticas ("estou de férias") não respondem a ela.
        email.Headers.Add("Auto-Submitted", "auto-generated");
        email.Headers.Add("X-Auto-Response-Suppress", "All");
        email.Headers.Add("X-CDML-Chave", m.ChaveDeIdempotencia);
        foreach (var anexo in m.Anexos ?? [])
        {
            email.Attachments.Add(new Attachment(new MemoryStream(anexo.Conteudo), anexo.NomeDoArquivo, anexo.TipoDeConteudo));
        }

        return email;
    }
}
