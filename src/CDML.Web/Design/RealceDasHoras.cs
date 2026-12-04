namespace CDML.Web.Design;

/// <summary>
/// v111: uma marca a mais nos horários livres da <c>EscolhaDeHorario</c>, dada por quem a envolve (em cascata), sem a tela do
/// meio passar nada. <paramref name="Realca"/> diz se o horário daquele dia leva a marca; <paramref name="Legenda"/> é o texto
/// ao lado da marca, embaixo dos horários, e o que o leitor de tela ouve no horário marcado. Só marca: não tira nem desliga
/// horário nenhum.
/// </summary>
public sealed record RealceDasHoras(Func<DateOnly, TimeOnly, bool> Realca, string Legenda);
