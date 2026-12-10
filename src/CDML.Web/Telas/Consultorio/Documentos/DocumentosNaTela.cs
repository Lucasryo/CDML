using CDML.Aplicacao.Consultorio;

namespace CDML.Web.Contratos;

// Consultório v8 na tela: documentos do médico, fichas estruturadas e atalhos. As formas são as do motor
// (CDML.Aplicacao.Consultorio, ContratosDosDocumentos); a tela só traduz o resultado (recusado = nada gravado, com a frase
// junto do campo). LGPD: quem não lê o prontuário recebe nulo e a tela esconde o bloco.

/// <summary>O documento emitido (para imprimir) ou a recusa.</summary>
public sealed record DocumentoEmitido(ResultadoDaAcao Resultado, DocumentoClinicoNaTela? Documento);

/// <summary>Os documentos novos, os modelos e os atalhos do médico.</summary>
public interface IDocumentosNaTela
{
    /// <summary>Os extras do atendimento; nulo se não existe ou se a pessoa não lê o prontuário.</summary>
    Task<ExtrasDoAtendimento?> ExtrasAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Campos: Tipo, Titulo, Texto, Especialidade, Cid, Itens.</summary>
    Task<DocumentoEmitido> EmitirAsync(Guid atendimentoId, DocumentoInformado documento, CancellationToken ct = default);

    /// <summary>O mesmo documento sem atendimento (Documentos › Novo documento): laudo, encaminhamento, termo, receita de controle especial.</summary>
    Task<DocumentoEmitido> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): o Master emite em nome do profissional; controle especial, nunca.</summary>
    Task<DocumentoEmitido> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, Guid? assinanteId, CancellationToken ct = default);

    /// <summary>Nulo se não existe ou se a pessoa não lê o prontuário.</summary>
    Task<DocumentoClinicoNaTela?> DocumentoAsync(Guid documentoId, CancellationToken ct = default);

    /// <summary>v118: a aba Documentos emitidos (IConsultasDosEmitidos): mais novos primeiro, paginado; vazio para quem não vê.</summary>
    Task<EmitidosNaTela> EmitidosAsync(FiltroDeEmitidos filtro, CancellationToken ct = default);

    /// <summary>v118: a folha A4 do documento emitido (Abrir e Imprimir); nulo se não existe ou a pessoa não o vê. Registra a leitura.</summary>
    Task<FolhaDoEmitido?> FolhaDoEmitidoAsync(Guid id, CancellationToken ct = default);

    /// <summary>v118: a impressão vai para "Quem leu o prontuário"; falso quando a pessoa não imprime este documento.</summary>
    [CDML.Web.Ligacoes.Grava]   // grava a impressão na trilha e devolve se a pessoa imprime
    Task<bool> RegistrarImpressaoDoEmitidoAsync(Guid id, CancellationToken ct = default);

    /// <summary>Campos: Modelo, Respostas.</summary>
    Task<ResultadoDaAcao> PreencherFichaAsync(Guid atendimentoId, Guid modeloId, IReadOnlyDictionary<string, string?> respostas, CancellationToken ct = default);

    Task<ModelosDoProfissional> ModelosAsync(CancellationToken ct = default);

    /// <summary>Campos: Nome, Especialidade, Campos.</summary>
    Task<ResultadoDaAcao> SalvarModeloDeFichaAsync(Guid? modeloId, ModeloDeFichaInformado modelo, CancellationToken ct = default);

    Task<ResultadoDaAcao> ArquivarModeloDeFichaAsync(Guid modeloId, CancellationToken ct = default);

    /// <summary>Campos: Nome, Texto.</summary>
    Task<ResultadoDaAcao> SalvarTextoAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct = default);

    Task<ResultadoDaAcao> ArquivarTextoAsync(Guid modeloId, CancellationToken ct = default);

    /// <summary>Campo: Cid.</summary>
    Task<ResultadoDaAcao> FavoritarCidAsync(string? cid, string? descricao, CancellationToken ct = default);

    Task<ResultadoDaAcao> DesfavoritarCidAsync(Guid favoritoId, CancellationToken ct = default);

    /// <summary>A clínica no rodapé de todo documento impresso do consultório (da configuração).</summary>
    Task<ClinicaNoDocumento> ClinicaAsync(CancellationToken ct = default);
}
