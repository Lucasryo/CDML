using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Dicom;

/// <summary>O exame de imagem no portal do paciente (v84): só o do próprio paciente e só o enviado ao portal (EnviarAoPortal).</summary>
public static class ExamesDicomNoPortal
{
    public const string Tipo = "imagens";

    public static async Task<Stream?> PdfAsync(IDadosDoFinanceiro dados, IArmazenamentoDeArquivos arquivos, Guid pacienteId, Guid exameId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(arquivos);
        var chave = await dados.PrimeiroAsync(
            from e in dados.Ler<ExameDicom>().Where(e => e.Id == exameId && e.PacienteId == pacienteId && e.NoPortal && e.RemovidoEm == null)
            join a in dados.Ler<AnexoDoPaciente>() on e.AnexoDoPdfId equals a.Id
            select a.Chave, ct).ConfigureAwait(false);
        return chave is null ? null : await arquivos.AbrirAsync(chave, ct).ConfigureAwait(false);
    }
}
