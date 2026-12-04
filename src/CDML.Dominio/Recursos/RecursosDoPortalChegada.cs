namespace CDML.Dominio.Recursos;

/// <summary>
/// v111: o dia da consulta pelo celular do paciente. "Cheguei" avisa a recepção (não registra a chegada sozinho), "Confirmar
/// presença" e "Vou me atrasar" com um toque, e "Sua vez está chegando" (a posição aproximada e a espera estimada, sem nome de
/// ninguém, sem senha numerada e sem chamada).
/// </summary>
public sealed class RecursosDoPortalChegada : IRecursosDaArea
{
    public const string Cheguei = "cheguei-pelo-portal";
    public const string ConfirmarEAtraso = "confirmar-e-atraso-pelo-portal";
    public const string SuaVez = "sua-vez-no-portal";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(Cheguei, "Cheguei pelo celular",
            "No dia da consulta, de 60 minutos antes até o horário, o paciente toca em Cheguei no portal. A recepção vê o aviso na linha e confirma a chegada.",
            "Portal", "Portal › Início e Consultas · Recepção › Recepção do dia (selo na linha)", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.PortalDoPaciente),
        new(ConfirmarEAtraso, "Confirmar presença e avisar atraso pelo portal",
            "O paciente confirma a presença com um toque e, no dia, avisa que vai se atrasar 10, 20 ou 30 minutos. O horário e a situação não mudam.",
            "Portal", "Portal › Início e Consultas · Recepção › Recepção do dia (selo na linha)", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.PortalDoPaciente),
        new(SuaVez, "Sua vez está chegando",
            "Depois da chegada registrada, o portal mostra quantas pessoas estão antes e a espera estimada. É uma estimativa, sem nome de outros pacientes.",
            "Portal", "Portal › Início e Consultas", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.PortalDoPaciente),
    ];
}
