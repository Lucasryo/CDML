using System.Diagnostics;
using System.Globalization;
using CDML.Aplicacao.Portas;

namespace CDML.Web.Previa;

/// <summary>
/// Só na prévia: <c>Previa__Agora=2026-11-24T09:40</c> faz o relógio da clínica começar nessa hora de Brasília e andar dali.
/// Serve às capturas dos vídeos de treinamento (dia útil de manhã, não o sábado à noite em que o robô rodou). A entrada e os
/// cookies seguem o relógio de verdade (TimeProvider); nunca é ligado fora da prévia.
/// </summary>
public sealed class RelogioDaPrevia : IRelogio
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private readonly DateTimeOffset _partida;
    private readonly long _inicio = Stopwatch.GetTimestamp();

    public RelogioDaPrevia(DateTime horaDeBrasilia)
    {
        var local = DateTime.SpecifyKind(horaDeBrasilia, DateTimeKind.Unspecified);
        _partida = new DateTimeOffset(local, Fuso.GetUtcOffset(local));
    }

    public DateTimeOffset Agora => _partida + Stopwatch.GetElapsedTime(_inicio);

    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);

    /// <summary>"aaaa-MM-ddTHH:mm" (hora de Brasília). Valor que não é data derruba a partida, para ninguém gravar com a data errada.</summary>
    public static RelogioDaPrevia De(string valor) =>
        DateTime.TryParseExact(valor, ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var hora)
            ? new RelogioDaPrevia(hora)
            : throw new InvalidOperationException($"Previa__Agora inválido: \"{valor}\" (use aaaa-MM-ddTHH:mm, hora de Brasília).");
}
