namespace CDML.Dominio.Recursos;

/// <summary>v111: os recursos do laudo (Consultório › Documentos › Novo documento). O catálogo acha esta classe sozinho.</summary>
public sealed class RecursosDoLaudo : IRecursosDaArea
{
    /// <summary>As medidas no laudo: a conta do volume, a frase pronta e a comparação com o laudo anterior. Sem serviço externo.</summary>
    public const string MedidasNoLaudo = "medidas-no-laudo";

    /// <summary>v119: "Corrigir" num documento emitido abre o texto de novo; o novo sai com outro número e o antigo fica cancelado, apontando para ele.</summary>
    public const string CorrigirDocumento = "corrigir-documento";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(MedidasNoLaudo, "Medidas no laudo", "No laudo, o médico informa as medidas; o sistema faz a conta do volume, escreve a frase e compara com o laudo anterior.",
            "Consultório", "Consultório › Documentos › Novo documento › Laudo › Medidas", NovoDesde: "v111"),
        new(CorrigirDocumento, "Corrigir documento emitido", "Num documento emitido, \"Corrigir\" abre o texto de novo; o corrigido sai com outro número e o antigo fica cancelado, apontando para ele.",
            "Consultório", "Consultório › Documentos › Corrigir", NovoDesde: "v119"),
    ];
}
