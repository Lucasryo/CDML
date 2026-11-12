namespace CDML.Web.Entrada.Sessao;

/// <summary>As mensagens de registro do acesso (geradas em tempo de compilação).</summary>
internal static partial class MensagensDoAcesso
{
    [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "Não consegui reler os acessos de {Usuario}; fica a foto anterior.")]
    public static partial void ReleituraFalhou(this ILogger log, Exception erro, Guid usuario);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "Permissão \"{Permissao}\" consultada sem ter sido declarada com [Permissao].")]
    public static partial void PermissaoNaoDeclarada(this ILogger log, string permissao);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Information, Message = "{Quantas} permissão(ões) nova(s) entregue(s) aos perfis de partida.")]
    public static partial void PermissoesNovas(this ILogger log, int quantas);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Error, Message = "Não consegui preparar os perfis de acesso na partida. O banco está migrado?")]
    public static partial void PreparacaoFalhou(this ILogger log, Exception erro);
}
