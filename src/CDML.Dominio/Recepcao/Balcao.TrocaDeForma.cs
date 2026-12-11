using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// v112 (dono: ação sem volta do financeiro): a forma de pagamento lançada errada troca-se sem devolver o comprovante nem receber
/// de novo. Aqui, o que muda no comprovante; o lançamento muda de conta em <see cref="CDML.Dominio.Financeiro.Movimento.CorrigirFormaEConta"/>.
/// </summary>
public sealed partial class ParteDoRecebimento
{
    internal void PassarParaOLancamento(Guid movimentoId) => MovimentoId = movimentoId;

    /// <summary>v112: a parte passa para outra forma; o que era só da forma antiga (entregue, troco, parcelas, autorização) sai.</summary>
    internal void TrocarForma(FormaNoBalcao para)
    {
        Forma = para;
        (Entregue, Troco, Autorizacao) = (null, null, null);
        Parcelas = para == FormaNoBalcao.CartaoDeCredito ? 1 : null;
    }
}

public sealed partial class RecebimentoNoBalcao
{
    /// <summary>
    /// v112 (dono: trocar a forma de pagamento sem estornar): a parte recebida na forma <paramref name="de"/> passa para
    /// <paramref name="para"/>. O valor e o comprovante ficam; devolve a parte trocada (o lançamento dela muda de conta junto).
    /// </summary>
    public ParteDoRecebimento TrocarForma(FormaNoBalcao de, FormaNoBalcao para)
    {
        var parte = ParteParaTrocarForma(de, para);
        parte.TrocarForma(para);
        return parte;
    }

    /// <summary>
    /// A conferência da troca, SEM mudar nada: devolve a parte que seria trocada. Cada forma entra uma vez no comprovante (a regra
    /// de quando ele nasce): o comprovante dividido que já tem a forma de destino não troca (seriam duas partes na mesma forma).
    /// </summary>
    /// <summary>A parte passa a apontar para o lançamento do ajuste (caixa do dia fechado: o original é anulado e outro entra).</summary>
    public void PassarParaOLancamento(ParteDoRecebimento parte, Guid movimentoId)
    {
        if (!_partes.Contains(parte)) throw new RegraVioladaException("Essa forma não é deste comprovante: recarregue a lista.", "forma");
        parte.PassarParaOLancamento(movimentoId);
    }

    public ParteDoRecebimento ParteParaTrocarForma(FormaNoBalcao de, FormaNoBalcao para)
    {
        if (Estornado) throw new RegraVioladaException("Este comprovante foi devolvido inteiro: não há forma para trocar.", "forma");
        if (de == para) throw new RegraVioladaException("Escolha uma forma diferente da atual.", "forma");
        var parte = _partes.FirstOrDefault(p => p.Forma == de)
            ?? throw new RegraVioladaException("Este comprovante não tem valor recebido nessa forma: recarregue a lista.", "forma");
        if (_partes.Any(p => p.Forma == para))
        {
            throw new RegraVioladaException($"Este comprovante já tem valor em {RegrasDoBalcao.Nome(para)}: para juntar ou mudar os valores, use \"Corrigir a divisão…\".", "forma");
        }

        return parte;
    }
}
