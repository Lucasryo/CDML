using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Portas;

/// <summary>Como este servidor envia e-mail. Muda na configuração do servidor (Email__Modo), não em tela.</summary>
public enum ModoDoEnvioDeEmail
{
    Desligado,

    /// <summary>Homologação: cada e-mail vira um arquivo .eml; ninguém recebe nada.</summary>
    Arquivo,

    /// <summary>Envio de verdade por SMTP (o único; decisão do dono, 21/11/2026).</summary>
    Smtp
}

/// <summary>Se o e-mail chega a alguém de verdade, em uma palavra para a tela. Arquivo nunca é "ligado": nada sai.</summary>
public enum SituacaoDoEnvioDeEmail
{
    /// <summary>Modo Desligado: nada é enviado nem gravado.</summary>
    Desligado,

    /// <summary>Modo Arquivo com a pasta configurada: os e-mails viram arquivos; nenhum chega ao destinatário.</summary>
    SoEmArquivo,

    /// <summary>O modo escolhido não tem o que precisa (chave, remetente válido, pasta): veja as pendências.</summary>
    FaltaConfigurar,

    /// <summary>SMTP com tudo configurado: os e-mails saem de verdade.</summary>
    Ligado
}

/// <summary>O resultado de um e-mail de teste, com a frase pronta para a tela.</summary>
/// <param name="Frase">O que aconteceu e o que fazer, em português de clínica.</param>
/// <param name="IdentificadorNoProvedor">Identificador da mensagem no SMTP (ou do arquivo, no modo Arquivo), para conferir no servidor.</param>
public sealed record TesteDeEmail(DesfechoExterno Desfecho, string Frase, DateTimeOffset Em, string? IdentificadorNoProvedor);

/// <summary>O último teste gravado na trilha (pode ser de outro modo, se a configuração mudou depois).</summary>
/// <param name="Para">Endereço mascarado (f***@dominio): a trilha não guarda o endereço inteiro.</param>
public sealed record UltimoTesteDeEmail(DateTimeOffset Em, string Por, string Para, DesfechoExterno Desfecho, string Frase);

/// <summary>O estado do e-mail para a tela Integrações. Nunca traz a chave da API, nem pedaço dela.</summary>
/// <param name="Configurado">O adaptador do modo atual tem o que precisa para tentar (não quer dizer que o envio funcione: para isso, o teste).</param>
/// <param name="Remetente">Como está em Email__Remetente (é público: aparece no e-mail).</param>
/// <param name="Pendencias">O que falta configurar, uma frase por item, dizendo o que fazer. Vazio quando nada falta.</param>
/// <param name="Situacao">A verdade para o selo da tela: no modo Arquivo é <see cref="SituacaoDoEnvioDeEmail.SoEmArquivo"/>, nunca "ligado".</param>
public sealed record EstadoDoEnvioDeEmail(
    ModoDoEnvioDeEmail Modo,
    bool Configurado,
    string? Remetente,
    UltimoTesteDeEmail? UltimoTeste,
    IReadOnlyList<string> Pendencias,
    SituacaoDoEnvioDeEmail Situacao);

/// <summary>
/// Checagem de verdade do e-mail, sem mandar cobrança a ninguém: um e-mail de teste para um endereço
/// que o gestor digita, pelo mesmo <see cref="IEnvioDeEmail"/> que a régua usa.
/// </summary>
public interface IVerificacaoDoEmail
{
    /// <summary>
    /// Envia o e-mail de teste. Permissão: Financeiro.Configurar. Falha de permissão ou endereço
    /// inválido vêm como <see cref="Resultado"/> com falha (campo "para"); qualquer desfecho do
    /// provedor (inclusive Recusado e NaoSeSabe) vem como sucesso da operação, com o desfecho no
    /// valor, e fica na trilha.
    /// </summary>
    Task<Resultado<TesteDeEmail>> EnviarTesteAsync(string para, CancellationToken ct = default);

    /// <summary>Estado para a tela. Permissão: Financeiro.Ver.</summary>
    Task<EstadoDoEnvioDeEmail> EstadoAsync(CancellationToken ct = default);
}
