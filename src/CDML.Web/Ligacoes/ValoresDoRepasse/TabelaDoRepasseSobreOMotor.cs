using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A tela "Valores do repasse" sobre IServicoDeRepasses: só tradução de forma (o resultado do motor na resposta da tela).</summary>
public sealed class TabelaDoRepasseSobreOMotor(IServicoDeRepasses repasses) : ITabelaDoRepasseNaTela
{
    public const string Gravado = "Valor salvo. Vale desde a data escolhida; o que já foi fechado não muda.";

    public Task<TabelaDoRepasse> LerAsync(Guid? profissionalId, CancellationToken ct = default) => repasses.LerTabelaAsync(profissionalId, ct);

    public async Task<ResultadoDaAcao> DefinirAsync(PedidoDeValorDoRepasse pedido, CancellationToken ct = default) =>
        Traducao.Acao(await repasses.DefinirValorAsync(pedido, ct), Gravado);
}
