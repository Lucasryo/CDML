using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Cobranca;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>Configuração das tarefas do financeiro: seção "Financeiro" (variável Financeiro__TarefasLigadas).</summary>
/// <param name="TarefasLigadas">Falso desliga as tarefas nesta máquina (ex.: na reserva, enquanto não assume). Padrão: ligadas.</param>
public sealed record OpcoesDasTarefasDoFinanceiro(bool TarefasLigadas = true);

/// <summary>
/// Gera, uma vez por dia (e logo ao subir), as contas das recorrências até o horizonte configurado.
/// Roda como o usuário de sistema, que só tem <c>Financeiro.Lancar</c>; a trilha mostra "Sistema
/// (tarefa diária)". A geração é idempotente (chave única por competência): subir duas vezes, ou
/// rodar na produção e na reserva ao mesmo tempo, não duplica. Falha numa rodada fica no registro
/// e não derruba o sistema.
/// </summary>
public sealed partial class TarefaDasRecorrencias(
    IServiceScopeFactory escopos,
    OpcoesDasTarefasDoFinanceiro opcoes,
    ILogger<TarefaDasRecorrencias> registro) : BackgroundService
{
    public const string NomeDoUsuario = "Sistema (tarefa diária)";

    private readonly ILogger _registro = registro;

    /// <summary>Uma rodada. Devolve quantas contas criou (ou nulo, se falhou).</summary>
    public async Task<int?> RodarUmaVezAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            // v111: contas recorrentes desligadas em Configuração › Recursos não geram conta (vale na próxima rodada, sem reiniciar).
            if (!await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoNoAmbienteAsync(escopo.ServiceProvider, CDML.Dominio.Recursos.CatalogoDeRecursos.ContasRecorrentes, ct)) return 0;
            var usuario = new UsuarioDoSistema(NomeDoUsuario, [PermissoesDoFinanceiro.Lancar]);
            var servico = ActivatorUtilities.CreateInstance<ServicoDeRecorrencias>(escopo.ServiceProvider, (IUsuarioAtual)usuario);
            var resultado = await servico.GerarPendentesAsync(null, ct);
            if (!resultado.Sucesso)
            {
                NaoGerou(resultado.Mensagem ?? "motivo não informado");
                return null;
            }

            if (resultado.Valor > 0)
            {
                Gerou(resultado.Valor);
            }

            return resultado.Valor;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Uma rodada que falha não pode derrubar o sistema; a do dia seguinte tenta de novo.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Falhou(ex);
            return null;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opcoes.TarefasLigadas)
        {
            Desligada();
            return;
        }

        using var relogio = new PeriodicTimer(TimeSpan.FromDays(1));
        do
        {
            if (!PausaDasTarefas.Pausadas)
            {
                await RodarUmaVezAsync(stoppingToken);
            }
        }
        while (await relogio.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(EventId = 6101, Level = LogLevel.Information, Message = "Recorrências: {Quantidade} conta(s) gerada(s).")]
    private partial void Gerou(int quantidade);

    [LoggerMessage(EventId = 6102, Level = LogLevel.Warning, Message = "Recorrências: a geração foi recusada: {Motivo}")]
    private partial void NaoGerou(string motivo);

    [LoggerMessage(EventId = 6103, Level = LogLevel.Error, Message = "Recorrências: a rodada falhou e será tentada de novo amanhã.")]
    private partial void Falhou(Exception ex);

    [LoggerMessage(EventId = 6104, Level = LogLevel.Information, Message = "Recorrências: tarefa desligada nesta máquina (Financeiro:TarefasLigadas = false).")]
    private partial void Desligada();
}
