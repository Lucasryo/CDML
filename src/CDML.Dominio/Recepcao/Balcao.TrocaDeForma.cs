using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// v112 (dono: ação sem volta do financeiro): a forma de pagamento lançada errada troca-se sem devolver o comprovante nem receber
/// de novo. Aqui, o que muda no comprovante; o lançamento muda de conta em <see cref="CDML.Dominio.Financeiro.Movimento.CorrigirFormaEConta"/>.
/// </summary>
public sealed partial class ParteDoRecebimento
{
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
        if (Estornado) throw new RegraVioladaException("Este comprovante foi devolvido inteiro: não há forma para trocar.", "forma");
        if (de == para) throw new RegraVioladaException("Escolha uma forma diferente da atual.", "forma");
        var parte = _partes.FirstOrDefault(p => p.Forma == de)
            ?? throw new RegraVioladaException("Este comprovante não tem valor recebido nessa forma: recarregue a lista.", "forma");
        parte.TrocarForma(para);
        return parte;
    }
}
