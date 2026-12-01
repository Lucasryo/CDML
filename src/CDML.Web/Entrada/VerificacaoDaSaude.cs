using System.Data.Common;
using System.Net.Sockets;
using Npgsql;

namespace CDML.Web.Entrada;

/// <summary>O que o GET /saude responde: o código HTTP e a frase (sem dado nenhum da clínica).</summary>
public sealed record RespostaDaSaude(int Status, string Texto);

/// <summary>
/// O /saude (v98, pedido do dono, 01/12/2026). Às 06:36 uma atualização automática reiniciou o Postgres; o /saude pegou do pool uma
/// conexão que tinha morrido (Broken pipe), respondeu 503 uma vez e o vigia mandou alarme. Agora, numa falha PASSAGEIRA, o pool daquela
/// conexão é limpo e a consulta tenta de novo UMA vez: a 1ª falha fica em Warning; só a 2ª responde 503 e registra Error. Com o
/// banco fora de verdade (as duas falham, ou a falha não é passageira), a resposta é a mesma de antes.
/// </summary>
public sealed partial class VerificacaoDaSaude(ILogger<VerificacaoDaSaude> log)
{
    public const string Ok = "ok";
    public const string SomenteLeitura = "banco somente leitura (reserva ainda não promovida)";
    public const string Fora = "banco fora do ar";

    /// <param name="consultar">Lê pg_is_in_recovery() (verdadeiro: o banco é a reserva, só leitura).</param>
    /// <param name="limparPool">Descarta as conexões guardadas do pool (as mortas junto).</param>
    public async Task<RespostaDaSaude> VerificarAsync(Func<CancellationToken, Task<bool>> consultar, Action limparPool, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consultar);
        ArgumentNullException.ThrowIfNull(limparPool);
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await consultar(ct).ConfigureAwait(false)
                    ? new RespostaDaSaude(StatusCodes.Status503ServiceUnavailable, SomenteLeitura)
                    : new RespostaDaSaude(StatusCodes.Status200OK, Ok);
            }
            catch (Exception e) when (tentativa == 1 && Passageira(e))
            {
                PrimeiraFalhaPassageira(log, e);
                limparPool();
            }
            catch (Exception e) when (e is DbException or InvalidOperationException or TimeoutException or IOException or SocketException)
            {
                BancoFora(log, e);
                return new RespostaDaSaude(StatusCodes.Status503ServiceUnavailable, Fora);
            }
        }
    }

    /// <summary>
    /// A falha que uma conexão nova resolve: a do Npgsql marcada transitória, o socket ou o fluxo que caiu (Broken pipe, reset) e o
    /// "transient failure" do EF. Olha a cadeia inteira (o EF embrulha a do Npgsql).
    /// </summary>
    public static bool Passageira(Exception e)
    {
        for (var x = e; x is not null; x = x.InnerException)
        {
            if (x is NpgsqlException { IsTransient: true } or IOException or SocketException) return true;
            if (x is InvalidOperationException && x.Message.Contains("transient failure", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saúde: falha passageira no banco; o pool foi limpo e a consulta tenta de novo.")]
    private static partial void PrimeiraFalhaPassageira(ILogger logger, Exception erro);

    [LoggerMessage(Level = LogLevel.Error, Message = "Saúde: banco fora do ar (503).")]
    private static partial void BancoFora(ILogger logger, Exception erro);
}
