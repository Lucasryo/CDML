using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

/// <summary>
/// O termo LGPD e os documentos administrativos do paciente na ficha (Recepção › Pacientes) e a folha do termo para imprimir.
/// Só tradução: as regras e a permissão moram no motor (<see cref="IServicoDoTermoEDosDocumentos"/>).
/// </summary>
public interface ITermoEDocumentosNaTela
{
    Task<TermoEDocumentosNaFicha> LerAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarAceiteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RevogarAceiteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>A folha do termo; nula com a frase da recusa.</summary>
    Task<(TermoParaImprimir? Termo, string? Recusa)> TermoParaImprimirAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ResultadoDaAcao> AnexarAsync(Guid pacienteId, TipoDeDocumentoAdministrativo tipo, string? descricao, Stream conteudo, string nomeOriginal, long tamanho, CancellationToken ct = default);

    /// <summary>O arquivo para baixar; nulo com a frase da recusa.</summary>
    Task<(ArquivoParaAbrir? Arquivo, string? Recusa)> AbrirAsync(Guid documentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RetirarDaFichaAsync(Guid documentoId, CancellationToken ct = default);
}
