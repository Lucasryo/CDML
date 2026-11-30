using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Recepcao;

/// <summary>Configuração da tarefa: seção "PedidosDoPortal" (IntervaloEmMinutos, TarefaLigada).</summary>
public sealed record OpcoesDaTarefaDosPedidosDoPortal(int IntervaloEmMinutos = 5, bool TarefaLigada = true);

/// <summary>
/// A expiração dos pedidos do portal em segundo plano (dono, 22/11/2026), no mesmo padrão das outras tarefas: a cada intervalo,
/// abre um escopo e expira os pedidos e propostas fora do prazo (o horário volta a ficar livre, a trilha registra, o paciente vê
/// "Expirou"). A tela já mostra "Expirou" pelo prazo mesmo antes da tarefa; ela só grava. Uma rodada que falha não derruba nada.
/// Custo: uma consulta indexada a cada 5 minutos.
/// </summary>
public sealed partial class TarefaDosPedidosDoPortal(IServiceScopeFactory escopos, OpcoesDaTarefaDosPedidosDoPortal opcoes, ILogger<TarefaDosPedidosDoPortal> registro)
    : BackgroundService
{
    private readonly ILogger _registro = registro;

    public async Task RodarUmaVezAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var n = await escopo.ServiceProvider.GetRequiredService<IServicoDosPedidosDoPortal>().ExpirarVencidosAsync(ct);
            if (n > 0) Expirou(n);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Uma rodada que falha não pode derrubar o sistema; a próxima tenta de novo.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Falhou(ex);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opcoes.TarefaLigada) return;
        using var relogio = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, opcoes.IntervaloEmMinutos)));
        do
        {
            if (!PausaDasTarefas.Pausadas)
            {
                await RodarUmaVezAsync(stoppingToken);
            }
        }
        while (await relogio.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(EventId = 8301, Level = LogLevel.Information, Message = "Pedidos do portal: {Quantos} expirado(s); os horários voltaram a ficar livres.")]
    private partial void Expirou(int quantos);

    [LoggerMessage(EventId = 8302, Level = LogLevel.Error, Message = "Pedidos do portal: a rodada de expiração falhou e será tentada de novo no próximo intervalo.")]
    private partial void Falhou(Exception ex);
}

/// <summary>Registro da tarefa dos pedidos do portal. O Program.cs chama depois de <c>AddRecepcao</c>.</summary>
public static class RegistroDosPedidosDoPortalNaInfraestrutura
{
    public static IServiceCollection AddPedidosDoPortalNaInfraestrutura(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var secao = configuracao.GetSection("PedidosDoPortal");
        servicos.AddSingleton(new OpcoesDaTarefaDosPedidosDoPortal(
            int.TryParse(secao["IntervaloEmMinutos"], out var minutos) ? minutos : 5,
            !bool.TryParse(secao["TarefaLigada"], out var ligada) || ligada));
        servicos.AddHostedService<TarefaDosPedidosDoPortal>();
        return servicos;
    }
}
