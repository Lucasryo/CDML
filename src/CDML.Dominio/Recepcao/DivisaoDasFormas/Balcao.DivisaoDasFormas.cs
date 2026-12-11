using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Quanto foi pago numa forma (a divisão de um comprovante, antes ou depois da correção).</summary>
public sealed record ValorNaForma(FormaNoBalcao Forma, decimal Valor);

/// <summary>
/// O que muda para o comprovante ficar com a divisão certa. <see cref="Mudam"/>: o mesmo valor passa para outra forma (o
/// lançamento só troca de conta). <see cref="Ajustam"/>: a mesma forma, outro valor. <see cref="Saem"/> e <see cref="Entram"/>:
/// formas que deixam de existir ou passam a existir. Quem não está em lista nenhuma não é tocado.
/// </summary>
public sealed record CorrecaoDaDivisao(
    IReadOnlyList<(ParteDoRecebimento Parte, FormaNoBalcao Para)> Mudam,
    IReadOnlyList<(ParteDoRecebimento Parte, decimal Valor)> Ajustam,
    IReadOnlyList<ParteDoRecebimento> Saem,
    IReadOnlyList<ValorNaForma> Entram);

public sealed partial class ParteDoRecebimento
{
    /// <summary>A mesma forma com outro valor: o troco anotado era do valor antigo e sai; parcelas e autorização do cartão ficam.</summary>
    internal void MudarValor(decimal valor, Guid movimentoId)
    {
        (Valor, MovimentoId) = (valor, movimentoId);
        (Entregue, Troco) = (null, null);
    }
}

/// <summary>
/// v118 (dono: "corrigir a divisão"): o pagamento dividido foi lançado com os valores trocados entre as formas. A pessoa diz
/// quanto foi em cada forma; o total não muda. Cobre inverter, juntar, separar e trocar a forma, sem devolver nem receber de novo.
/// </summary>
public sealed partial class RecebimentoNoBalcao
{
    /// <summary>A conferência, SEM mudar nada: recusa o que não pode e diz o que mudaria.</summary>
    public CorrecaoDaDivisao PlanejarDivisao(IReadOnlyList<ValorNaForma> certa)
    {
        ArgumentNullException.ThrowIfNull(certa);
        if (Estornado) throw new RegraVioladaException("Este comprovante foi devolvido inteiro: não há o que corrigir.", "divisao");
        if (certa.Count == 0) throw new RegraVioladaException("Diga quanto foi pago em cada forma.", "divisao");
        if (certa.Any(c => !Enum.IsDefined(c.Forma) || c.Valor <= 0 || !Dinheiro.TemDuasCasas(c.Valor)))
        {
            throw new RegraVioladaException("Cada valor é maior que zero, com até duas casas. Forma sem pagamento fica em branco.", "divisao");
        }

        if (certa.GroupBy(c => c.Forma).Any(g => g.Count() > 1)) throw new RegraVioladaException("Cada forma entra uma vez: some os valores da mesma forma.", "divisao");
        var soma = certa.Sum(c => c.Valor);
        if (soma != Total)
        {
            throw new RegraVioladaException(soma < Total
                ? $"Falta {Dinheiro.Formatar(Total - soma)} para fechar {Dinheiro.Formatar(Total)}. O total do comprovante não muda."
                : $"Passou {Dinheiro.Formatar(soma - Total)} de {Dinheiro.Formatar(Total)}. O total do comprovante não muda.", "divisao");
        }

        var partes = _partes.Where(p => !certa.Contains(new ValorNaForma(p.Forma, p.Valor))).ToList();
        var novas = certa.Where(c => !_partes.Any(p => p.Forma == c.Forma && p.Valor == c.Valor)).ToList();
        if (partes.Count == 0 && novas.Count == 0) throw new RegraVioladaException("Os valores estão iguais aos do comprovante: mude o que está errado.", "divisao");

        // Primeiro o mesmo valor em outra forma (o lançamento só muda de conta); depois a mesma forma com outro valor.
        var mudam = new List<(ParteDoRecebimento, FormaNoBalcao)>();
        foreach (var nova in novas.ToList())
        {
            if (partes.FirstOrDefault(p => p.Valor == nova.Valor) is not { } parte) continue;
            mudam.Add((parte, nova.Forma));
            partes.Remove(parte);
            novas.Remove(nova);
        }

        var ajustam = new List<(ParteDoRecebimento, decimal)>();
        foreach (var nova in novas.ToList())
        {
            if (partes.FirstOrDefault(p => p.Forma == nova.Forma) is not { } parte) continue;
            ajustam.Add((parte, nova.Valor));
            partes.Remove(parte);
            novas.Remove(nova);
        }

        return new CorrecaoDaDivisao(mudam, ajustam, partes, novas);
    }

    /// <summary>
    /// Aplica o plano ao comprovante. <paramref name="refeitos"/>: o lançamento novo das partes que foram anuladas e refeitas;
    /// <paramref name="entram"/>: as formas novas, cada uma com o lançamento dela.
    /// </summary>
    public void CorrigirDivisao(CorrecaoDaDivisao plano, IReadOnlyDictionary<ParteDoRecebimento, Guid> refeitos, IReadOnlyList<(ValorNaForma Nova, Guid MovimentoId)> entram)
    {
        ArgumentNullException.ThrowIfNull(plano);
        ArgumentNullException.ThrowIfNull(refeitos);
        ArgumentNullException.ThrowIfNull(entram);
        foreach (var (parte, para) in plano.Mudam)
        {
            parte.TrocarForma(para);
            if (refeitos.TryGetValue(parte, out var movimento)) parte.PassarParaOLancamento(movimento);
        }

        foreach (var (parte, valor) in plano.Ajustam) parte.MudarValor(valor, refeitos[parte]);
        foreach (var parte in plano.Saem) _partes.Remove(parte);
        _partes.AddRange(entram.Select(e => new ParteDoRecebimento(
            new ParteConferida(e.Nova.Forma, e.Nova.Valor, e.Nova.Valor, 0m, null, null, e.Nova.Forma == FormaNoBalcao.CartaoDeCredito ? 1 : null, null), e.MovimentoId)));
    }
}
