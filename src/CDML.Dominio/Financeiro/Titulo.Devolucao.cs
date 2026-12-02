namespace CDML.Dominio.Financeiro;

public sealed partial class Titulo
{
    /// <summary>
    /// v106 (dono, 02/12/2026: "estorno parcial para evitar ficar tendo que relançar e ajustar o valor total"): devolve PARTE do que
    /// foi recebido nesta conta a receber de uma parcela. No mesmo ato: o movimento de devolução (na conta da forma escolhida), a
    /// baixa desce e o valor da conta desce junto (com o ajuste gravado). A conta continua quitada pelo que ficou: o comprovante vale
    /// pelo resto, sem estornar tudo e lançar de novo. <paramref name="competencia"/>: a do título com o mês aberto; fechado, a do fato.
    /// </summary>
    public (Movimento Devolucao, AjusteDeValorDoTitulo Ajuste) DevolverParteDaBaixa(Guid contaId, decimal valor, Guid? formaDePagamentoId, DateOnly data,
        DateOnly competencia, Guid? sessaoDeCaixaId, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Natureza != NaturezaDoTitulo.Receber)
        {
            throw new RegraVioladaException("Só conta a receber tem devolução de parte do recebido.", "titulo");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo da devolução: ele fica na trilha.", "motivo");
        }

        var p = ParcelaUnicaParaAjuste(valor);
        if (valor > p.ValorBaixado)
        {
            throw new RegraVioladaException(
                $"A devolução ({Dinheiro.Formatar(valor)}) passa do que foi recebido nesta conta ({Dinheiro.Formatar(p.ValorBaixado)}).", "valor");
        }

        var devolucao = Movimento.DevolucaoDeParte(this, p, contaId, data, valor, formaDePagamentoId, sessaoDeCaixaId, motivo, autor, agora);
        p.DesfazerBaixa(valor);
        p.AjustarValor(p.Valor - valor);
        return (devolucao, AjusteDeValorDoTitulo.Novo(this, p, -valor, data, competencia, origem, referenciaId, motivo, autor, agora));
    }

    /// <summary>
    /// v106 (revisão da Qualidade): o estorno de uma baixa nunca desfaz mais do que a parcela ainda tem baixado. Depois de uma
    /// devolução de parte, estornar o pagamento inteiro (por Contas a receber) devolveria mais do que entrou.
    /// </summary>
    private Movimento SemPassarDoBaixado(Movimento original)
    {
        // O já estornado segue para a recusa do próprio movimento ("já foi devolvido").
        if (original.Vivo && original.ValorPrincipal > ObterParcela(original.ParcelaId!.Value).ValorBaixado)
        {
            throw new RegraVioladaException("Parte deste recebimento já foi devolvida: devolva o que sobra por \"Devolver parte\".", "movimento");
        }

        return original;
    }
}
