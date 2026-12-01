namespace CDML.Testes.Telas.Apoio;

/// <summary>
/// Testes que medem concorrência (vagas do circuito, conexões juntas, filas de cliques) rodam sozinhos, depois dos outros: com
/// 1.100 testes de tela em paralelo em 2 núcleos, o pool de threads fica sem folga e a fila de 20 cliques não se forma no prazo
/// (v98, rodada local de 30/11/2026). Medida de concorrência só vale com a máquina livre.
/// </summary>
[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class SemParalelo
{
    public const string Nome = "Concorrência, sem paralelo";
}
