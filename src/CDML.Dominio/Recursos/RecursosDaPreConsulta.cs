namespace CDML.Dominio.Recursos;

/// <summary>
/// v111: a pré-consulta pelo portal. O paciente conta, antes de vir, o que o médico perguntaria nos primeiros minutos; o médico
/// abre o atendimento com isso lido. Desligado, o botão some do portal, o cartão some do atendimento e o selo some da recepção
/// (o que já foi respondido fica guardado).
/// </summary>
public sealed class RecursosDaPreConsulta : IRecursosDaArea
{
    public const string PreConsulta = "pre-consulta";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(PreConsulta, "Pré-consulta pelo portal", "O paciente conta pelo portal o motivo da consulta antes de vir, e o médico lê no atendimento.",
            "Portal", "Portal › Consultas › Preparar a consulta · Consultório › Atendimento", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.PortalDoPaciente,
            Rotas: ["portal/consultas/preparar"]),
    ];
}
