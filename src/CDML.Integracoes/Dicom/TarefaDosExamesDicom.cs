using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Hosting;

namespace CDML.Integracoes.Dicom;

/// <summary>
/// O segundo plano dos exames DICOM (v84): processa a fila, um exame por vez, e a cada 10 minutos apaga as importações esquecidas (mais
/// de 2 h) e as pastas órfãs. Na partida, limpa o que sobrou de antes de reiniciar.
/// </summary>
public sealed class TarefaDosExamesDicom(FilaDeExamesDicom fila, IProcessadorDeExameDicom processador, IRelogio relogio) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        fila.Varrer(relogio.Agora);
        var varredura = VarrerAsync(stoppingToken);
        try
        {
            await fila.ExecutarAsync(processador, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        await varredura.ConfigureAwait(false);
    }

    private async Task VarrerAsync(CancellationToken ct)
    {
        using var relogioDaVarredura = new PeriodicTimer(TimeSpan.FromMinutes(10));
        try
        {
            while (await relogioDaVarredura.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                fila.Varrer(relogio.Agora);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }
}
