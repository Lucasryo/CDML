using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Ligacoes;

/// <summary>
/// v98-2, item 4: a tela aberta (a Recepção do dia, o Meu dia do médico) ouve <see cref="AvisosDaAgenda"/> e relê SÓ quando o dia
/// (e o profissional) dela mudou, no próprio circuito (InvokeAsync) e pelos contratos de sempre (um escopo por chamada). Nada de
/// reler o banco em laço. Revisão da Qualidade do 4f51ddab:
/// - uma rajada de avisos vira UMA releitura, depois de um respiro (~500 ms); o que chega no meio de uma releitura pede uma a mais,
///   nunca duas leituras juntas;
/// - com a tela gravando (<c>ocupada</c>), o aviso não se perde: fica pendente e a tela chama <see cref="Retomar"/> no fim;
/// - ao RECONECTAR o circuito, relê (avisos podem ter se perdido no meio);
/// - um laço de segurança: se passar <c>seguranca</c> (5 min) sem nenhum aviso, relê uma vez. Com avisos chegando, ele não relê.
/// Ao fechar a tela, para de ouvir e o laço para.
/// </summary>
public sealed class OuvinteDaAgenda : IDisposable
{
    public static readonly TimeSpan RespiroPadrao = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan SegurancaPadrao = TimeSpan.FromMinutes(5);

    private readonly AvisosDaAgenda _avisos;
    private readonly Func<IReadOnlyCollection<MudancaNaAgenda>, bool> _interessa;
    private readonly Func<Func<Task>, Task> _noCircuito;
    private readonly Func<Task> _reler;
    private readonly Func<bool> _ocupada;
    private readonly TimeSpan _respiro;
    private readonly ConexaoDoCircuito? _conexao;
    private readonly CancellationTokenSource _fim = new();
    private int _lendo;
    private volatile bool _deNovo;
    private volatile bool _pendente;
    private long _ultimoAviso = Environment.TickCount64;

    /// <param name="interessa">A mudança é do dia (e do profissional) que a tela mostra.</param>
    /// <param name="noCircuito">O InvokeAsync do componente: a releitura roda na thread do circuito.</param>
    /// <param name="reler">A releitura da tela (a mesma do "Tentar de novo").</param>
    /// <param name="ocupada">A tela está gravando: a releitura espera o <see cref="Retomar"/>.</param>
    /// <param name="respiro">Quanto esperar a rajada acabar antes de reler (nulo: <see cref="RespiroPadrao"/>).</param>
    /// <param name="conexao">O circuito da tela: ao reconectar, relê.</param>
    /// <param name="seguranca">Sem nenhum aviso por esse tempo, relê uma vez (nulo: sem laço).</param>
    public OuvinteDaAgenda(AvisosDaAgenda avisos, Func<IReadOnlyCollection<MudancaNaAgenda>, bool> interessa, Func<Func<Task>, Task> noCircuito, Func<Task> reler,
        Func<bool>? ocupada = null, TimeSpan? respiro = null, ConexaoDoCircuito? conexao = null, TimeSpan? seguranca = null)
    {
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        _interessa = interessa ?? throw new ArgumentNullException(nameof(interessa));
        _noCircuito = noCircuito ?? throw new ArgumentNullException(nameof(noCircuito));
        _reler = reler ?? throw new ArgumentNullException(nameof(reler));
        _ocupada = ocupada ?? (() => false);
        _respiro = respiro ?? RespiroPadrao;
        _conexao = conexao;
        _avisos.Mudou += AoMudar;
        if (_conexao is not null) _conexao.Reconectou += Pedir;
        if (seguranca is { } s && s > TimeSpan.Zero) _ = LacoDeSegurancaAsync(s, _fim.Token);
    }

    /// <summary>A última releitura pedida (para quem espera por sinal, como os testes).</summary>
    public Task Ultima { get; private set; } = Task.CompletedTask;

    /// <summary>A tela terminou de gravar: o aviso que chegou no meio relê agora.</summary>
    public void Retomar()
    {
        if (!_pendente) return;
        _pendente = false;
        Pedir();
    }

    private void AoMudar(IReadOnlyCollection<MudancaNaAgenda> mudancas)
    {
        if (!_interessa(mudancas)) return;
        Interlocked.Exchange(ref _ultimoAviso, Environment.TickCount64);
        Pedir();
    }

    private void Pedir()
    {
        if (Interlocked.Exchange(ref _lendo, 1) == 1)
        {
            _deNovo = true;   // já está relendo (ou no respiro): mais uma volta no fim, não outra leitura junto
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
                if (_respiro > TimeSpan.Zero) await Task.Delay(_respiro, _fim.Token).ConfigureAwait(false);
                _deNovo = false;   // o que chegou no respiro já entra nesta releitura
                if (_ocupada())
                {
                    _pendente = true;   // a tela está gravando: relê no Retomar, sem perder o aviso
                    return;
                }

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

    private async Task LacoDeSegurancaAsync(TimeSpan seguranca, CancellationToken ct)
    {
        try
        {
            using var relogio = new PeriodicTimer(seguranca);
            while (await relogio.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (Environment.TickCount64 - Interlocked.Read(ref _ultimoAviso) < seguranca.TotalMilliseconds) continue;
                Interlocked.Exchange(ref _ultimoAviso, Environment.TickCount64);
                Pedir();
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        _avisos.Mudou -= AoMudar;
        if (_conexao is not null) _conexao.Reconectou -= Pedir;
        _fim.Cancel();
        _fim.Dispose();
    }
}
