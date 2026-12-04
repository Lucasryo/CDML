using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Implantacao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Cobranca;

/// <summary>Configuração da tarefa: seção "Cobranca" (ex.: variável de ambiente Cobranca__IntervaloEmMinutos).</summary>
/// <param name="IntervaloEmMinutos">De quanto em quanto tempo a régua roda. Padrão 10; mínimo 1.</param>
/// <param name="TarefaLigada">Falso desliga a tarefa nesta máquina (ex.: na reserva, enquanto não assume).</param>
public sealed record OpcoesDaReguaDeCobranca(int IntervaloEmMinutos = 10, bool TarefaLigada = true);

/// <summary>
/// A régua em segundo plano: a cada intervalo, abre um escopo e roda uma rodada do
/// <see cref="ExecutorDaRegua"/>. Falha numa rodada fica no registro e não derruba o sistema; a
/// próxima rodada tenta de novo, sem repetir o que já saiu (idempotência no banco).
/// </summary>
public sealed partial class TarefaDaReguaDeCobranca(
    IServiceScopeFactory escopos,
    OpcoesDaReguaDeCobranca opcoes,
    ILogger<TarefaDaReguaDeCobranca> registro) : BackgroundService
{
    private readonly ILogger _registro = registro;

    public async Task RodarUmaVezAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            // v111: régua desligada em Configuração › Recursos não manda nada (vale na próxima rodada, sem reiniciar).
            if (!await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoNoAmbienteAsync(escopo.ServiceProvider, CDML.Dominio.Recursos.CatalogoDeRecursos.ReguaDeCobranca, ct)) return;
            var executor = escopo.ServiceProvider.GetRequiredService<ExecutorDaRegua>();
            var resumo = await executor.ExecutarCicloAsync(ct);
            if (resumo.EnviosCriados + resumo.EmailsEntregues + resumo.EmailsSemConfirmacao + resumo.EmailsRecusados
                + resumo.EmailsNaoConfigurados + resumo.EmailsSoEmArquivo + resumo.Cancelados + resumo.Interrompidos > 0)
            {
                Rodou(resumo.EnviosCriados, resumo.EmailsEntregues, resumo.EmailsSoEmArquivo, resumo.EmailsNaoConfigurados, resumo.EmailsRecusados,
                    resumo.EmailsSemConfirmacao, resumo.Cancelados, resumo.Interrompidos);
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
        if (!opcoes.TarefaLigada)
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

    [LoggerMessage(EventId = 8101, Level = LogLevel.Information,
        Message = "Régua de cobrança: {Criados} envio(s) criado(s); e-mails: {Entregues} entregue(s), {SoEmArquivo} só gravado(s) em arquivo (homologação), {NaoConfigurados} sem e-mail configurado, {Recusados} recusado(s), {SemConfirmacao} sem confirmação; {Cancelados} cancelado(s); {Interrompidos} interrompido(s).")]
    private partial void Rodou(int criados, int entregues, int soEmArquivo, int naoConfigurados, int recusados, int semConfirmacao, int cancelados, int interrompidos);

    [LoggerMessage(EventId = 8102, Level = LogLevel.Error, Message = "Régua de cobrança: a rodada falhou e será tentada de novo no próximo intervalo.")]
    private partial void Falhou(Exception ex);

    [LoggerMessage(EventId = 8103, Level = LogLevel.Information, Message = "Régua de cobrança: tarefa desligada nesta máquina (Cobranca:TarefaLigada = false).")]
    private partial void Desligada();
}
