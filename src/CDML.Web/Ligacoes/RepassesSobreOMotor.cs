using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// A tela Repasses sobre IServicoDeRepasses: só tradução de forma (campo obrigatório em branco e o resultado do motor
/// na resposta que a tela desenha). O cálculo, a escolha da regra e as recusas são do serviço.
/// </summary>
public sealed class RepassesSobreOMotor(IServicoDeRepasses repasses) : IRepasses
{
    public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => repasses.ResumirAsync(ano, mes, ct);

    public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => repasses.CalcularPreviaAsync(profissionalId, ano, mes, ct);

    public async Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return FormularioDeRepasse.FaltandoNoFechamento(pedido)
            ?? Traducao.Acao(await repasses.FecharAsync(pedido, ct), FormularioDeRepasse.Fechado);
    }

    public async Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) =>
        FormularioDeRepasse.FaltandoNoEstorno(motivo)
        ?? Traducao.Acao(await repasses.EstornarFechamentoAsync(fechamentoId, motivo, ct), FormularioDeRepasse.Estornado);

    public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => repasses.ListarRegrasAsync(incluirEncerradas, ct);

    public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => repasses.OpcoesParaRegraAsync(ct);

    public async Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(regra);
        return FormularioDeRepasse.FaltandoNaRegra(regra)
            ?? Traducao.Acao(await repasses.IncluirRegraAsync(FormularioDeRepasse.Nova(regra), ct), FormularioDeRepasse.RegraIncluida);
    }

    public async Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) =>
        FormularioDeRepasse.FaltandoNoEncerramento(ultimoDia)
        ?? Traducao.Acao(await repasses.EncerrarRegraAsync(regraId, ultimoDia!.Value, ct), FormularioDeRepasse.RegraEncerrada);
}

/// <summary>
/// O que é igual na ligação real e na prévia: os campos obrigatórios em branco (com a frase junto do campo) e as frases
/// de "feito". Nenhuma regra de negócio: o que vale ou não vale quem decide é o serviço.
/// </summary>
internal static class FormularioDeRepasse
{
    public const string Fechado = "Repasse fechado. A conta a pagar foi gerada.";
    public const string Estornado = "Fechamento estornado. A conta a pagar foi cancelada e o repasse voltou a fechar.";
    public const string RegraIncluida = "Regra de repasse cadastrada.";
    public const string RegraEncerrada = "Regra encerrada. O que já foi fechado não muda.";

    public static ResultadoDaAcao? FaltandoNoFechamento(PedidoDeFechamentoDeRepasse pedido) =>
        Traducao.Faltando((pedido.Vencimento is null, "Vencimento", "Informe o vencimento da conta a pagar."));

    public static ResultadoDaAcao? FaltandoNoEstorno(string? motivo) =>
        Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "Motivo", "Diga o motivo do estorno: fica na trilha, junto do fechamento."));

    public static ResultadoDaAcao? FaltandoNaRegra(RegraDeRepasseInformada regra) => Traducao.Faltando(
        (regra.ProfissionalId is null, "Profissional", "Escolha o profissional."),
        (regra.Valor is null, "Valor", regra.Tipo == Dominio.Financeiro.TipoDeRepasse.Percentual ? "Informe o percentual, como 60 ou 37,5." : "Informe o valor por procedimento."),
        (regra.Base is null, "Base", "Escolha se o repasse é sobre o faturado ou sobre o recebido."),
        (regra.VigenteDe is null, "VigenteDe", "Informe a partir de quando a regra vale."));

    public static ResultadoDaAcao? FaltandoNoEncerramento(DateOnly? ultimoDia) =>
        Traducao.Faltando((ultimoDia is null, "VigenteAte", "Informe o último dia em que a regra vale."));

    public static NovaRegraDeRepasse Nova(RegraDeRepasseInformada r) =>
        new(r.ProfissionalId!.Value, r.ConvenioId, r.CodigoDoProcedimento, r.Tipo, r.Valor!.Value, r.Base!.Value, r.VigenteDe!.Value);
}
