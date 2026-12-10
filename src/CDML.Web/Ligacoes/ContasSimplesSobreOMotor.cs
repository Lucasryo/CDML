using CDML.Aplicacao.Financeiro.Contas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>As contas simples sobre IServicoDasContasSimples: só tradução (o campo do motor vira o da tela).</summary>
public sealed class ContasSimplesSobreOMotor(IServicoDasContasSimples servico) : IContasSimplesNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["quem"] = "Quem", ["valor"] = "Valor", ["vencimento"] = "Vencimento", ["categoria"] = "Categoria", ["parcelas"] = "Parcelas", ["conta"] = "Conta",
    };

    public Task<ListaDasContas> ListarAsync(FiltroDasContas filtro, CancellationToken ct = default) => servico.ListarAsync(filtro, ct);

    public Task<SugestaoDaConta> SugerirAsync(NaturezaDoTitulo natureza, Guid? quemId, CancellationToken ct = default) => servico.SugerirAsync(natureza, quemId, ct);

    public Task<ContaParecida?> ParecidaAsync(Guid quemId, decimal valor, DateOnly vencimento, CancellationToken ct = default) => servico.ParecidaAsync(quemId, valor, vencimento, ct);

    public async Task<ResultadoDaAcao> CriarAsync(ContaNova conta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conta);
        var r = await servico.CriarAsync(conta, ct);
        return Traducao.Criado(r, $"Conta lançada: {Formato.Dinheiro(conta.Valor)}{(conta.Parcelas > 1 ? $" em {conta.Parcelas} parcelas" : string.Empty)}.", Campos);
    }

    public async Task<ResultadoDaAcao> PagarAsync(Guid parcelaId, Guid chave, Guid? formaId = null, DateOnly? data = null, decimal? valor = null, CancellationToken ct = default) =>
        Traducao.Criado(await servico.PagarAsync(parcelaId, chave, formaId: formaId, data: data, valor: valor, ct: ct), "Pago. Você pode desfazer nos próximos minutos.", Campos);

    public async Task<ResultadoDaAcao> DesfazerAsync(Guid movimentoId, string? motivo = null, CancellationToken ct = default) =>
        Traducao.Acao(await servico.DesfazerAsync(movimentoId, motivo, ct), "Pagamento desfeito: a conta voltou para em aberto.", Campos);

    public Task<TrocaNaConta> FormasParaTrocarAsync(Guid movimentoId, CancellationToken ct = default) => servico.FormasParaTrocarAsync(movimentoId, ct);

    public async Task<ResultadoDaAcao> TrocarFormaAsync(Guid movimentoId, Guid? formaId, string? motivo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.TrocarFormaAsync(movimentoId, formaId, motivo, ct), "Forma de pagamento trocada. O valor não mudou.",
            new Dictionary<string, string> { ["forma"] = "Forma", ["motivo"] = "Motivo" });
}
