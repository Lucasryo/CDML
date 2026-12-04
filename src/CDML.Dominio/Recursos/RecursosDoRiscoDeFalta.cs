namespace CDML.Dominio.Recursos;

/// <summary>v111: "Confirmar primeiro" (a agenda que se defende das faltas). Regra da própria clínica, sem serviço de fora.</summary>
public sealed class RecursosDoRiscoDeFalta : IRecursosDaArea
{
    public const string ConfirmarPrimeiro = "confirmar-primeiro";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(ConfirmarPrimeiro, "Confirmar primeiro",
            "Na Rodada do dia, mostra primeiro quem tem mais chance de faltar (pelo histórico da clínica) e diz o porquê. Só ordena o contato.",
            "Recepção", "Recepção › Rodada do dia › Confirmar primeiro", NovoDesde: "v111"),
    ];
}
