using Microsoft.Extensions.Logging;

namespace CDML.Integracoes;

/// <summary>
/// Mensagens de log das integrações, num lugar só. Nenhuma leva chave de API, endereço de e-mail,
/// nem dado de paciente: só o código de resposta e o nome do erro do provedor.
/// </summary>
internal static partial class RegistrosDeLog
{
    [LoggerMessage(EventId = 7101, Level = LogLevel.Warning, Message = "Consulta de CNPJ respondeu {Codigo}.")]
    public static partial void CnpjRespondeuErro(this ILogger log, int codigo);

    [LoggerMessage(EventId = 7102, Level = LogLevel.Warning, Message = "Consulta de CNPJ sem resposta: {Erro}.")]
    public static partial void CnpjSemResposta(this ILogger log, string erro);

    [LoggerMessage(EventId = 7301, Level = LogLevel.Warning, Message = "WhatsApp (Cloud API) respondeu {Codigo} com o erro {CodigoDaMeta}.")]
    public static partial void WhatsAppRespondeuErro(this ILogger log, int codigo, int? codigoDaMeta);

    [LoggerMessage(EventId = 7302, Level = LogLevel.Warning, Message = "WhatsApp (Cloud API) sem resposta: {Erro}.")]
    public static partial void WhatsAppSemResposta(this ILogger log, string erro);

    [LoggerMessage(EventId = 7401, Level = LogLevel.Warning, Message = "Assistente da consulta sem resposta ({Caso}): {Motivo}. Nada foi gravado.")]
    public static partial void AssistenteSemResposta(this ILogger log, string caso, string motivo);

    [LoggerMessage(EventId = 7402, Level = LogLevel.Warning, Message = "Assistente da consulta recusado ({Caso}): {Motivo}.")]
    public static partial void AssistenteRecusou(this ILogger log, string caso, string motivo);
}
