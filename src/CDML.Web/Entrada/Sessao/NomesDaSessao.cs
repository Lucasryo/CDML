namespace CDML.Web.Entrada.Sessao;

/// <summary>Os nomes dos esquemas, cookies e afirmações da sessão. Um lugar só.</summary>
public static class NomesDaSessao
{
    /// <summary>A sessão de quem entrou (senha + segundo fator).</summary>
    public const string Esquema = "CDML.Sessao";

    /// <summary>A entrada pela metade (senha conferida, falta o código): 10 minutos.</summary>
    public const string EsquemaDaEntrada = "CDML.Entrada";

    // __Host-: o navegador só aceita com Secure, sem Domain e com Path=/ (ninguém de subdomínio o sobrescreve).
    public const string CookieDaSessao = "__Host-cdml";
    public const string CookieDaEntrada = "__Host-cdml-entrada";
    public const string CookieDeConfianca = "__Host-cdml-confianca";

    public const string AfirmacaoId = "cdml:id";
    public const string AfirmacaoNome = "cdml:nome";
    public const string AfirmacaoEmail = "cdml:email";
    public const string AfirmacaoCarimbo = "cdml:carimbo";
    public const string AfirmacaoInicio = "cdml:inicio";
    public const string AfirmacaoEtapa = "cdml:etapa";
    public const string AfirmacaoSegredoPendente = "cdml:segredo-pendente";
    public const string AfirmacaoVoltar = "cdml:voltar";

    /// <summary>Sem uso, a sessão cai em 60 minutos; com uso, dura no máximo 10 horas (um dia de trabalho).</summary>
    public static readonly TimeSpan Ociosidade = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan DuracaoMaxima = TimeSpan.FromHours(10);
    public static readonly TimeSpan ValidadeDaEntrada = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ValidadeDaConfianca = TimeSpan.FromDays(30);
}
