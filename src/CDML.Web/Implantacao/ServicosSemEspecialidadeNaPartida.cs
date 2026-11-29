using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;

namespace CDML.Web.Implantacao;

/// <summary>
/// Na partida (v95): o preço antigo por especialidade ganha o tipo de atendimento dele ("Consulta de …", "Retorno de …"), uma vez e
/// com trilha (<see cref="ServicosSemEspecialidade"/>). Falha vira aviso no registro e não impede a partida (a próxima tenta de novo).
/// </summary>
public sealed partial class ServicosSemEspecialidadeNaPartida(IServiceScopeFactory escopos, ILogger<ServicosSemEspecialidadeNaPartida> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var sp = escopo.ServiceProvider;
            var criados = await ServicosSemEspecialidade.RodarAsync(sp.GetRequiredService<IDadosDoFinanceiro>(), sp.GetRequiredService<IRelogio>().Agora, cancellationToken);
            if (criados > 0) Criados(log, criados);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Falhou(log, e);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Serviços: {Quantos} tipo(s) de atendimento criado(s) a partir do preço por especialidade.")]
    private static partial void Criados(ILogger logger, int quantos);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Serviços: a conversão do preço por especialidade falhou; tenta de novo na próxima partida.")]
    private static partial void Falhou(ILogger logger, Exception erro);
}
