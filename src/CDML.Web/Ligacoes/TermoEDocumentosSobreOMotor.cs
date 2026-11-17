using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O termo e os documentos do paciente sobre <see cref="IServicoDoTermoEDosDocumentos"/>: só tradução.</summary>
public sealed class TermoEDocumentosSobreOMotor(IServicoDoTermoEDosDocumentos servico) : ITermoEDocumentosNaTela
{
    public Task<TermoEDocumentosNaFicha> LerAsync(Guid pacienteId, CancellationToken ct = default) => servico.LerAsync(pacienteId, ct);

    public async Task<ResultadoDaAcao> RegistrarAceiteAsync(Guid pacienteId, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.RegistrarAceiteAsync(pacienteId, ct), "Aceite do termo registrado.", pacienteId);

    public async Task<ResultadoDaAcao> RevogarAceiteAsync(Guid pacienteId, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.RevogarAceiteAsync(pacienteId, ct), "Aceite revogado.", pacienteId);

    public async Task<(TermoParaImprimir? Termo, string? Recusa)> TermoParaImprimirAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var r = await servico.TermoParaImprimirAsync(pacienteId, ct);
        return r.Sucesso ? (r.Valor, null) : (null, r.Mensagem ?? "Não foi possível montar o termo.");
    }

    public async Task<ResultadoDaAcao> AnexarAsync(Guid pacienteId, TipoDeDocumentoAdministrativo tipo, string? descricao, Stream conteudo, string nomeOriginal, long tamanho,
        CancellationToken ct = default)
    {
        var r = await servico.AnexarAsync(pacienteId, tipo, descricao, conteudo, nomeOriginal, tamanho, ct);
        return PendenciasSobreOMotor.Traduzir(r, "Documento anexado à ficha.", r.Sucesso ? r.Valor : null);
    }

    public async Task<(ArquivoParaAbrir? Arquivo, string? Recusa)> AbrirAsync(Guid documentoId, CancellationToken ct = default)
    {
        var r = await servico.AbrirAsync(documentoId, ct);
        return r.Sucesso ? (r.Valor, null) : (null, r.Mensagem ?? "Não foi possível abrir o documento.");
    }

    public async Task<ResultadoDaAcao> RetirarDaFichaAsync(Guid documentoId, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.RetirarDaFichaAsync(documentoId, ct), "Documento retirado da ficha.", documentoId);
}
