namespace CDML.Web.Contratos;

/// <summary>Ficha do paciente › Termo de dados › "Baixar os dados": a cópia do que a clínica guarda sobre o paciente (LGPD, art. 18).</summary>
public interface IDadosDoPacienteNaTela
{
    Task<ExportacaoGerada> GerarAsync(Guid pacienteId, CancellationToken ct = default);
}
