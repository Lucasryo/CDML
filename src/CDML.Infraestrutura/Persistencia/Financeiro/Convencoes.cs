using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>Convenções comuns do mapeamento do financeiro e dos cadastros.</summary>
internal static class Convencoes
{
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    /// <summary>
    /// PostgreSQL guarda instante em UTC (timestamptz) e o Npgsql recusa gravar com fuso diferente de
    /// zero. Grava em UTC e devolve no horário de Brasília (sem horário de verão desde 2019).
    /// </summary>
    private static readonly ValueConverter<DateTimeOffset, DateTimeOffset> Instante =
        new(v => v.ToUniversalTime(), v => v.ToOffset(Brasilia));

    /// <summary>
    /// Padrões da entidade (e das possuídas já declaradas): instante em UTC; dinheiro numeric(14,2);
    /// percentual numeric(5,2).
    /// </summary>
    public static void AplicarPadroes(IMutableEntityType tipo)
    {
        foreach (var p in tipo.GetProperties())
        {
            if (p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?))
            {
                p.SetValueConverter(Instante);
            }
            else if ((p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)) && p.GetPrecision() is null)
            {
                var percentual = p.Name.Contains("Percentual", StringComparison.Ordinal);
                p.SetPrecision(percentual ? 5 : 14);
                p.SetScale(2);
            }
        }

        foreach (var navegacao in tipo.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            AplicarPadroes(navegacao.TargetEntityType);
        }
    }

    public static void AplicarPadroes<T>(EntityTypeBuilder<T> b)
        where T : class => AplicarPadroes(b.Metadata);

    /// <summary>Usa a coluna de sistema xmin do PostgreSQL como marca de versão (concorrência otimista).</summary>
    public static void Versionar<T>(EntityTypeBuilder<T> b)
        where T : class =>
        b.Property<uint>("Versao").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
}
