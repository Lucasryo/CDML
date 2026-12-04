namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// Os rascunhos dos formulários do atendimento: a evolução de hoje e o resumo (alergias e remédios em uso), como a pessoa está
/// digitando, antes de gravar. Arquivo à parte: a Atendimento.razor não cresce.
/// </summary>
public partial class Atendimento
{
    private sealed class Evolucao
    {
        public string? Queixa, Pas, Pad, Fc, Temp, Sat, Peso, Texto, Cid;
    }

    private sealed class FormularioDoResumo
    {
        public string? Alergias { get; set; }
        public string? Remedios { get; set; }
    }
}
