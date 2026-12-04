using System.Runtime.CompilerServices;
using CDML.Aplicacao.Situacao;

namespace CDML.Web.Situacao;

/// <summary>
/// v113 (caixa de erros): os erros vistos e ainda não gravados, somados por assinatura na memória. O gravador de fundo
/// (<see cref="GravadorDeErros"/>) esvazia de tempos em tempos: uma rajada do mesmo erro vira UMA linha com a contagem, não mil
/// gravações. Tem teto: com mais assinaturas diferentes do que cabe, as novas são descartadas (e contadas), para o erro em laço
/// nunca encher a memória.
/// </summary>
public sealed class ErrosPorGravar
{
    public const int AssinaturasNoMaximo = 200;

    private readonly object _trava = new();
    private readonly Dictionary<string, ErroVisto> _vistos = new(StringComparer.Ordinal);
    private readonly ConditionalWeakTable<Exception, object> _jaContadas = new();

    /// <summary>Quantos erros ficaram de fora por falta de espaço desde que o servidor subiu.</summary>
    public long Descartados { get; private set; }

    /// <summary>Soma o erro. A mesma exceção registrada duas vezes no log (pela tela e pelo servidor) conta uma vez só.</summary>
    public bool Somar(Exception erro, string tela, string versao, DateTimeOffset quando)
    {
        lock (_trava)
        {
            if (_jaContadas.TryGetValue(erro, out _)) return false;
            _jaContadas.Add(erro, this);
            SomarVisto(AssinaturaDoErro.De(erro, tela, versao, quando));
            return true;
        }
    }

    /// <summary>Soma um erro já reduzido ao que é do programa.</summary>
    public void SomarVisto(ErroVisto visto)
    {
        ArgumentNullException.ThrowIfNull(visto);
        lock (_trava)
        {
            if (_vistos.TryGetValue(visto.Assinatura, out var antes))
            {
                _vistos[visto.Assinatura] = antes with { Vezes = antes.Vezes + visto.Vezes, UltimaVez = visto.UltimaVez, Tela = visto.Tela, Versao = visto.Versao };
            }
            else if (_vistos.Count < AssinaturasNoMaximo)
            {
                _vistos[visto.Assinatura] = visto;
            }
            else
            {
                Descartados += visto.Vezes;
            }
        }
    }

    /// <summary>Tira tudo o que há para gravar.</summary>
    public IReadOnlyList<ErroVisto> Esvaziar()
    {
        lock (_trava)
        {
            var lote = _vistos.Values.ToList();
            _vistos.Clear();
            return lote;
        }
    }

    /// <summary>A gravação falhou: devolve o lote, somando com o que chegou depois (respeitando o teto).</summary>
    public void Devolver(IReadOnlyList<ErroVisto> lote)
    {
        lock (_trava)
        {
            foreach (var v in lote)
            {
                if (_vistos.TryGetValue(v.Assinatura, out var novo))
                {
                    _vistos[v.Assinatura] = novo with { Vezes = novo.Vezes + v.Vezes, PrimeiraVez = v.PrimeiraVez };
                }
                else if (_vistos.Count < AssinaturasNoMaximo)
                {
                    _vistos[v.Assinatura] = v;
                }
                else
                {
                    Descartados += v.Vezes;
                }
            }
        }
    }
}

/// <summary>
/// v113: ouve o registro (log) do servidor. Toda entrada de erro que traz uma exceção é um erro não tratado: o que estourou num
/// pedido HTTP, numa sessão do Blazor, numa parte da tela (ParteSegura) ou num serviço de fundo. Daqui só sai o tipo, a pilha e
/// a tela pelo molde do endereço; a frase do log e a mensagem da exceção NÃO são lidas. O que acontece enquanto a própria caixa
/// grava não entra (senão o banco fora do ar viraria um laço).
/// </summary>
public sealed class CapturaDeErros(ErrosPorGravar porGravar, TimeProvider relogio, IHttpContextAccessor pedido) : ILoggerProvider
{
    /// <summary>Ligado enquanto o gravador da caixa trabalha: os erros dele mesmo ficam de fora.</summary>
    public static readonly AsyncLocal<bool> Gravando = new();

    public ILogger CreateLogger(string categoryName) => new Ouvinte(this);

    public void Dispose()
    {
    }

    private void Ver(Exception erro)
    {
        if (Gravando.Value || erro is OperationCanceledException) return;
        var tela = Medidores.TelaAgora.Value ?? Medidores.TelaDe(pedido.HttpContext?.Request.Path.Value);
        if (porGravar.Somar(erro, tela, SituacaoDoSistema.Versao, relogio.GetUtcNow()))
        {
            Medidores.Erros.Add(1, new KeyValuePair<string, object?>("tela", tela));
        }
    }

    private sealed class Ouvinte(CapturaDeErros captura) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error && exception is not null) captura.Ver(exception);
        }
    }
}

/// <summary>
/// v113: de 20 em 20 segundos, grava na caixa os erros vistos (um por assinatura, com a contagem). Se a gravação falhar (banco fora
/// do ar), devolve o lote e tenta na próxima volta; ao parar o servidor, grava o que ficou.
/// </summary>
public sealed partial class GravadorDeErros(ErrosPorGravar porGravar, IServiceScopeFactory escopos, ILogger<GravadorDeErros> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var relogio = new PeriodicTimer(Intervalo);
        try
        {
            while (await relogio.WaitForNextTickAsync(stoppingToken)) await GravarAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // o servidor está parando
        }

        await GravarAsync(CancellationToken.None);
    }

    /// <summary>Grava agora o que há. Devolve quantas assinaturas gravou (0 se não havia nada ou se falhou).</summary>
    public async Task<int> GravarAsync(CancellationToken ct)
    {
        var lote = porGravar.Esvaziar();
        if (lote.Count == 0) return 0;
        CapturaDeErros.Gravando.Value = true;
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            await escopo.ServiceProvider.GetRequiredService<IServicoDaCaixaDeErros>().SomarAsync(lote, ct);
            return lote.Count;
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            porGravar.Devolver(lote);
            // Sem a exceção no registro, de propósito: ela voltaria para a própria caixa. Só o tipo.
            NaoGravou(log, lote.Count, erro.GetType().Name);
            return 0;
        }
        finally
        {
            CapturaDeErros.Gravando.Value = false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A caixa de erros não gravou {Quantos} erro(s) agora ({Tipo}); tenta de novo na próxima volta.")]
    private static partial void NaoGravou(ILogger log, int quantos, string tipo);
}
