namespace CDML.Integracoes.Email;

public enum ModoDeEmail
{
    /// <summary>Padrão. Nada é enviado nem gravado; a porta responde NaoConfigurado.</summary>
    Desligado,

    /// <summary>Cada e-mail vira um arquivo .eml numa pasta. É o que a homologação usa para mostrar os e-mails sem enviar.</summary>
    Arquivo,

    /// <summary>Envio de verdade por SMTP, de um endereço "não responda" do domínio da clínica (decisão do dono, 19/11/2026).</summary>
    Smtp
}

/// <summary>
/// Configuração "Email". O envio de verdade é só por SMTP (decisão do dono, 21/11/2026: nada de serviço de terceiros).
/// Usuário e senha do SMTP, se houver, só por variável de ambiente no servidor. Nunca no repositório.
/// </summary>
public sealed class OpcoesDeEmail
{
    public const string Secao = "Email";

    public ModoDeEmail Modo { get; set; } = ModoDeEmail.Desligado;

    /// <summary>Quem envia, como "Clínica Fictícia &lt;naoresponda@dominio-da-clinica.com.br&gt;". Obrigatório no modo Smtp.</summary>
    public string? Remetente { get; set; }

    public OpcoesDoArquivo Arquivo { get; set; } = new();

    public OpcoesDoSmtp Smtp { get; set; } = new();
}

/// <summary>
/// O SMTP do "não responda". Sensível só por variável de ambiente no servidor: <c>Email__Smtp__Servidor</c>,
/// <c>Email__Smtp__Porta</c>, <c>Email__Smtp__Usuario</c>, <c>Email__Smtp__Senha</c>. Nunca no repositório.
/// </summary>
public sealed class OpcoesDoSmtp
{
    public string? Servidor { get; set; }

    /// <summary>587 com STARTTLS é o padrão de um provedor externo; 25 no Postfix local da VPS. A 465 (TLS direto) não é suportada pelo cliente do .NET.</summary>
    public int Porta { get; set; } = 587;

    /// <summary>Vazio quando o servidor é o Postfix local da própria VPS (relé só local, sem autenticação).</summary>
    public string? Usuario { get; set; }

    /// <summary>Nunca vai para log nem para mensagem de erro.</summary>
    public string? Senha { get; set; }

    /// <summary>STARTTLS. Sem valor: desligado para o servidor local (localhost, 127.0.0.1, ::1) e ligado para qualquer outro.</summary>
    public bool? UsarTls { get; set; }

    public bool TlsLigado => UsarTls ?? !Local;

    public bool Local => Servidor?.Trim().ToLowerInvariant() is "localhost" or "127.0.0.1" or "::1" or "[::1]";

    public int TempoLimiteEmSegundos { get; set; } = 20;
}

public sealed class OpcoesDoArquivo
{
    /// <summary>Pasta onde os .eml são gravados. Sem pasta, o modo Arquivo responde NaoConfigurado.</summary>
    public string? Pasta { get; set; }
}
