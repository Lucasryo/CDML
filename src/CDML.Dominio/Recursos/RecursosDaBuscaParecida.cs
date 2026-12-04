namespace CDML.Dominio.Recursos;

/// <summary>v113: a busca de pacientes que perdoa erro de digitação e o aviso de possível duplicado com nome parecido.</summary>
public sealed class RecursosDaBuscaParecida : IRecursosDaArea
{
    public const string BuscaParecida = "busca-que-perdoa-erro";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(BuscaParecida, "Busca que perdoa erro de digitação",
            "A busca de pacientes acha o nome mesmo com letra trocada ou faltando (\"catia sousa\" acha Kátia Souza). O nome exato vem primeiro; o parecido vem depois, marcado. O cadastro avisa quando já existe alguém com nome parecido e a mesma data de nascimento.",
            "Recepção", "Recepção › Pacientes, Agendar e Ctrl+K", NovoDesde: "v113"),
    ];
}
