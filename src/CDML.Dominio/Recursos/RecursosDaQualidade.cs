namespace CDML.Dominio.Recursos;

/// <summary>
/// v113 (Qualidade): o sistema olhando para si mesmo. As duas funções nascem ligadas e ficam na porta Auditoria da Gestão; desligar
/// só esconde a tela (os medidores e a caixa continuam contando, sem enviar nada para fora).
/// </summary>
public sealed class RecursosDaQualidade : IRecursosDaArea
{
    public const string SituacaoDoSistema = "situacao-do-sistema";
    public const string CaixaDeErros = "caixa-de-erros";

    /// <summary>A rota da visão da situação, dentro da porta Auditoria.</summary>
    public const string RotaDaSituacao = "gestao/situacao";

    /// <summary>A rota da caixa de erros, dentro da porta Auditoria.</summary>
    public const string RotaDosErros = "gestao/erros";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(SituacaoDoSistema, "Situação do sistema",
            "Como o sistema está agora: quantas pessoas estão com ele aberto, quanto cada tela demora para responder, a fila do banco e os erros. Tudo medido dentro do próprio servidor; nada é enviado para fora.",
            "Gestão", "Gestão › Auditoria › Situação do sistema", NovoDesde: "v113", Rotas: [RotaDaSituacao]),
    ];
}
