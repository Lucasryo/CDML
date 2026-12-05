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

    /// <summary>Quantos erros estão na memória esperando a gravação.</summary>
    public long Esperando
    {
        get
        {
            lock (_trava) return _vistos.Values.Sum(v => v.Vezes);
        }
    }

    /// <summary>Desde quando a caixa não consegue gravar (tabela ausente, banco fora do ar); nulo quando a última gravação deu certo.</summary>
    public DateTimeOffset? NaoGravaDesde { get; private set; }

    /// <summary>A gravação falhou agora: guarda a hora da PRIMEIRA falha seguida (é o "desde" que a tela mostra).</summary>
    public void GravacaoFalhou(DateTimeOffset quando)
    {
        lock (_trava) NaoGravaDesde ??= quando;
    }

    public void GravacaoDeuCerto()
    {
        lock (_trava) NaoGravaDesde = null;
    }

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

    /// <summary>
    /// O registro do EF fica de fora: ele registra em erro o comando e o salvar que falharam mesmo quando o código trata a falha
    /// (registro repetido que vira frase para a pessoa). O erro que ninguém tratou chega de novo por quem o deixou passar.
    /// </summary>
    public ILogger CreateLogger(string categoryName) =>
        categoryName.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance : new Ouvinte(this);

    public void Dispose()
    {
    }

    private void Ver(Exception erro)
    {
        if (Gravando.Value || erro is OperationCanceledException) return;
        try
        {
            var tela = Medidores.TelaAgora.Value ?? TelaDoPedido();
            if (porGravar.Somar(erro, tela, SituacaoDoSistema.Versao, relogio.GetUtcNow()))
            {
                Medidores.Erros.Add(1, new KeyValuePair<string, object?>("tela", tela));
            }
        }
#pragma warning disable CA1031 // Registrar nunca pode derrubar a ação que registrou: o que estourar aqui fica aqui.
        catch (Exception)
#pragma warning restore CA1031
        {
            // de propósito: sem registro (voltaria para cá) e sem subir
        }
    }

    /// <summary>
    /// Fora de uma ação do Blazor: a tela é a ROTA casada do pedido HTTP (o molde, "/pacientes/{id}"), nunca o endereço digitado
    /// (um endereço errado como "/pacientes/joao" não tem rota e vira "(sem rota)"). Sem pedido (serviço de fundo): "(fora de tela)".
    /// </summary>
    private string TelaDoPedido()
    {
        if (pedido.HttpContext is not { } http) return "(fora de tela)";
        if (http.GetEndpoint() is not RouteEndpoint rota || rota.RoutePattern.RawText is not { } molde) return "(sem rota)";
        // A conexão do Blazor fora de uma ação (sem tela conhecida) casaria com "/_blazor" e viraria "/{id}", que não diz nada.
        return molde.TrimStart('/').StartsWith("_blazor", StringComparison.Ordinal) ? "(fora de tela)" : Medidores.TelaDe(molde);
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
public sealed partial class GravadorDeErros(ErrosPorGravar porGravar, IServiceScopeFactory escopos, TimeProvider tempo, ILogger<GravadorDeErros> log) : BackgroundService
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
            porGravar.GravacaoDeuCerto();
            return lote.Count;
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            porGravar.Devolver(lote);
            porGravar.GravacaoFalhou(tempo.GetUtcNow());   // a tela da caixa mostra "não está gravando desde…", nunca uma caixa vazia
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
