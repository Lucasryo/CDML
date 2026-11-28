using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;

namespace CDML.Web.Implantacao;

/// <summary>
/// Na partida (v89): liga o "Quem atende" que a clínica escreveu à mão aos profissionais cadastrados (LigacaoAutomaticaDasEspecialidades).
/// Uma vez por especialidade, com trilha; o que não bate fica "a ligar" para o Termine a configuração. Falha vira aviso no registro e
/// não impede a partida (a próxima partida tenta de novo).
/// </summary>
public sealed partial class LigacaoDasEspecialidadesNaPartida(IServiceScopeFactory escopos, ILogger<LigacaoDasEspecialidadesNaPartida> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var sp = escopo.ServiceProvider;
            var conferidas = await LigacaoAutomaticaDasEspecialidades.RodarAsync(sp.GetRequiredService<IDadosDoFinanceiro>(), sp.GetRequiredService<IRelogio>().Agora, cancellationToken);
            if (conferidas > 0) Conferidas(log, conferidas);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Falhou(log, e);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Especialidades: {Quantas} conferida(s) pela ligação automática de quem atende.")]
    private static partial void Conferidas(ILogger logger, int quantas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Especialidades: a ligação automática de quem atende falhou; tenta de novo na próxima partida.")]
    private static partial void Falhou(ILogger logger, Exception erro);
}
