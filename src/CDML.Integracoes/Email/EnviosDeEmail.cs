using System.Net.Mail;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Email;

/// <summary>Modo Desligado: não tenta nada. A tela diz que o e-mail não está ligado.</summary>
public sealed class EmailDesligado : IEnvioDeEmail
{
    public bool Configurado => false;

    public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default) =>
        Task.FromResult(new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null, "O envio de e-mail não está ligado nesta instalação."));
}

/// <summary>Conferências que valem para todo modo, antes de gravar ou enviar.</summary>
internal static class ConferenciaDeMensagem
{
    public static string? Problema(MensagemDeEmail m)
    {
        if (!EnderecoValido(m.Para))
        {
            return "O endereço de e-mail do destinatário não é válido. Corrija o cadastro e tente de novo.";
        }

        if (m.ResponderPara is not null && !EnderecoValido(m.ResponderPara))
        {
            return "O endereço de resposta não é um e-mail válido.";
        }

        if (string.IsNullOrWhiteSpace(m.Assunto))
        {
            return "O e-mail está sem assunto.";
        }

        if (string.IsNullOrWhiteSpace(m.CorpoHtml) && string.IsNullOrWhiteSpace(m.CorpoTexto))
        {
            return "O e-mail está sem texto.";
        }

        return string.IsNullOrWhiteSpace(m.ChaveDeIdempotencia) || m.ChaveDeIdempotencia.Length > 256
            ? "Falta a chave de idempotência do e-mail (até 256 caracteres)."
            : null;
    }

    public static bool EnderecoValido(string? endereco)
    {
        if (string.IsNullOrWhiteSpace(endereco))
        {
            return false;
        }

        try
        {
            var lido = new MailAddress(endereco);
            return lido.Host.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
