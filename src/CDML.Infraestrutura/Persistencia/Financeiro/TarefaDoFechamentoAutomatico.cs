using CDML.Aplicacao.Financeiro.Cobranca;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>
/// Caixa simples (dono, 26/11/2026): fecha sozinho, sem contagem, o caixa dos dias anteriores, todo dia às 00h05 de Brasília e
/// logo ao subir (pega o que ficou aberto, inclusive as sessões abertas à mão antes desta versão). Roda como o usuário de sistema;
/// a trilha mostra "Sistema (fechamento automático)". Idempotente: rodar de novo, ou na produção e na reserva, não fecha nada a
/// mais. Falha numa rodada fica no registro e não derruba o sistema. <c>Financeiro:TarefasLigadas = false</c> desliga.
/// </summary>
public sealed partial class TarefaDoFechamentoAutomatico(
    IServiceScopeFactory escopos,
    OpcoesDasTarefasDoFinanceiro opcoes,
    TimeProvider relogio,
    ILogger<TarefaDoFechamentoAutomatico> registro) : BackgroundService
{
    public const string NomeDoUsuario = "Sistema (fechamento automático)";

    /// <summary>A hora da rodada diária, no relógio de Brasília.</summary>
    public static readonly TimeOnly Hora = new(0, 5);

    private static readonly TimeSpan FusoDeBrasilia = TimeSpan.FromHours(-3);

    private readonly ILogger _registro = registro;

    /// <summary>Quanto falta, a partir de <paramref name="agora"/>, para a próxima 00h05 de Brasília (sempre no futuro).</summary>
    public static TimeSpan AteAProximaRodada(DateTimeOffset agora)
    {
        var local = agora.ToOffset(FusoDeBrasilia);
        var hoje = new DateTimeOffset(DateOnly.FromDateTime(local.DateTime).ToDateTime(Hora), FusoDeBrasilia);
        var proxima = hoje > local ? hoje : hoje.AddDays(1);
        return proxima - local;
    }

    /// <summary>Uma rodada. Devolve quantas sessões fechou (ou nulo, se falhou).</summary>
    public async Task<int?> RodarUmaVezAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var usuario = new UsuarioDoSistema(NomeDoUsuario, [PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, PermissoesDaRecepcao.ReceberNoBalcao]);
            var servico = ActivatorUtilities.CreateInstance<ServicoDoBalcao>(escopo.ServiceProvider, (IUsuarioAtual)usuario);
            var fechadas = await servico.FecharDiasAnterioresAsync(ct);
            if (fechadas > 0)
            {
                Fechou(fechadas);
            }

            await LancarContasQueFaltamAsync(ct);
            await CancelarExtrasSemProcedimentoAsync(ct);
            return fechadas;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Uma rodada que falha não pode derrubar o sistema; a do dia seguinte (ou a subida) tenta de novo.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Falhou(ex);
            return null;
        }
    }

    /// <summary>
    /// v104 (dono, 02/12/2026): na mesma rodada, a passada das contas previstas que faltam (de hoje em diante; o particular marcado
    /// antes de o preço existir). Escopo próprio: a falha de uma não desfaz a outra. Devolve quantas lançou (ou nulo, se falhou).
    /// </summary>
    public async Task<int?> LancarContasQueFaltamAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var usuario = new UsuarioDoSistema(NomeDaPassada, [PermissoesDaRecepcao.ReceberNoBalcao]);
            var servico = ActivatorUtilities.CreateInstance<ServicoDaContaQueFaltou>(escopo.ServiceProvider, (IUsuarioAtual)usuario);
            var r = await servico.LancarDeHojeEmDianteAsync(ct);
            if (!r.Sucesso)
            {
                PassadaRecusada(r.Mensagem ?? "sem motivo");
                return null;
            }

            if (r.Valor > 0)
            {
                Lancou(r.Valor);
            }

            return r.Valor;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A passada que falha não derruba o sistema; a da próxima rodada tenta de novo.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            PassadaFalhou(ex);
            return null;
        }
    }

    /// <summary>
    /// v105 (dono, 02/12/2026): a limpeza dos extras lançados por erro na finalização (sem procedimento, sem pagamento). Idempotente:
    /// roda na subida e às 00h05 e, sem nada a limpar, não faz nada. Escopo próprio, como a passada. Devolve quantos cancelou.
    /// </summary>
    public async Task<int?> CancelarExtrasSemProcedimentoAsync(CancellationToken ct)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var usuario = new UsuarioDoSistema(NomeDaLimpeza, [PermissoesDaRecepcao.ReceberNoBalcao]);
            var servico = ActivatorUtilities.CreateInstance<ServicoDaContaQueFaltou>(escopo.ServiceProvider, (IUsuarioAtual)usuario);
            var r = await servico.CancelarExtrasSemProcedimentoAsync(ct);
            if (!r.Sucesso)
            {
                LimpezaRecusada(r.Mensagem ?? "sem motivo");
                return null;
            }

            if (r.Valor > 0)
            {
                Limpou(r.Valor);
            }

            return r.Valor;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A limpeza que falha não derruba o sistema; a da próxima rodada tenta de novo.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LimpezaFalhou(ex);
            return null;
        }
    }

    public const string NomeDaLimpeza = "Sistema (extras sem procedimento)";

    public const string NomeDaPassada = "Sistema (contas que faltavam)";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opcoes.TarefasLigadas)
        {
            Desligada();
            return;
        }

        if (!PausaDasTarefas.Pausadas)
        {
            await RodarUmaVezAsync(stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(AteAProximaRodada(relogio.GetUtcNow()), relogio, stoppingToken);
            if (!PausaDasTarefas.Pausadas)
            {
                await RodarUmaVezAsync(stoppingToken);
            }
        }
    }

    [LoggerMessage(EventId = 6111, Level = LogLevel.Information, Message = "Fechamento automático: {Quantidade} sessão(ões) de caixa fechada(s).")]
    private partial void Fechou(int quantidade);

    [LoggerMessage(EventId = 6112, Level = LogLevel.Error, Message = "Fechamento automático: a rodada falhou e será tentada de novo na próxima.")]
    private partial void Falhou(Exception ex);

    [LoggerMessage(EventId = 6114, Level = LogLevel.Information, Message = "Contas que faltavam: {Quantidade} conta(s) prevista(s) do particular lançada(s).")]
    private partial void Lancou(int quantidade);

    [LoggerMessage(EventId = 6115, Level = LogLevel.Warning, Message = "Contas que faltavam: a passada foi recusada ({Motivo}); tenta de novo na próxima rodada.")]
    private partial void PassadaRecusada(string motivo);

    [LoggerMessage(EventId = 6116, Level = LogLevel.Error, Message = "Contas que faltavam: a passada falhou e será tentada de novo na próxima rodada.")]
    private partial void PassadaFalhou(Exception ex);

    [LoggerMessage(EventId = 6117, Level = LogLevel.Information, Message = "Extras sem procedimento: {Quantidade} conta(s) de extra cancelada(s).")]
    private partial void Limpou(int quantidade);

    [LoggerMessage(EventId = 6118, Level = LogLevel.Warning, Message = "Extras sem procedimento: a limpeza foi recusada ({Motivo}); tenta de novo na próxima rodada.")]
    private partial void LimpezaRecusada(string motivo);

    [LoggerMessage(EventId = 6119, Level = LogLevel.Error, Message = "Extras sem procedimento: a limpeza falhou e será tentada de novo na próxima rodada.")]
    private partial void LimpezaFalhou(Exception ex);

    [LoggerMessage(EventId = 6113, Level = LogLevel.Information, Message = "Fechamento automático: tarefa desligada nesta máquina (Financeiro:TarefasLigadas = false).")]
    private partial void Desligada();
}
