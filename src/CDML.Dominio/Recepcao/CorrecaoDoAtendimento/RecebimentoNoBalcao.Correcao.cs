using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

public sealed partial class RecebimentoNoBalcao
{
    /// <summary>
    /// v118 (A1): o horário foi lançado com o paciente ou o médico errado: o comprovante passa a dizer o certo. Número, valor,
    /// formas e quem recebeu não mudam; a trilha do ato guarda o de e o para.
    /// </summary>
    public void CorrigirAtendimento(Guid pacienteId, string referente)
    {
        if (pacienteId == Guid.Empty || string.IsNullOrWhiteSpace(referente)) throw new RegraVioladaException("Escolha o paciente e o atendimento certos.", "recebimento");
        PacienteId = pacienteId;
        Referente = referente.Length > 300 ? referente[..300] : referente;
    }
}
