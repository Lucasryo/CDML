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

        var p = ParcelaParaDevolver(valor);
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
    /// v114: "Lançar saída" ligada ao atendimento tira o valor desta conta: o próprio movimento da saída passa a ser da parcela
    /// (deixa de contar como despesa), e o recebido e o valor da conta descem juntos, como na devolução de parte.
    /// </summary>
    public AjusteDeValorDoTitulo AbaterPelaSaida(Movimento saida, DateOnly competencia, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(saida);
        var valor = -saida.Valor;
        var p = ParcelaParaDevolver(valor);
        if (valor > p.ValorBaixado) throw new RegraVioladaException("A saída passa do que foi recebido nesta conta.", "valor");
        saida.LigarAParcela(this, p, -valor);
        p.DesfazerBaixa(valor);
        p.AjustarValor(p.Valor - valor);
        return AjusteDeValorDoTitulo.Novo(this, p, -valor, saida.Data, competencia, origem, referenciaId, motivo, autor, agora);
    }

    /// <summary>v114: a saída ligada foi desfeita: o valor e o recebido voltam à parcela (o estorno traz o principal com o sinal contrário).</summary>
    public AjusteDeValorDoTitulo RefazerDaSaida(Movimento estorno, DateOnly competencia, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(estorno);
        var p = ObterParcela(estorno.ParcelaId!.Value);
        var valor = estorno.ValorPrincipal;
        p.AjustarValor(p.Valor + valor);
        p.DesfazerBaixa(-valor);
        return AjusteDeValorDoTitulo.Novo(this, p, valor, estorno.Data, competencia, origem, referenciaId, motivo, autor, agora);
    }

    /// <summary>A parcela de onde a devolução sai: a única; na conta parcelada, a última que recebeu pelo menos esse valor.</summary>
    private Parcela ParcelaParaDevolver(decimal valor)
    {
        if (_parcelas.Count == 1 || Cancelado || valor <= 0 || !Dinheiro.TemDuasCasas(valor)) return ParcelaUnicaParaAjuste(valor);
        return _parcelas.OrderByDescending(p => p.Numero).FirstOrDefault(p => p.ValorBaixado >= valor)
            ?? throw new RegraVioladaException(
                $"Esta conta é parcelada: devolva até o recebido de uma parcela por vez ({Dinheiro.Formatar(_parcelas.Max(p => p.ValorBaixado))}).", "valor");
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
