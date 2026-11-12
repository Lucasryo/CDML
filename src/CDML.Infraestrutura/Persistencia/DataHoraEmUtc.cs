using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>Grava qualquer DateTimeOffset em UTC (deslocamento zero); o instante é o mesmo, só muda a forma.</summary>
public sealed class DataHoraEmUtc() : ValueConverter<DateTimeOffset, DateTimeOffset>(
    valor => valor.ToUniversalTime(),
    valor => valor.ToUniversalTime());
