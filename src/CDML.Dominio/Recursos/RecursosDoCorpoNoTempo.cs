namespace CDML.Dominio.Recursos;

/// <summary>
/// v111: o que se constrói em cima do mapa do corpo e dos arquivos do paciente. "O corpo no tempo" é a linha do tempo das
/// marcações no mapa (ver cada data e comparar duas); "Antes e depois" compara duas fotos da ficha. Nada disto mexe no motor 3D.
/// </summary>
public sealed class RecursosDoCorpoNoTempo : IRecursosDaArea
{
    public const string CorpoNoTempo = "corpo-no-tempo";
    public const string AntesEDepois = "antes-e-depois";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(CorpoNoTempo, "O corpo no tempo",
            "No mapa do corpo, as datas dos atendimentos com regiões avaliadas: ver cada data e comparar duas (novo, resolvido, continua).",
            "Consultório", "Consultório › Atendimento › Mapa do corpo", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.MapaDoCorpo),
        new(AntesEDepois, "Antes e depois",
            "Nos arquivos do paciente, escolher duas fotos e comparar com o divisor que arrasta, sobrepostas ou lado a lado.",
            "Consultório", "Consultório › Atendimento › Arquivos recentes; Pacientes › Ficha › Arquivos", NovoDesde: "v111"),
    ];
}
