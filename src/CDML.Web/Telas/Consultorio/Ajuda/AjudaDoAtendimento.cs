using CDML.Web.Design;

namespace CDML.Web.Telas.Consultorio;

/// <summary>Os termos do "?" do Atendimento (UI 10). Fora do .razor, que já passa do tamanho.</summary>
public static class AjudaDoAtendimento
{
    public static readonly IReadOnlyList<TermoDaAjuda> Termos =
    [
        new("Usar modelo", "traz o texto do modelo; a lacuna ___ é o que muda a cada paciente. F2 vai à próxima lacuna, Shift F2 volta."),
        new("Abrir a sala", "abre a teleconsulta deste horário. Só aparece quando a clínica liga a teleconsulta."),
        new("Assistente", "sugere um texto para a evolução. A proposta só entra no prontuário com o seu clique."),
    ];
}
