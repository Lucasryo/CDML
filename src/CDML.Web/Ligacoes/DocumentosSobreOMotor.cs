using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Os documentos e os modelos do médico sobre o motor (IServicoDosDocumentos e IConsultasDosDocumentos). Só traduz.</summary>
public sealed class DocumentosSobreOMotor(IServicoDosDocumentos servico, IConsultasDosDocumentos consultas, IConsultasDosEmitidos emitidos) : IDocumentosNaTela
{
    private static ResultadoDaAcao Acao(CDML.Aplicacao.Financeiro.Resultado r, string feito, Guid? id = null)
    {
        var t = Traducao.Acao(r, feito);
        return t.Ok && id is not null ? ResultadoDaAcao.Feito(feito, id) : t;
    }

    public Task<ExtrasDoAtendimento?> ExtrasAsync(Guid atendimentoId, CancellationToken ct = default) => consultas.ExtrasAsync(atendimentoId, ct);

    public async Task<DocumentoEmitido> EmitirAsync(Guid atendimentoId, DocumentoInformado documento, CancellationToken ct = default)
    {
        var r = await servico.EmitirAsync(atendimentoId, documento, ct);
        return r.Sucesso && r.Valor is { } d
            ? new DocumentoEmitido(ResultadoDaAcao.Feito($"{RotulosDosDocumentos.Rotulo(d.Tipo)} pronto para imprimir", d.Id), d)
            : new DocumentoEmitido(Acao(r, string.Empty), null);
    }

    public Task<DocumentoEmitido> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, CancellationToken ct = default) =>
        EmitirSemAtendimentoAsync(pacienteId, documento, null, ct);

    public async Task<DocumentoEmitido> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, Guid? assinanteId, CancellationToken ct = default)
    {
        var r = await servico.EmitirSemAtendimentoAsync(pacienteId, documento, assinanteId, ct);
        return r.Sucesso && r.Valor is { } d
            ? new DocumentoEmitido(ResultadoDaAcao.Feito($"{RotulosDosDocumentos.Rotulo(d.Tipo)} pronto para imprimir", d.Id), d)
            : new DocumentoEmitido(Acao(r, string.Empty), null);
    }

    public Task<DocumentoClinicoNaTela?> DocumentoAsync(Guid documentoId, CancellationToken ct = default) => consultas.DocumentoAsync(documentoId, ct);

    public Task<EmitidosNaTela> EmitidosAsync(FiltroDeEmitidos filtro, CancellationToken ct = default) => emitidos.EmitidosAsync(filtro, ct);

    public Task<FolhaDoEmitido?> FolhaDoEmitidoAsync(Guid id, CancellationToken ct = default) => emitidos.FolhaAsync(id, ct);

    public Task<bool> RegistrarImpressaoDoEmitidoAsync(Guid id, CancellationToken ct = default) => emitidos.RegistrarImpressaoAsync(id, ct);

    public async Task<ResultadoDaAcao> PreencherFichaAsync(Guid atendimentoId, Guid modeloId, IReadOnlyDictionary<string, string?> respostas, CancellationToken ct = default)
    {
        var r = await servico.PreencherFichaAsync(atendimentoId, modeloId, respostas, ct);
        return Acao(r, "Ficha salva", r.Sucesso ? r.Valor : null);
    }

    public Task<ModelosDoProfissional> ModelosAsync(CancellationToken ct = default) => consultas.ModelosAsync(ct);

    public Task<ClinicaNoDocumento> ClinicaAsync(CancellationToken ct = default) => consultas.ClinicaAsync(ct);

    public async Task<ResultadoDaAcao> SalvarModeloDeFichaAsync(Guid? modeloId, ModeloDeFichaInformado modelo, CancellationToken ct = default)
    {
        var r = await servico.SalvarModeloDeFichaAsync(modeloId, modelo, ct);
        return Acao(r, "Modelo salvo", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> ArquivarModeloDeFichaAsync(Guid modeloId, CancellationToken ct = default) =>
        Acao(await servico.ArquivarModeloDeFichaAsync(modeloId, ct), "Modelo arquivado");

    public async Task<ResultadoDaAcao> SalvarTextoAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct = default)
    {
        var r = await servico.SalvarTextoAsync(modeloId, modelo, ct);
        return Acao(r, modelo.Tipo == Dominio.Consultorio.TipoDeModeloDeTexto.FraseDaEvolucao ? "Frase salva" : "Modelo salvo", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> ArquivarTextoAsync(Guid modeloId, CancellationToken ct = default) =>
        Acao(await servico.ArquivarTextoAsync(modeloId, ct), "Arquivado");

    public async Task<ResultadoDaAcao> FavoritarCidAsync(string? cid, string? descricao, CancellationToken ct = default)
    {
        var r = await servico.FavoritarCidAsync(cid, descricao, ct);
        return Acao(r, "CID nos favoritos", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> DesfavoritarCidAsync(Guid favoritoId, CancellationToken ct = default) =>
        Acao(await servico.DesfavoritarCidAsync(favoritoId, ct), "CID fora dos favoritos");
}
