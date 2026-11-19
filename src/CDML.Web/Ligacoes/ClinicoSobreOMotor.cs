using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O núcleo clínico sobre o motor (IServicoDoClinico e IConsultasDoClinico). Só traduz.</summary>
public sealed class ClinicoSobreOMotor(IServicoDoClinico servico, IConsultasDoClinico consultas) : IClinicoNaTela
{
    public Task<IReadOnlyList<AlergiaOuProblemaNaTela>> ProblemasAsync(Guid pacienteId, CancellationToken ct = default) => consultas.ProblemasAsync(pacienteId, ct);

    public async Task<ResultadoDaAcao> AdicionarProblemaAsync(Guid pacienteId, AlergiaOuProblemaInformado informado, CancellationToken ct = default)
    {
        var r = await servico.AdicionarProblemaAsync(pacienteId, informado, ct);
        var t = Traducao.Acao(r, $"{RotulosDoClinico.Rotulo(informado.Tipo)} registrada.");
        return t.Ok ? ResultadoDaAcao.Feito(t.Mensagem, r.Valor) : t;
    }

    public async Task<ResultadoDaAcao> ResolverProblemaAsync(Guid problemaId, CancellationToken ct = default) =>
        Traducao.Acao(await servico.ResolverProblemaAsync(problemaId, ct), "Marcado como resolvido. Sai do alerta e fica no histórico.");

    public async Task<ResultadoDaAcao> MarcarEnganoAsync(Guid problemaId, string? motivo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.MarcarEnganoAsync(problemaId, motivo, ct), "Marcado como registrado por engano. Nada foi apagado.");

    public Task<IReadOnlyList<AlertaDeAlergia>> AlertasDeAlergiaAsync(Guid pacienteId, IReadOnlyList<string> itens, CancellationToken ct = default) =>
        consultas.AlertasDeAlergiaAsync(pacienteId, itens, ct);

    public Task<IReadOnlyList<MedicamentoNaBusca>> BuscarMedicamentosAsync(string? termo, int limite = 8, CancellationToken ct = default) =>
        consultas.BuscarMedicamentosAsync(termo, limite, ct);

    public Task<IReadOnlyList<DocumentoNaCentral>> DocumentosAsync(Guid pacienteId, CancellationToken ct = default) => consultas.DocumentosAsync(pacienteId, ct);

    public async Task<CopiaNaTela> CopiaDoProntuarioAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var r = await servico.CopiaDoProntuarioAsync(pacienteId, ct);
        return r.Sucesso && r.Valor is { } c
            ? new CopiaNaTela(ResultadoDaAcao.Feito("Cópia do prontuário pronta para imprimir.", c.PacienteId), c)
            : new CopiaNaTela(Traducao.Acao(r, string.Empty), null);
    }

    public async Task<SegundaViaNaTela> SegundaViaAsync(Guid documentoId, CancellationToken ct = default)
    {
        var r = await servico.SegundaViaAsync(documentoId, ct);
        return r.Sucesso && r.Valor is { } v
            ? new SegundaViaNaTela(ResultadoDaAcao.Feito("2ª via pronta para imprimir.", v.Documento.Id), v)
            : new SegundaViaNaTela(Traducao.Acao(r, string.Empty), null);
    }

    public async Task<ResultadoDaAcao> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.CancelarDocumentoAsync(documentoId, motivo, ct), "Documento cancelado. Quem conferir o código vê que foi cancelado.");

    public Task<ConferenciaDoDocumento?> ConferirAsync(string? codigo, CancellationToken ct = default) => consultas.ConferirAsync(codigo, ct);

    public Task<IReadOnlyList<LeituraDoProntuarioNaTela>> LeiturasAsync(FiltroDeLeituras filtro, CancellationToken ct = default) => consultas.LeiturasAsync(filtro, ct);
}
