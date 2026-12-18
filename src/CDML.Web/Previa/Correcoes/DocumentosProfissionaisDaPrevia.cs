using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v119 na prévia: os documentos profissionais de verdade (<see cref="DocumentosProfissionais"/>), mais o "Corrigir" sobre os documentos que o
/// consultório da prévia guarda em memória (o serviço de verdade só conhece os da central em banco). A regra de quem corrige é a mesma em
/// espírito: o documento válido, que não é declaração de comparecimento, para quem atende e assina (ou emite em nome).
/// </summary>
internal sealed class DocumentosProfissionaisDaPrevia(IDocumentosProfissionais real, ConsultorioDaPrevia consultorio, ClinicoDaPrevia clinico, IUsuarioAtual usuario,
    Func<IClinicoNaTela> centralDaPrevia)
    : IDocumentosProfissionais
{
    public async Task<RascunhoDoDocumento?> CorrigirAsync(Guid documentoId, CancellationToken ct = default)
    {
        if (await real.CorrigirAsync(documentoId, ct) is { } doBanco) return doBanco;
        if (!consultorio.Documentos.TryGetValue(documentoId, out var g)) return null;
        await centralDaPrevia().DocumentosAsync(g.PacienteId, ct); // numera na central da prévia quem ainda não foi visto lá (vindo de Documentos emitidos)
        if (clinico.FraseSeNaoCorrige(documentoId) is not null) return null;
        var d = g.Dados;
        if (!usuario.Pode(PermissoesDoConsultorio.Atender)) return null;
        if (DoColega(d) && !usuario.Pode(PermissoesDoConsultorio.EmitirEmNome)) return null;
        return new RascunhoDoDocumento(g.PacienteId, RotulosDosDocumentos.ParaCentral(d.Tipo), d.Titulo, d.Texto, d.Especialidade, d.Cid, d.Itens, null,
            d.ProfissionalId, d.Medidas, documentoId, clinico.NumeroNaPrevia(documentoId), d.AtendimentoId);
    }

    public bool PodeCorrigirNaPrevia(DocumentoClinicoNaTela d) =>
        usuario.Pode(PermissoesDoConsultorio.Atender) && !clinico.CanceladoNaPrevia(d.Id)
        && (!DoColega(d) || usuario.Pode(PermissoesDoConsultorio.EmitirEmNome));

    /// <summary>
    /// Na prévia só a Dra. Lívia atende e assina por si; o outro assinante é o colega (emitido em nome dele). O id do documento é o do cadastro
    /// (pelo nome), não o fixo da prévia: por isso "de outro" é o colega, e não "diferente do id fixo" (o robô do Corrigir achou).
    /// </summary>
    private static bool DoColega(DocumentoClinicoNaTela d) =>
        d.ProfissionalId == ConsultorioDaPrevia.ColegaDaPrevia || d.Profissional == ConsultorioDaPrevia.NomeDoColegaDaPrevia;

    public Task<QuemAssina> AssinantesAsync(Guid pacienteId, CancellationToken ct = default) => real.AssinantesAsync(pacienteId, ct);
    public Task<FichaNoDocumento?> FichaAsync(Guid pacienteId, Guid? atendimentoId, CancellationToken ct = default) => real.FichaAsync(pacienteId, atendimentoId, ct);
    public Task<RascunhoDoDocumento?> DuplicarAsync(Guid documentoNaCentralId, CancellationToken ct = default) => real.DuplicarAsync(documentoNaCentralId, ct);
    public Task<IReadOnlyList<DocumentoEmMeuNome>> EmitidosEmMeuNomeAsync(bool soNaoVistos, CancellationToken ct = default) => real.EmitidosEmMeuNomeAsync(soNaoVistos, ct);
    public Task<Resultado> MarcarComoVistosAsync(CancellationToken ct = default) => real.MarcarComoVistosAsync(ct);
    public Task<Resultado> CancelarEmitidoEmMeuNomeAsync(Guid documentoNaCentralId, string motivo, CancellationToken ct = default) =>
        real.CancelarEmitidoEmMeuNomeAsync(documentoNaCentralId, motivo, ct);
    public Task<IReadOnlyList<CampoDaFicha>> CabecalhoAsync(Guid pacienteId, Guid? atendimentoId = null, CancellationToken ct = default) =>
        real.CabecalhoAsync(pacienteId, atendimentoId, ct);
    public Task<TextoPreparado?> PrepararTextoAsync(Guid pacienteId, string? texto, Guid? assinanteId = null, Guid? atendimentoId = null, int? dias = null,
        string? cidAutorizado = null, IReadOnlyList<string>? exames = null, CancellationToken ct = default) =>
        real.PrepararTextoAsync(pacienteId, texto, assinanteId, atendimentoId, dias, cidAutorizado, exames, ct);
}
