namespace CDML.Integracoes.Email;

public enum ModoDeEmail
{
    /// <summary>Padrão. Nada é enviado nem gravado; a porta responde NaoConfigurado.</summary>
    Desligado,

    /// <summary>Cada e-mail vira um arquivo .eml numa pasta. É o que a homologação usa para mostrar os e-mails sem enviar.</summary>
    Arquivo,

    /// <summary>Envio de verdade pelo Resend.</summary>
    Resend
}

/// <summary>
/// Configuração "Email". Sensível só por variável de ambiente: <c>Email__Resend__ChaveApi</c>
/// (a chave) e, por costume, <c>Email__Remetente</c>. Nunca no repositório.
/// </summary>
public sealed class OpcoesDeEmail
{
    public const string Secao = "Email";

    public ModoDeEmail Modo { get; set; } = ModoDeEmail.Desligado;

    /// <summary>Quem envia, como "Clínica Fictícia &lt;financeiro@dominio-verificado.com.br&gt;". Obrigatório no modo Resend.</summary>
    public string? Remetente { get; set; }

    public OpcoesDoResend Resend { get; set; } = new();

    public OpcoesDoArquivo Arquivo { get; set; } = new();
}

public sealed class OpcoesDoResend
{
    /// <summary>Chave da API (começa com "re_"). Nunca vai para log nem para mensagem de erro.</summary>
    public string? ChaveApi { get; set; }

    public string Endereco { get; set; } = "https://api.resend.com/";

    public int TempoLimiteEmSegundos { get; set; } = 15;

    /// <summary>Tentativas no total quando não se sabe o que aconteceu. Seguro porque vai a chave de idempotência.</summary>
    public int Tentativas { get; set; } = 3;

    public int EsperaEntreTentativasEmMilissegundos { get; set; } = 1000;

    /// <summary>Segredo de assinatura do webhook de eventos de entrega ("whsec_..."). Esboço: ainda não ligado a nenhuma rota.</summary>
    public string? SegredoDoWebhook { get; set; }
}

public sealed class OpcoesDoArquivo
{
    /// <summary>Pasta onde os .eml são gravados. Sem pasta, o modo Arquivo responde NaoConfigurado.</summary>
    public string? Pasta { get; set; }
}
