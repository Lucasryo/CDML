using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Recepcao;

/// <summary>Configuração da tarefa: seção "WhatsApp" (WhatsApp__IntervaloEmMinutos, WhatsApp__TarefaLigada).</summary>
/// <param name="IntervaloEmMinutos">De quanto em quanto tempo a tarefa olha a agenda. Padrão 5; mínimo 1.</param>
/// <param name="TarefaLigada">Falso desliga a tarefa nesta máquina (na reserva, enquanto não assume). A chave única no banco
/// já impede mensagem em dobro com duas máquinas; isto só evita trabalho à toa.</param>
public sealed record OpcoesDaTarefaDoWhatsApp(int IntervaloEmMinutos = 5, bool TarefaLigada = true);

/// <summary>
/// A confirmação por WhatsApp em segundo plano: a cada intervalo, abre um escopo e roda o
/// <see cref="ExecutorDaConfirmacaoPorWhatsApp"/>. Com o WhatsApp desligado neste servidor, nem começa. Uma rodada que falha
/// fica no registro e não derruba o sistema; a próxima tenta de novo sem repetir o que já saiu (chave única no banco).
/// </summary>
public sealed partial class TarefaDaConfirmacaoPorWhatsApp(
    IServiceScopeFactory escopos,
    IEnvioDeWhatsApp envio,
    OpcoesDaTarefaDoWhatsApp opcoes,
    ILogger<TarefaDaConfirmacaoPorWhatsApp> registro) : BackgroundService
{
    private readonly ILogger _registro = registro;

    public async Task RodarUmaVezAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var resumo = await escopo.ServiceProvider.GetRequiredService<ExecutorDaConfirmacaoPorWhatsApp>().ExecutarAsync(ct);
            if (resumo.Enviadas + resumo.SoEmArquivo + resumo.Recusadas + resumo.SemConfirmacao + resumo.Interrompidas > 0)
            {
                Rodou(resumo.Enviadas, resumo.SoEmArquivo, resumo.Recusadas, resumo.SemConfirmacao, resumo.Interrompidas);
            }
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
        if (!opcoes.TarefaLigada || envio.Modo == ModoDoEnvioDeWhatsApp.Desligado)
        {
            Desligada();
            return;
        }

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

    [LoggerMessage(EventId = 8201, Level = LogLevel.Information,
        Message = "Confirmação por WhatsApp: {Enviadas} aceita(s) pela Meta, {SoEmArquivo} só em arquivo (homologação), {Recusadas} recusada(s), {SemConfirmacao} sem confirmação; {Interrompidas} interrompida(s) antes.")]
    private partial void Rodou(int enviadas, int soEmArquivo, int recusadas, int semConfirmacao, int interrompidas);

    [LoggerMessage(EventId = 8202, Level = LogLevel.Error, Message = "Confirmação por WhatsApp: a rodada falhou e será tentada de novo no próximo intervalo.")]
    private partial void Falhou(Exception ex);

    [LoggerMessage(EventId = 8203, Level = LogLevel.Information, Message = "Confirmação por WhatsApp: tarefa parada nesta máquina (WhatsApp desligado ou WhatsApp:TarefaLigada = false).")]
    private partial void Desligada();
}

/// <summary>Registro da tarefa do WhatsApp. O Program.cs chama depois de <c>AddIntegracoes</c> e <c>AddRecepcao</c>.</summary>
public static class RegistroDoWhatsAppNaInfraestrutura
{
    public static IServiceCollection AddWhatsAppNaInfraestrutura(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var secao = configuracao.GetSection("WhatsApp");
        servicos.AddSingleton(new OpcoesDaTarefaDoWhatsApp(
            int.TryParse(secao["IntervaloEmMinutos"], out var minutos) ? minutos : 5,
            !bool.TryParse(secao["TarefaLigada"], out var ligada) || ligada));
        servicos.AddHostedService<TarefaDaConfirmacaoPorWhatsApp>();
        return servicos;
    }
}
