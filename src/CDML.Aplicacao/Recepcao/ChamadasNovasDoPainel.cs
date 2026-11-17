namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Quais chamadas o painel da TV ainda não anunciou. Uma regra só, testada: toda chamada nova (inclusive a segunda,
/// terceira… chamada da mesma pessoa, que é uma chamada nova) toca uma vez; nada toca duas vezes; várias chamadas entre
/// duas leituras tocam todas, da mais antiga para a mais nova (no máximo <see cref="MaximoPorLeitura"/>).
/// </summary>
public static class ChamadasNovasDoPainel
{
    public const int MaximoPorLeitura = 3;

    /// <param name="jaAnunciadas">Ids já anunciados (ou já vistos na primeira leitura, que não toca nada).</param>
    public static IReadOnlyList<ChamadaNoPainel> Novas(PainelDeChamada lido, IReadOnlySet<Guid> jaAnunciadas)
    {
        ArgumentNullException.ThrowIfNull(lido);
        ArgumentNullException.ThrowIfNull(jaAnunciadas);
        return lido.Chamadas
            .Where(c => !jaAnunciadas.Contains(c.ChamadaId))
            .OrderByDescending(c => c.Em)
            .Take(MaximoPorLeitura)
            .OrderBy(c => c.Em)
            .ToList();
    }
}
