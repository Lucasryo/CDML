namespace CDML.Dominio.Recursos;

/// <summary>v111: os recursos do laudo (Consultório › Documentos › Novo documento). O catálogo acha esta classe sozinho.</summary>
public sealed class RecursosDoLaudo : IRecursosDaArea
{
    /// <summary>As medidas no laudo: a conta do volume, a frase pronta e a comparação com o laudo anterior. Sem serviço externo.</summary>
    public const string MedidasNoLaudo = "medidas-no-laudo";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(MedidasNoLaudo, "Medidas no laudo", "No laudo, o médico informa as medidas; o sistema faz a conta do volume, escreve a frase e compara com o laudo anterior.",
            "Consultório", "Consultório › Documentos › Novo documento › Laudo › Medidas", NovoDesde: "v111"),
    ];
}
