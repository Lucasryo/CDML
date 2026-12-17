using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// O repasse do dia (docs/decisoes/financeiro-repasses.md, item 18) sobre IServicoDeRepasses: só tradução de forma, como
/// <see cref="RepassesSobreOMotor"/> (o campo obrigatório em branco e o resultado do motor na resposta que a tela desenha, com o
/// campo do dia em "Dia"). O cálculo, o que entra no dia e as recusas são do serviço. O estorno é o IRepasses.EstornarAsync.
/// </summary>
public sealed class RepassesDoDiaSobreOMotor(IServicoDeRepasses repasses) : IRepassesDoDia
{
    public Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default) => repasses.ResumirDiaAsync(dia, ct);

    public Task<PreviaDoDia?> DetalharDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default) => repasses.CalcularPreviaDoDiaAsync(profissionalId, dia, ct);

    public Task<ConferenciaDoRepasse?> ConferirDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default) => repasses.ConferirFechamentoDoDiaAsync(profissionalId, dia, ct);

    public async Task<ResultadoDaAcao> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return FormularioDoRepasseDoDia.FaltandoNoFechamento(pedido)
            ?? Traducao.Criado(await repasses.FecharDiaAsync(pedido, ct), FormularioDoRepasseDoDia.Fechado);
    }

    public async Task<ResultadoDaAcao> CorrigirLinhaAsync(PedidoDeCorrecaoDoDia pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return FormularioDoRepasseDoDia.FaltandoNaCorrecao(pedido)
            ?? Traducao.Criado(await repasses.CorrigirLinhaDoDiaAsync(pedido, ct), FormularioDoRepasseDoDia.Corrigido);
    }

    public async Task<ResultadoDaAcao> DesfazerCorrecaoAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) =>
        FormularioDoRepasseDoDia.FaltandoNoDesfazer(motivo) ?? Traducao.Acao(await repasses.CancelarAjusteAsync(ajusteId, motivo, ct), FormularioDoRepasseDoDia.Desfeito);

    public Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default) => repasses.PreverLoteDoDiaAsync(dia, ct);

    public async Task<RespostaDoLote> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (FormularioDoRepasseDoDia.FaltandoNoLote(pedido) is { } faltando) return new RespostaDoLote(faltando, null);
        var r = await repasses.FecharDiaEmLoteAsync(pedido, ct);
        return r is { Sucesso: true, Valor: { } lote }
            ? new RespostaDoLote(ResultadoDaAcao.Feito(FormularioDeRepasse.FraseDoLote(lote)), lote)
            : new RespostaDoLote(Traducao.Acao(r, string.Empty), null);
    }
}

/// <summary>
/// O que é igual na ligação real, na prévia e na tela do dia: os campos obrigatórios em branco (com a frase junto do campo) e as
/// frases de "feito". Nenhuma regra de negócio: o que vale ou não vale quem decide é o serviço.
/// </summary>
internal static class FormularioDoRepasseDoDia
{
    public const string Fechado = "Dia fechado. A conta a pagar foi gerada.";
    public const string FechadoAguardando = "Dia fechado. A conta a pagar foi gerada e aguarda aprovação.";
    public const string Reaberto = "Dia reaberto. A conta a pagar foi cancelada e os atendimentos voltaram a ficar a fechar.";
    public const string Corrigido = "Valor corrigido. A correção entra no fechamento do dia, com o motivo.";
    /// <summary>A frase do serviço quando o recálculo não dá o valor que a tela mostrava (a prévia repete).</summary>
    public const string LinhaMudou = "O valor desta linha mudou desde que a tela foi aberta: recarregue e confira.";
    public const string Desfeito = "Correção desfeita. Fica na trilha, com o motivo.";

    /// <summary>v121: o valor certo e o motivo da correção, antes de chamar o serviço.</summary>
    public static ResultadoDaAcao? FaltandoNaCorrecao(PedidoDeCorrecaoDoDia pedido) =>
        Traducao.Faltando((pedido.ValorCerto is null, "Valor", "Informe o valor certo da linha."),
            (string.IsNullOrWhiteSpace(pedido.Motivo), "Motivo", "Diga o motivo da correção: sai no demonstrativo do profissional."));

    /// <summary>v121: o motivo de desfazer uma correção.</summary>
    public static ResultadoDaAcao? FaltandoNoDesfazer(string? motivo) =>
        Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "Motivo", "Diga o motivo de desfazer a correção: fica na trilha."));

    public static ResultadoDaAcao? FaltandoNoFechamento(PedidoDeFechamentoDoDia pedido) =>
        Traducao.Faltando((pedido.Vencimento is null, "Vencimento", "Informe o vencimento da conta a pagar."));

    public static ResultadoDaAcao? FaltandoNoLote(PedidoDeFechamentoDoDiaEmLote pedido) =>
        Traducao.Faltando((pedido.Vencimento is null, "Vencimento", "Informe o vencimento das contas a pagar."));

    /// <summary>O motivo de reabrir o dia, antes de chamar o estorno (o do mês diria "o mês").</summary>
    public static ResultadoDaAcao? FaltandoNoReabrir(string? motivo) =>
        Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "Motivo", "Diga o motivo de reabrir o dia: fica na trilha, junto do fechamento."));

    /// <summary>
    /// "Ver a conta a pagar": Contas a pagar já na aba onde a conta está e com a busca pela descrição dela (no fragmento, que o
    /// navegador não manda ao servidor).
    /// </summary>
    public static string LinkDaConta(string? conta, DateOnly? vencimento, bool paga, DateOnly hoje) =>
        CDML.Web.Design.BuscaNoEndereco.Com(paga ? "pagar?situacao=paga" : vencimento < hoje ? "pagar?situacao=vencida" : "pagar", conta);

    /// <summary>"Registrar o pagamento" (issue #10): a mesma lista de "Ver a conta a pagar", com acao=pagar, que abre o pagamento
    /// da conta quando a busca acha só ela (o ato é o de Contas a pagar; nada duplicado aqui).</summary>
    public static string LinkParaPagar(string? conta, DateOnly? vencimento, DateOnly hoje) =>
        CDML.Web.Design.BuscaNoEndereco.Com(vencimento < hoje ? "pagar?situacao=vencida&acao=pagar" : "pagar?acao=pagar", conta);

    /// <summary>O vencimento que a tela sugere: o próprio dia, ou hoje se o dia já passou (o motor recusa vencimento antes de hoje).</summary>
    public static DateOnly VencimentoSugerido(DateOnly dia, DateOnly hoje) => dia < hoje ? hoje : dia;
}
