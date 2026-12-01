using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Ligacoes;

/// <summary>
/// v98-2, item 4: a tela aberta (a Recepção do dia, o Meu dia do médico) ouve <see cref="AvisosDaAgenda"/> e relê SÓ quando o dia
/// dela mudou, no próprio circuito (InvokeAsync) e pelos contratos de sempre (um escopo por chamada, na vaga do circuito). Nada de
/// reler o banco em laço. Várias mudanças juntas viram uma releitura; a que chega no meio de uma releitura pede uma a mais, nunca
/// duas leituras juntas. Ao fechar a tela, para de ouvir.
/// </summary>
public sealed class OuvinteDaAgenda : IDisposable
{
    private readonly AvisosDaAgenda _avisos;
    private readonly Func<IReadOnlyCollection<MudancaNaAgenda>, bool> _interessa;
    private readonly Func<Func<Task>, Task> _noCircuito;
    private readonly Func<Task> _reler;
    private int _lendo;
    private volatile bool _deNovo;

    /// <param name="interessa">A mudança é do dia (e do profissional) que a tela mostra.</param>
    /// <param name="noCircuito">O InvokeAsync do componente: a releitura roda na thread do circuito.</param>
    /// <param name="reler">A releitura da tela (a mesma do "Tentar de novo").</param>
    public OuvinteDaAgenda(AvisosDaAgenda avisos, Func<IReadOnlyCollection<MudancaNaAgenda>, bool> interessa, Func<Func<Task>, Task> noCircuito, Func<Task> reler)
    {
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        _interessa = interessa ?? throw new ArgumentNullException(nameof(interessa));
        _noCircuito = noCircuito ?? throw new ArgumentNullException(nameof(noCircuito));
        _reler = reler ?? throw new ArgumentNullException(nameof(reler));
        _avisos.Mudou += AoMudar;
    }

    /// <summary>A última releitura pedida por um aviso (para quem espera por sinal, como os testes).</summary>
    public Task Ultima { get; private set; } = Task.CompletedTask;

    private void AoMudar(IReadOnlyCollection<MudancaNaAgenda> mudancas)
    {
        if (!_interessa(mudancas)) return;
        if (Interlocked.Exchange(ref _lendo, 1) == 1)
        {
            _deNovo = true;   // já está relendo: mais uma volta no fim, não outra leitura junto
            return;
        }

        Ultima = RelerAsync();
    }

    private async Task RelerAsync()
    {
        try
        {
            do
            {
                _deNovo = false;
                await _noCircuito(_reler).ConfigureAwait(false);
            }
            while (_deNovo);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or OperationCanceledException)
        {
            // O circuito fechou (a pessoa saiu da tela): não há o que reler.
        }
        finally
        {
            Volatile.Write(ref _lendo, 0);
        }
    }

    public void Dispose() => _avisos.Mudou -= AoMudar;
}
