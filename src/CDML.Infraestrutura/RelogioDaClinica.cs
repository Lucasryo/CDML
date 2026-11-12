using CDML.Aplicacao.Portas;

namespace CDML.Infraestrutura;

/// <summary>Hora oficial de Brasília, independentemente do fuso do servidor.</summary>
public sealed class RelogioDaClinica : IRelogio
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public DateTimeOffset Agora => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Fuso);

    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);
}
