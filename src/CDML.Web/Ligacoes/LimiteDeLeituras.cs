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
/// <summary>
/// A chamada de tela foi pedida, mas o circuito fechou antes de ela rodar (a pessoa trocou de página inteira): ela NÃO roda, porque o
/// provedor do circuito já foi descartado (v98, CI da rodada: ObjectDisposedException em UsuarioDaPrevia, "Contas: leitura da lista
/// falhou"). É um cancelamento: a Leitura e o Blazor tratam como "saiu", sem falha e sem log de erro.
/// </summary>
public sealed class CircuitoFechadoException : OperationCanceledException
{
    public CircuitoFechadoException()
        : base("O circuito fechou antes de a chamada rodar.")
    {
    }

    public CircuitoFechadoException(string message)
        : base(message)
    {
    }

    public CircuitoFechadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class LimiteDeLeituras : IDisposable
{
    /// <summary>
    /// O teto por circuito. v96 pediu de 3 a 4; v97 decidiu 4 pela medição (3, 4, 5 e sem limite abriam as telas no mesmo tempo, ±20 ms).
    /// v98 (Chefe, 30/11/2026, por ordem do dono): "menos de 4 por circuito", a moldura e a tela juntas. Com a moldura numa vaga só
    /// (<see cref="Moldura.LeituraDaMoldura"/>), 3 vagas bastam: a tela fica com 2 enquanto a moldura lê, e com 3 depois.
    /// </summary>
    public const int PorCircuito = 3;

    private readonly SemaphoreSlim _vagas = new(PorCircuito, PorCircuito);

    /// <summary>Cancela quem espera vaga quando o circuito fecha (o Dispose do SemaphoreSlim não solta os WaitAsync).</summary>
    private readonly CancellationTokenSource _fechou = new();

    private int _naFila;

    /// <summary>Quantas chamadas esperam a vaga agora (diagnóstico e teste).</summary>
    public int NaFila => Volatile.Read(ref _naFila);

    /// <summary>Avisa quando a fila muda, com o tamanho novo: o teste espera por sinal, nunca por tempo (lição 34).</summary>
    public event Action<int>? FilaMudou;

    /// <summary>Quantas vagas estão em uso agora (diagnóstico e teste).</summary>
    public int EmUso => PorCircuito - _vagas.CurrentCount;

    /// <summary>Avisa quando uma vaga é pega ou devolvida: o teste espera o circuito sossegar por sinal (lição 34).</summary>
    public event Action? VagasMudaram;

    /// <summary>
    /// Pega uma vaga; sem vaga livre, entra na fila e espera, fora do contexto de quem chamou (lição 34). Devolve FALSO quando o
    /// circuito fechou: a chamada segue sem vaga (e não devolve nenhuma), termina como terminaria sem o limite e NÃO lança nada.
    /// v98: o 8a7f0d9c cancelava a espera, e o OperationCanceledException subia pela tela que estava saindo (as telas deixam passar o
    /// cancelamento): "Unhandled exception in circuit" no CI da rodada/v98, no robô que troca de página inteira várias vezes.
    /// </summary>
    public async Task<bool> EntrarAsync()
    {
        // Circuito fechado: nem pega vaga livre (nada novo vai ao banco de um circuito morto).
        if (Volatile.Read(ref _fechado) == 1) return false;
        if (_vagas.Wait(0))
        {
            VagasMudaram?.Invoke();
            return true;
        }

        FilaMudou?.Invoke(Interlocked.Increment(ref _naFila));
        try
        {
            await _vagas.WaitAsync(_fechou.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;   // o circuito fechou com a chamada na fila: segue sem vaga, sem erro
        }
        finally
        {
            FilaMudou?.Invoke(Interlocked.Decrement(ref _naFila));
        }

        VagasMudaram?.Invoke();
        return true;
    }

    /// <summary>Devolve a vaga. Se o circuito já fechou (a pessoa saiu da tela no meio da leitura), não há a quem devolver.</summary>
    public void Sair()
    {
        try { _vagas.Release(); }
        catch (ObjectDisposedException) { return; }
        VagasMudaram?.Invoke();
    }

    /// <summary>
    /// O circuito fechou: quem espera vaga é cancelado e fecha o próprio escopo. O SemaphoreSlim NÃO é descartado: o Dispose dele
    /// esvazia a fila de espera antes de o cancelamento chegar, e a espera ficava presa para sempre (prova em LimiteSemEsperaPresaTests).
    /// Sem AvailableWaitHandle ele não segura recurso do sistema.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _fechado, 1) == 1) return;
        // O CTS não é descartado: quem chega depois do fechamento não lê um Token descartado (nota da Qualidade sobre o 8a7f0d9c).
        _fechou.Cancel();
    }

    private int _fechado;
}
