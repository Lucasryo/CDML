namespace CDML.Web.Design;

/// <summary>Os três estados de toda leitura, mais o "pronto". Carregando, vazio e falha têm caras diferentes (regra UX 4).</summary>
public enum EstadoDaLeitura
{
    Carregando,
    Vazio,
    Falha,
    Pronto
}

/// <summary>
/// A leitura de uma tela: guarda o estado, o dado e a hora da falha, e descarta a resposta de uma leitura
/// mais velha (contador de geração), para a troca rápida de filtro não mostrar o resultado errado.
/// </summary>
public sealed class Leitura<T>
{
    private int _geracao;

    public EstadoDaLeitura Estado { get; private set; } = EstadoDaLeitura.Carregando;

    public T? Dado { get; private set; }

    public DateTimeOffset? FalhouEm { get; private set; }

    /// <param name="ler">A leitura no serviço de aplicação.</param>
    /// <param name="vazio">Quando o dado lido é "não há nada" (nulo = nunca vazio).</param>
    /// <param name="agora">Relógio, para o horário que a falha mostra ao suporte.</param>
    /// <param name="aoFalhar">Onde a exceção é registrada (log); a tela mostra só a frase.</param>
    public async Task CarregarAsync(Func<CancellationToken, Task<T>> ler, Func<T, bool>? vazio, Func<DateTimeOffset> agora, Action<Exception>? aoFalhar = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ler);
        ArgumentNullException.ThrowIfNull(agora);
        var minha = Interlocked.Increment(ref _geracao);
        Estado = EstadoDaLeitura.Carregando;
        try
        {
            var dado = await ler(ct);
            if (minha != _geracao) return;
            Dado = dado;
            Estado = vazio is not null && vazio(dado) ? EstadoDaLeitura.Vazio : EstadoDaLeitura.Pronto;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Ligacoes.CircuitoFechadoException)
        {
            // v98: a pessoa trocou de página inteira antes de a leitura rodar: saiu, não falhou (sem aoFalhar e sem log).
        }
#pragma warning disable CA1031 // A tela mostra a falha; ela nunca derruba a conexão.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            aoFalhar?.Invoke(ex);
            if (minha != _geracao) return;
            FalhouEm = agora();
            Estado = EstadoDaLeitura.Falha;
        }
    }
}
