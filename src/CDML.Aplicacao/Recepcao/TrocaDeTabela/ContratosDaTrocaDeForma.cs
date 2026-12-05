namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v114: o que a tela mostra ANTES de confirmar a troca de forma (particular, convênio sem ANS, convênio com guia), e o que foi feito
/// depois. Nada aqui grava.
/// </summary>
/// <param name="De">A forma de agora: "particular" ou o nome do convênio.</param>
/// <param name="Para">A forma escolhida.</param>
/// <param name="ValorDe">A conta a receber de agora; nulo: não há conta (convênio com guia, sem preço, pacote).</param>
/// <param name="ValorPara">O valor na forma nova; nulo: não há conta no balcão (convênio com guia, pacote) ou a tabela não tem preço.</param>
/// <param name="Pago">O que já foi recebido desta conta.</param>
/// <param name="AReceber">O que falta receber na forma nova.</param>
/// <param name="ADevolver">O que foi recebido a mais: a devolução é feita no caixa, nada se devolve sozinho.</param>
/// <param name="PedeValor">A tabela nova não tem preço para este atendimento: a tela pede o valor combinado (já recebido, sem ele a troca não grava).</param>
/// <param name="Aviso">O que mais a pessoa precisa saber antes de confirmar (o ajuste à mão que sai, o pacote, a guia).</param>
/// <param name="Feito">Só depois do ato: a frase do que aconteceu, para a tela.</param>
public sealed record PreviaDaForma(string De, string Para, decimal? ValorDe, decimal? ValorPara, decimal Pago, decimal AReceber, decimal ADevolver, bool PedeValor,
    string? Aviso, string? Feito = null, IReadOnlyList<ItemNaTroca>? Itens = null);
