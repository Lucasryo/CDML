namespace CDML.Aplicacao.Portas;

public sealed record AnexoDeEmail(string NomeDoArquivo, string TipoDeConteudo, byte[] Conteudo);

/// <param name="ChaveDeIdempotencia">Mesma chave, mesmo e-mail: reenviar por engano não manda duas vezes.</param>
public sealed record MensagemDeEmail(
    string Para,
    string Assunto,
    string CorpoHtml,
    string CorpoTexto,
    string ChaveDeIdempotencia,
    string? ResponderPara = null,
    IReadOnlyList<AnexoDeEmail>? Anexos = null);

public sealed record RespostaDeEmail(DesfechoExterno Desfecho, string? IdentificadorNoProvedor, string? Mensagem);

/// <summary>
/// Envio de e-mail transacional. Sem chave configurada, devolve <see cref="DesfechoExterno.NaoConfigurado"/>
/// e não tenta nada: o sistema funciona inteiro sem e-mail, e a tela diz que ele não está ligado.
/// </summary>
public interface IEnvioDeEmail
{
    bool Configurado { get; }

    Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default);
}
