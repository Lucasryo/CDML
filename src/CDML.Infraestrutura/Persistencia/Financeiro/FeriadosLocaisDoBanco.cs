using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>
/// Os feriados locais cadastrados, em memória (a tabela é pequena). O calendário pergunta ano a ano,
/// de forma síncrona e muitas vezes; por isso <see cref="DoAno"/> só lê a memória.
/// <list type="bullet">
/// <item>Na partida, <see cref="CargaDosFeriadosLocais"/> carrega de forma assíncrona.</item>
/// <item>Se alguém perguntar antes da carga (ou se ela falhou), a primeira pergunta lê com uma consulta
/// SÍNCRONA de verdade do EF (sem esperar tarefa: não trava em SynchronizationContext de uma thread só,
/// como o renderizador do Blazor).</item>
/// <item>Depois de incluir ou remover, o cadastro chama <see cref="RecarregarAsync"/>, que relê de forma
/// assíncrona e troca o conteúdo de uma vez.</item>
/// </list>
/// </summary>
public sealed class FeriadosLocaisDoBanco(IServiceScopeFactory escopos) : IFeriadosLocaisCadastrados
{
    private readonly object _trava = new();
    private volatile Dictionary<int, IReadOnlyList<Feriado>>? _porAno;

    public IReadOnlyList<Feriado> DoAno(int ano)
    {
        var mapa = _porAno;
        if (mapa is null)
        {
            lock (_trava)
            {
                mapa = _porAno ??= CarregarSincrono();
            }
        }

        return mapa.TryGetValue(ano, out var lista) ? lista : [];
    }

    public async Task RecarregarAsync(CancellationToken ct = default)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var todos = await dados.ListarAsync(dados.Ler<FeriadoLocal>().OrderBy(f => f.Data).Select(f => new FeriadoLido(f.Data, f.Nome)), ct).ConfigureAwait(false);
        _porAno = Agrupar(todos);
    }

    private Dictionary<int, IReadOnlyList<Feriado>> CarregarSincrono()
    {
        using var escopo = escopos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var todos = banco.Set<FeriadoLocal>().AsNoTracking().OrderBy(f => f.Data).Select(f => new FeriadoLido(f.Data, f.Nome)).ToList();
        return Agrupar(todos);
    }

    private static Dictionary<int, IReadOnlyList<Feriado>> Agrupar(IEnumerable<FeriadoLido> todos) =>
        todos.GroupBy(f => f.Data.Year).ToDictionary(g => g.Key, g => (IReadOnlyList<Feriado>)g.Select(f => new Feriado(f.Data, f.Nome, false)).ToList());

    private sealed record FeriadoLido(DateOnly Data, string Nome);
}

/// <summary>
/// Carrega os feriados locais na partida, de forma assíncrona. Falha (banco fora do ar na subida)
/// fica no registro e não impede o sistema de subir: a primeira pergunta do calendário lê de novo.
/// </summary>
public sealed partial class CargaDosFeriadosLocais(IFeriadosLocaisCadastrados feriados, ILogger<CargaDosFeriadosLocais> registro) : IHostedService
{
    private readonly ILogger _registro = registro;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await feriados.RecarregarAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Sem feriados na memória o sistema ainda funciona: a primeira leitura tenta de novo.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            NaoCarregou(ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(EventId = 6201, Level = LogLevel.Warning, Message = "Feriados locais: não carreguei na partida; a primeira consulta do calendário lê de novo.")]
    private partial void NaoCarregou(Exception ex);
}
