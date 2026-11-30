namespace CDML.Web.Ligacoes;

/// <summary>
/// Quantas chamadas ao banco uma conexão de tela (o circuito do Blazor) faz AO MESMO TEMPO. Cada chamada a um contrato de tela abre o
/// próprio escopo, com o próprio BancoCdml (<see cref="PorOperacao"/>); sem teto, uma tela com Task.WhenAll, a moldura (menu, avisos,
/// chat) e os componentes filhos abriam juntos dezenas de conexões, e o banco da produção ficou sem conexão livre em horário de uso
/// (v96: 28 conexões no mesmo segundo ao abrir uma tela). Com o teto, as leituras de sobra esperam a vez (milissegundos), sem conexão
/// aberta. Um lugar só: as telas continuam com o Task.WhenAll delas e nenhuma inventa o próprio limitador.
/// </summary>
/// <remarks>
/// Uma instância por circuito (escopo). A chamada que roda dentro de uma operação e chama outro contrato de tela recebe o limite do
/// escopo DAQUELA operação, não o do circuito: nunca espera a vaga que ela mesma segura.
/// </remarks>
public sealed class LimiteDeLeituras : IDisposable
{
    /// <summary>
    /// O teto por circuito. v96 pediu de 3 a 4; v97 (Chefe, 30/11/2026) decidiu 4: medido na prévia, 3, 4, 5 e sem limite abrem a
    /// Recepção do dia, a Ficha, o Meu dia e os Relatórios no mesmo tempo (±20 ms); 4 dá folga para as leituras mais lentas da
    /// produção. O Servidor mede o pico na produção e o número volta a ser olhado se precisar.
    /// </summary>
    public const int PorCircuito = 4;

    private readonly SemaphoreSlim _vagas = new(PorCircuito, PorCircuito);

    private int _naFila;

    /// <summary>Quantas chamadas esperam a vaga agora (diagnóstico e teste).</summary>
    public int NaFila => Volatile.Read(ref _naFila);

    /// <summary>Avisa quando a fila muda, com o tamanho novo: o teste espera por sinal, nunca por tempo (lição 34).</summary>
    public event Action<int>? FilaMudou;

    /// <summary>Pega uma vaga; sem vaga livre, entra na fila e espera, fora do contexto de quem chamou (lição 34).</summary>
    public async Task EntrarAsync()
    {
        if (_vagas.Wait(0)) return;
        FilaMudou?.Invoke(Interlocked.Increment(ref _naFila));
        try
        {
            await _vagas.WaitAsync().ConfigureAwait(false);
        }
        finally
        {
            FilaMudou?.Invoke(Interlocked.Decrement(ref _naFila));
        }
    }

    /// <summary>Devolve a vaga. Se o circuito já fechou (a pessoa saiu da tela no meio da leitura), não há a quem devolver.</summary>
    public void Sair()
    {
        try { _vagas.Release(); }
        catch (ObjectDisposedException) { }
    }

    public void Dispose() => _vagas.Dispose();
}
