namespace CDML.Dominio.Recursos;

/// <summary>v120 (dono, 15/12/2026): "Abriu por engano? Devolver à espera" no atendimento aberto por engano. Nasce ligado.</summary>
public sealed class RecursosDoConsultorioV120 : IRecursosDaArea
{
    public const string DevolverAEspera = "devolver-a-espera";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(DevolverAEspera, "Devolver à espera",
            "Quem abriu o atendimento do paciente errado devolve o paciente à espera, enquanto nada foi lançado nele (documento, receita, mapa). O texto fica como rascunho, a chegada fica, e a trilha guarda quem devolveu e quando.",
            "Consultório", "Consultório › Atendimento › Devolver à espera", NovoDesde: "v120"),
    ];
}
