using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>v109: "Acrescentar procedimento" na linha de hoje da Recepção do dia (pop-out AcrescentarProcedimento).</summary>
public interface IProcedimentosNoBalcaoNaTela
{
    Task<AcrescimoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Campos da tela: "Procedimento", "Quantidade", "Valor", "Motivo".</summary>
    Task<ResultadoDaAcao> AcrescentarAsync(Guid agendamentoId, Guid? opcaoId, int? quantidade, decimal? valorUnitario, string? motivo, CancellationToken ct = default);

    /// <summary>Campos da tela: "Procedimento", "MotivoDeTirar".</summary>
    Task<ResultadoDaAcao> TirarAsync(Guid agendamentoId, Guid procedimentoId, string? motivo, CancellationToken ct = default);
}

/// <summary>Sobre IServicoDosProcedimentosNoBalcao: só tradução (campo vazio vira o erro do campo, sem chamar o motor).</summary>
public sealed class ProcedimentosNoBalcaoSobreOMotor(IServicoDosProcedimentosNoBalcao servico) : IProcedimentosNoBalcaoNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["procedimento"] = "Procedimento", ["quantidade"] = "Quantidade", ["valor"] = "Valor", ["motivo"] = "Motivo",
    };

    private static readonly IReadOnlyDictionary<string, string> CamposDeTirar = new Dictionary<string, string>
    {
        ["procedimento"] = "Procedimento", ["motivo"] = "MotivoDeTirar",
    };

    public Task<AcrescimoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default) => servico.PrepararAsync(agendamentoId, ct);

    public async Task<ResultadoDaAcao> AcrescentarAsync(Guid agendamentoId, Guid? opcaoId, int? quantidade, decimal? valorUnitario, string? motivo, CancellationToken ct = default)
    {
        if (Traducao.Faltando(
                (opcaoId is null, "Procedimento", "Escolha o procedimento na lista."),
                (quantidade is null, "Quantidade", "Informe a quantidade (de 1 a 20).")) is { } falta)
        {
            return falta;
        }

        var r = await servico.AcrescentarAsync(new AcrescimoInformado(agendamentoId, opcaoId!.Value, quantidade!.Value, valorUnitario, motivo), ct);
        return r.Sucesso
            ? ResultadoDaAcao.Feito($"Procedimento acrescentado: {Formato.Dinheiro(r.Valor)} a receber no extra.")
            : Traducao.Acao(r, string.Empty, Campos);
    }

    public async Task<ResultadoDaAcao> TirarAsync(Guid agendamentoId, Guid procedimentoId, string? motivo, CancellationToken ct = default) =>
        Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "MotivoDeTirar", "Diga por que vai tirar o procedimento."))
        ?? Traducao.Acao(await servico.TirarAsync(agendamentoId, procedimentoId, motivo, ct), "Procedimento tirado: a conta do extra foi acertada.", CamposDeTirar);
}
