namespace CDML.Dominio.Recursos;

/// <summary>Os recursos que o Financeiro registra no catálogo (v111, <see cref="IRecursosDaArea"/>). Nascem ligados.</summary>
public sealed class RecursosDoFinanceiro : IRecursosDaArea
{
    public const string RadarDoDia = "radar-do-dia";
    public const string OMesQueVem = "o-mes-que-vem";
    public const string RepassesEmLote = "repasses-em-lote";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(RadarDoDia, "Radar do dia",
            "Confere o dia sozinho: o resumo em frases, o que não bate entre atendimentos, contas e recebimentos, com o caminho para acertar, e a prova de que fechou. Só regras e a média do próprio histórico.",
            "Financeiro", "Recepção › Entradas e saídas › Radar do dia", NovoDesde: "v111", Rotas: ["radar-do-dia"]),
        new(OMesQueVem, "O mês que vem aí",
            "Mostra quanto deve entrar e sair nos próximos 30 dias, em faixa: os horários já marcados, o preço, de cada 100 marcados quantos costumam vir, e as contas a receber e a pagar. Só regras e o histórico da própria clínica.",
            "Financeiro", "Financeiro › Fluxo de caixa › O mês que vem aí", NovoDesde: "v111", Rotas: ["o-mes-que-vem"]),
        new(RepassesEmLote, "Fechar o mês em lote",
            "Fecha os repasses do mês de vários profissionais de uma vez: a prévia mostra quem entra e quem fica de fora, e cada um fecha pelo mesmo fechamento do individual. Desligado, fecha-se um a um.",
            "Financeiro", "Financeiro › Repasses › Fechar o mês em lote", NovoDesde: "v115", DependeDe: CatalogoDeRecursos.Repasses),
    ];
}
