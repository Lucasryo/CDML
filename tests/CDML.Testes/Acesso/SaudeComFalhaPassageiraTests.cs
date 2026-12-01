using System.Net.Sockets;
using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CDML.Testes.Acesso;

/// <summary>
/// v98 (pedido do dono, 01/12/2026): às 06:36 o Postgres reiniciou, o /saude pegou uma conexão morta do pool (Broken pipe, socket 32),
/// respondeu 503 uma vez e o vigia mandou alarme. Uma falha passageira limpa o pool e tenta de novo; só a 2ª falha vira 503 e Error.
/// </summary>
public class SaudeComFalhaPassageiraTests
{
    private sealed class LogQueGuarda : ILogger<VerificacaoDaSaude>
    {
        public List<LogLevel> Niveis { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Niveis.Add(logLevel);
    }

    /// <summary>A falha do caso: o Npgsql embrulha o IOException "Broken pipe" do socket 32.</summary>
    private static NpgsqlException BrokenPipe() =>
        new("Exception while writing to stream", new IOException("Broken pipe", new SocketException(32)));

    private static Func<CancellationToken, Task<bool>> Respostas(params Func<bool>[] tentativas)
    {
        var n = 0;
        return _ => Task.FromResult(tentativas[n++]());
    }

    [Fact]
    public async Task Falha_passageira_e_sucesso_na_segunda_tentativa_da_200_sem_erro_no_log()
    {
        var log = new LogQueGuarda();
        var limpezas = 0;
        var r = await new VerificacaoDaSaude(log).VerificarAsync(Respostas(() => throw BrokenPipe(), () => false), () => limpezas++, default);

        r.Should().Be(new RespostaDaSaude(StatusCodes.Status200OK, VerificacaoDaSaude.Ok));
        limpezas.Should().Be(1, "o pool da conexão morta é limpo antes da 2ª tentativa");
        log.Niveis.Should().Equal([LogLevel.Warning], "a 1ª falha passageira não é alarme");
    }

    [Fact]
    public async Task Duas_falhas_seguidas_dao_503_com_erro_no_log()
    {
        var log = new LogQueGuarda();
        var r = await new VerificacaoDaSaude(log).VerificarAsync(Respostas(() => throw BrokenPipe(), () => throw BrokenPipe()), () => { }, default);

        r.Should().Be(new RespostaDaSaude(StatusCodes.Status503ServiceUnavailable, VerificacaoDaSaude.Fora));
        log.Niveis.Should().Equal([LogLevel.Warning, LogLevel.Error]);
    }

    [Fact]
    public async Task Banco_fora_de_verdade_e_reserva_respondem_como_antes()
    {
        // Falha que não é passageira (o banco recusou): 503 na hora, sem nova tentativa.
        var log = new LogQueGuarda();
        var limpezas = 0;
        var recusa = await new VerificacaoDaSaude(log).VerificarAsync(Respostas(() => throw new InvalidOperationException("Banco recusou a conexão")), () => limpezas++, default);
        (recusa.Status, limpezas, log.Niveis.Single()).Should().Be((StatusCodes.Status503ServiceUnavailable, 0, LogLevel.Error));

        var reserva = await new VerificacaoDaSaude(new LogQueGuarda()).VerificarAsync(Respostas(() => true), () => { }, default);
        reserva.Should().Be(new RespostaDaSaude(StatusCodes.Status503ServiceUnavailable, VerificacaoDaSaude.SomenteLeitura));
    }

    [Fact]
    public void Passageira_reconhece_a_cadeia_do_caso_e_o_transient_failure_do_EF()
    {
        VerificacaoDaSaude.Passageira(new InvalidOperationException("embrulho do EF", BrokenPipe())).Should().BeTrue();
        VerificacaoDaSaude.Passageira(new InvalidOperationException("An exception has been raised that is likely due to a transient failure.")).Should().BeTrue();
        VerificacaoDaSaude.Passageira(new InvalidOperationException("Banco recusou a conexão")).Should().BeFalse();
    }
}
