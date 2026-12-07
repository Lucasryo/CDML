namespace CDML.Dominio.Recursos;

/// <summary>v117 (TOP5 do financeiro, item 3): os alertas do dinheiro no "Precisa de você" do Início. Nasce ligado.</summary>
public sealed class RecursosDaClinicaV117 : IRecursosDaArea
{
    public const string AlertasDoDinheiro = "alertas-do-dinheiro";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(AlertasDoDinheiro, "Alertas do dinheiro no Precisa de você",
            "No Início, em Precisa de você: os atendidos sem conta a receber, o que falta devolver a pacientes e as contas a pagar que vencem em até 3 dias, cada um com o botão que leva à tela que resolve.",
            "Financeiro", "Início › Precisa de você", NovoDesde: "v117"),
    ];
}
