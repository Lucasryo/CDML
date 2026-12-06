using System.Data.Common;
using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>
/// Metas de serviço (docs/decisoes/slo-e-metas-de-desempenho.md): conta e registra em Warning a consulta ao banco que passou do
/// limiar (padrão 500 ms; <c>Banco:ConsultaLentaMs</c>). O registro leva SÓ a duração, o tipo do comando (SELECT, INSERT…) e a
/// primeira tabela citada: nunca o texto da consulta, os parâmetros nem dado nenhum (LGPD). A duração de TODA consulta já é medida
/// pelo Npgsql (<c>db.client.commands.duration</c>); aqui só se conta a lenta (<see cref="DasLentas"/>, por tipo e tabela).
/// Custo: a consulta rápida faz uma comparação de números e volta; o texto só é lido quando a consulta já foi lenta.
/// Medir nunca derruba a consulta: qualquer falha ao descrever vira "(desconhecida)".
/// </summary>
public sealed partial class ConsultaLentaNoBanco : DbCommandInterceptor
{
    public const string NomeDoMedidor = "CDML.Banco";
    public const string DasLentas = "cdml.banco.lento";
    public const double LimiarPadraoMs = 500;

    private static readonly Meter Medidor = new(NomeDoMedidor);

    /// <summary>As consultas que passaram do limiar, por tipo de comando e primeira tabela.</summary>
    public static readonly Counter<long> Lentas = Medidor.CreateCounter<long>(DasLentas, "{consulta}", "Consultas ao banco acima do limiar de lentidão");

    private readonly ILogger _log;

    public ConsultaLentaNoBanco(ILogger<ConsultaLentaNoBanco> log, double limiarMs = LimiarPadraoMs)
    {
        _log = log;
        LimiarMs = limiarMs > 0 ? limiarMs : LimiarPadraoMs;   // zero ou negativo (configuração errada) não desliga: vale o padrão
    }

    public double LimiarMs { get; }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Ver(command, eventData.Duration);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        Ver(command, eventData.Duration);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Ver(command, eventData.Duration);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Ver(command, eventData.Duration);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Ver(command, eventData.Duration);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        Ver(command, eventData.Duration);
        return ValueTask.FromResult(result);
    }

    /// <summary>A consulta que falhou depois de muito tempo (o tempo esgotado, por exemplo) também é lenta.</summary>
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) => Ver(command, eventData.Duration);

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Ver(command, eventData.Duration);
        return Task.CompletedTask;
    }

    /// <summary>Conta e registra se a duração passou do limiar. Público para o teste provar a regra sem banco.</summary>
    public bool Ver(DbCommand? command, TimeSpan duracao)
    {
        var ms = duracao.TotalMilliseconds;
        if (ms < LimiarMs) return false;
        var (tipo, tabela) = Descrever(command?.CommandText);
        Lentas.Add(1, new KeyValuePair<string, object?>("tipo", tipo), new KeyValuePair<string, object?>("tabela", tabela));
        ConsultaLenta(_log, Math.Round(ms), tipo, tabela, LimiarMs);
        return true;
    }

    /// <summary>
    /// O tipo do comando (a primeira palavra: SELECT, INSERT, UPDATE, DELETE, WITH…) e a primeira tabela depois de FROM, INTO,
    /// UPDATE ou JOIN ("cdml.acesso_usuarios"). Nome de tabela é do desenho do banco, não de pessoa; valores entre aspas
    /// simples nunca são lidos. Sem texto ou sem casar: "(desconhecida)".
    /// </summary>
    public static (string Tipo, string Tabela) Descrever(string? texto)
    {
        const string Desconhecida = "(desconhecida)";
        if (string.IsNullOrWhiteSpace(texto)) return (Desconhecida, Desconhecida);
        try
        {
            // Os valores entre aspas simples saem ANTES de procurar a tabela: "where nome = 'from Fulana'" nunca vira tabela.
            var trecho = Literal().Replace(texto.Length > 4000 ? texto[..4000] : texto, "''");
            var tipo = PrimeiraPalavra().Match(trecho) is { Success: true } p ? p.Groups[1].Value.ToUpperInvariant() : Desconhecida;
            var tabela = PrimeiraTabela().Match(trecho) is { Success: true } t ? t.Groups[1].Value.Replace("\"", string.Empty, StringComparison.Ordinal).ToLowerInvariant() : Desconhecida;
            return (tipo, tabela);
        }
        catch (RegexMatchTimeoutException)
        {
            return (Desconhecida, Desconhecida);
        }
    }

    [GeneratedRegex(@"'(?:[^']|'')*'?", RegexOptions.None, 50)]
    private static partial Regex Literal();

    [GeneratedRegex(@"^\s*(?:--[^\n]*\n\s*)*([A-Za-z]{2,12})\b", RegexOptions.None, 50)]
    private static partial Regex PrimeiraPalavra();

    [GeneratedRegex(@"\b(?:FROM|INTO|UPDATE|JOIN)\s+((?:""[A-Za-z_][A-Za-z0-9_]{0,62}""|[A-Za-z_][A-Za-z0-9_]{0,62})(?:\.(?:""[A-Za-z_][A-Za-z0-9_]{0,62}""|[A-Za-z_][A-Za-z0-9_]{0,62}))?)", RegexOptions.IgnoreCase, 50)]
    private static partial Regex PrimeiraTabela();

    [LoggerMessage(EventId = 8401, Level = LogLevel.Warning,
        Message = "Consulta lenta no banco: {Ms} ms ({Tipo} em {Tabela}; limiar {LimiarMs} ms). Só a duração e a tabela; o texto e os parâmetros não são registrados.")]
    private static partial void ConsultaLenta(ILogger log, double ms, string tipo, string tabela, double limiarMs);
}
