namespace CDML.Dominio.Recursos;

/// <summary>
/// v113 (Qualidade): o sistema olhando para si mesmo. As duas funções nascem ligadas e ficam na porta Auditoria da Gestão; desligar
/// só esconde a tela (os medidores e a caixa continuam contando, sem enviar nada para fora).
/// </summary>
public sealed class RecursosDaQualidade : IRecursosDaArea
{
    public const string SituacaoDoSistema = "situacao-do-sistema";
    public const string CaixaDeErros = "caixa-de-erros";
    public const string RecusasDoSistema = "recusas-do-sistema";

    /// <summary>v117 (TOP 5, item 2): o relatório "Descontos e ajustes" na central de relatórios.</summary>
    public const string DescontosEAjustes = "descontos-e-ajustes";

    /// <summary>v114 (Bloco 3i): a rota das recusas visíveis, dentro da porta Auditoria.</summary>
    public const string RotaDasRecusas = "gestao/recusas";

    /// <summary>A rota da visão da situação, dentro da porta Auditoria.</summary>
    public const string RotaDaSituacao = "gestao/situacao";

    /// <summary>A rota da caixa de erros, dentro da porta Auditoria.</summary>
    public const string RotaDosErros = "gestao/erros";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(SituacaoDoSistema, "Situação do sistema",
            "Como o sistema está agora: quantas pessoas estão com ele aberto, quanto cada tela demora para responder, a fila do banco e os erros. Tudo medido dentro do próprio servidor; nada é enviado para fora.",
            "Gestão", "Gestão › Auditoria › Situação do sistema", NovoDesde: "v113", Rotas: [RotaDaSituacao]),
        new(CaixaDeErros, "Erros do sistema",
            "A caixa de erros: cada erro do sistema agrupado, com quantas vezes aconteceu, a primeira e a última vez, a versão e a tela. Não guarda dado de paciente nem o que alguém digitou. Marcado como resolvido, reabre sozinho se voltar.",
            "Gestão", "Gestão › Auditoria › Erros do sistema", NovoDesde: "v113", Rotas: [RotaDosErros]),
        new(RecusasDoSistema, "Recusas do sistema",
            "Cada recusa que o sistema deu (regra, permissão negada, mês fechado), contada por dia: a frase que a pessoa viu, o campo, a tela, a operação e o perfil. A frase fica sem nome nem número, e nunca se guarda quem foi.",
            "Gestão", "Gestão › Auditoria › Recusas do sistema", NovoDesde: "v114", Rotas: [RotaDasRecusas]),
        new(DescontosEAjustes, "Descontos e ajustes",
            "Em Relatórios, os descontos, os valores cobrados fora da tabela e os ajustes de valor do período: quem lançou, quanto, para quem e o motivo. Só leitura, com A4 e CSV.",
            "Análise", "Gestão › Números e relatórios › Relatórios › Descontos e ajustes", NovoDesde: "v117", DependeDe: CatalogoDeRecursos.Relatorios),
    ];
}
