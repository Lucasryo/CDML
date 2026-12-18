using CDML.Aplicacao.Financeiro;

namespace CDML.Web.Contratos;

/// <summary>
/// v121: a tela "Valores do repasse" (os valores de um profissional em tabela, no molde de Serviços e preços). A montagem e a
/// gravação são do serviço de repasses; a tela desenha e devolve a frase da recusa junto da célula.
/// </summary>
public interface ITabelaDoRepasseNaTela
{
    /// <summary>A tabela do profissional (nulo ou que saiu: o primeiro ativo).</summary>
    Task<TabelaDoRepasse> LerAsync(Guid? profissionalId, CancellationToken ct = default);

    /// <summary>Muda uma célula: vale desde o dia pedido (nulo: hoje); o que já foi fechado não muda. A recusa volta no campo Valor.</summary>
    Task<ResultadoDaAcao> DefinirAsync(PedidoDeValorDoRepasse pedido, CancellationToken ct = default);
}
