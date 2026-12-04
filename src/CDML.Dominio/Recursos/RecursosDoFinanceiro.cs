namespace CDML.Dominio.Recursos;

/// <summary>Os recursos que o Financeiro registra no catálogo (v111, <see cref="IRecursosDaArea"/>). Nascem ligados.</summary>
public sealed class RecursosDoFinanceiro : IRecursosDaArea
{
    public const string RadarDoDia = "radar-do-dia";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(RadarDoDia, "Radar do dia",
            "Confere o dia sozinho: o resumo em frases, o que não bate entre atendimentos, contas e recebimentos, com o caminho para acertar, e a prova de que fechou. Só regras e a média do próprio histórico.",
            "Financeiro", "Recepção › Entradas e saídas › Radar do dia", NovoDesde: "v111", Rotas: ["radar-do-dia"]),
    ];
}
