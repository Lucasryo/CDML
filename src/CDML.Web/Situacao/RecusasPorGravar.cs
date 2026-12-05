using CDML.Aplicacao.Situacao;

namespace CDML.Web.Situacao;

/// <summary>
/// v114 (Bloco 3i, recusas visíveis): as recusas ouvidas e ainda não gravadas, somadas por dia e assinatura na memória, como a
/// caixa de erros (<see cref="ErrosPorGravar"/>): mil cliques na mesma recusa viram uma linha com a contagem. Tem teto; o que
/// passa dele é descartado e contado. A tela vem da ação do Blazor em curso (<see cref="Medidores.TelaAgora"/>), pelo molde.
/// </summary>
public sealed class RecusasPorGravar : IOuvidoDasRecusas
{
    public const int AssinaturasNoMaximo = 500;

    private readonly object _trava = new();
    private readonly Dictionary<(DateOnly, string), RecusaVista> _vistas = [];

    public long Descartadas { get; private set; }

    public DateTimeOffset? NaoGravaDesde { get; private set; }

    public long Esperando
    {
        get
        {
            lock (_trava) return _vistas.Values.Sum(v => v.Vezes);
        }
    }

    public void Ouvir(RecusaOuvida recusa) => Somar(RecusaVista.De(recusa, Medidores.TelaAgora.Value ?? "(fora de tela)"));

    public void Somar(RecusaVista v)
    {
        ArgumentNullException.ThrowIfNull(v);
        lock (_trava)
        {
            var chave = (v.Dia, v.Assinatura);
            if (_vistas.TryGetValue(chave, out var antes))
            {
                _vistas[chave] = antes with
                {
                    Vezes = antes.Vezes + v.Vezes,
                    PrimeiraVez = v.PrimeiraVez < antes.PrimeiraVez ? v.PrimeiraVez : antes.PrimeiraVez,
                    UltimaVez = v.UltimaVez > antes.UltimaVez ? v.UltimaVez : antes.UltimaVez,
                };
            }
            else if (_vistas.Count < AssinaturasNoMaximo)
            {
                _vistas[chave] = v;
            }
            else
            {
                Descartadas += v.Vezes;
            }
        }
    }

    public IReadOnlyList<RecusaVista> Esvaziar()
    {
        lock (_trava)
        {
            var lote = _vistas.Values.ToList();
            _vistas.Clear();
            return lote;
        }
    }

    /// <summary>A gravação falhou: devolve o lote (somando com o que chegou depois) e guarda desde quando não grava.</summary>
    public void Devolver(IReadOnlyList<RecusaVista> lote, DateTimeOffset quando)
    {
        ArgumentNullException.ThrowIfNull(lote);
        foreach (var v in lote) Somar(v);
        lock (_trava) NaoGravaDesde ??= quando;
    }

    public void GravacaoDeuCerto()
    {
        lock (_trava) NaoGravaDesde = null;
    }
}

/// <summary>v114: de 20 em 20 segundos grava as recusas somadas; ao parar o servidor, grava o que ficou. Liga o ouvido ao subir.</summary>
public sealed partial class GravadorDeRecusas(RecusasPorGravar porGravar, IServiceScopeFactory escopos, TimeProvider tempo, ILogger<GravadorDeRecusas> log)
    : BackgroundService
{
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        RecusasDoSistema.Ouvido = porGravar;
        return base.StartAsync(cancellationToken);
    }

    /// <summary>Qualidade (v114, N1): ao parar, desliga o ouvido se ainda é o deste servidor (outro host no mesmo processo não
    /// manda recusas para uma memória que ninguém grava mais).</summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (ReferenceEquals(RecusasDoSistema.Ouvido, porGravar)) RecusasDoSistema.Ouvido = null;
        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var relogio = new PeriodicTimer(GravadorDeErros.Intervalo);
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

    public async Task<int> GravarAsync(CancellationToken ct)
    {
        var lote = porGravar.Esvaziar();
        if (lote.Count == 0) return 0;
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            await escopo.ServiceProvider.GetRequiredService<IServicoDasRecusas>().SomarAsync(lote, ct);
            porGravar.GravacaoDeuCerto();
            return lote.Count;
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            porGravar.Devolver(lote, tempo.GetUtcNow());
            NaoGravou(log, lote.Count, erro.GetType().Name);
            return 0;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "As recusas não foram gravadas agora ({Quantas}, {Tipo}); tenta de novo na próxima volta.")]
    private static partial void NaoGravou(ILogger log, int quantas, string tipo);
}
