using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Contratos;

// A sala de procedimentos na tela: o que os profissionais marcaram hoje e o registro do que a sala fez. As formas são as do
// motor (CDML.Aplicacao.Consultorio.SalaDeProcedimentos); a tela só traduz.

public interface ISalaNaTela
{
    Task<FilaDaSala> FilaAsync(CancellationToken ct = default);

    /// <summary>Campos: Desfecho, Observacao, Conselho.</summary>
    Task<ResultadoDaAcao> RegistrarAsync(Guid procedimentoId, DesfechoNaSala desfecho, string? observacao, CancellationToken ct = default);
}
