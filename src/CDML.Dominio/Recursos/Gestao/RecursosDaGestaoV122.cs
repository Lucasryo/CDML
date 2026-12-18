namespace CDML.Dominio.Recursos;

/// <summary>
/// v122 (Gestão): as duas portas novas da gestão, "Resultado e projeção" e "Produção e agenda". Nascem ligadas; desligar esconde a
/// porta do menu e as telas dela, e nada mais muda (os números continuam nas telas de origem: Financeiro, Relatórios e RDO).
/// </summary>
public sealed class RecursosDaGestaoV122 : IRecursosDaArea
{
    public const string ResultadoEProjecao = "resultado-e-projecao";
    public const string ProducaoEAgenda = "producao-e-agenda";

    public const string RotaDoResultado = "gestao/resultado";
    public const string RotaDaProjecao = "gestao/projecao";
    public const string RotaDaProducao = "gestao/producao";
    public const string RotaDaAgenda = "gestao/agenda";
    public const string RotaDoRanking = "gestao/ranking";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(ResultadoEProjecao, "Resultado e projeção",
            "O resultado do mês (o que entrou, os repasses, as contas pagas e o que sobrou) ao lado do mês anterior, e a projeção de caixa de 30, 60 e 90 dias, dia a dia. Só leitura.",
            "Análise", "Gestão › Resultado e projeção", NovoDesde: "v122", Rotas: [RotaDoResultado, RotaDaProjecao]),
        new(ProducaoEAgenda, "Produção e agenda",
            "A produção de cada profissional (atendimentos, faturado, recebido, repasse e o que fica na clínica), a ocupação da agenda, as faltas e os cancelamentos e o ranking dos atendimentos. Só leitura.",
            "Análise", "Gestão › Produção e agenda", NovoDesde: "v122", Rotas: [RotaDaProducao, RotaDaAgenda, RotaDoRanking]),
    ];
}
