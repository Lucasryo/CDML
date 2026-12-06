namespace CDML.Dominio.Recursos;

/// <summary>
/// v115 (docs/decisoes/resumo-do-dia-da-gestao.md): o "Resumo do dia" no alto do Início de quem vê o financeiro. Nasce ligado, como
/// toda função nova desde a v111; desligado (para a clínica, um perfil ou uma pessoa), o Início fica como era.
/// </summary>
public sealed class RecursosDoResumoDaGestao : IRecursosDaArea
{
    public const string ResumoDoDia = "resumo-do-dia-da-gestao";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(ResumoDoDia, "Resumo do dia da gestão",
            "No alto do Início, em dez segundos: as consultas de hoje, o comparecimento, o custo das faltas, a receita prevista e a recebida, as contas e os prazos do dia, a tabela por profissional e até cinco coisas que pedem atenção, cada uma com a tela que resolve. Os números são os do RDO, do Radar e do painel.",
            "Análise", "Início › Resumo do dia", NovoDesde: "v115"),
    ];
}
