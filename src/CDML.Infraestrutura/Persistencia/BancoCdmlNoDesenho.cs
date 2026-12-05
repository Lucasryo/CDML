using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>
/// Só para o <c>dotnet ef</c> gerar migração sem subir a aplicação nem um banco vivo:
/// <c>dotnet ef migrations add Nome -p src/CDML.Infraestrutura -s src/CDML.Infraestrutura</c>.
/// A cadeia abaixo não aponta para banco nenhum; o <c>migrations add</c> não conecta.
/// </summary>
public sealed class BancoCdmlNoDesenho : IDesignTimeDbContextFactory<BancoCdml>
{
    public BancoCdml CreateDbContext(string[] args)
    {
        var conexao = Environment.GetEnvironmentVariable("CDML_DB") ?? "Host=desenho;Database=cdml";
        return new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao, RegistroDasMigracoes).Options);
    }

    /// <summary>
    /// O registro das migrações fica SEMPRE em <c>public."__EFMigrationsHistory"</c> (publicação da v113, 05/12; lição 73).
    /// Na produção o usuário do banco se chama cdml, como o schema: com o nome solto, o EF 10 passou a procurar o registro
    /// no schema cdml, não achou o que existe em public desde a primeira migração e tentou aplicar tudo de novo.
    /// Todo <c>UseNpgsql</c> que migra banco de verdade (este, do pacote <c>migrar-banco</c>, e o da aplicação) passa por aqui.
    /// </summary>
    public static void RegistroDasMigracoes(Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.NpgsqlDbContextOptionsBuilder opcoes)
        => opcoes.MigrationsHistoryTable("__EFMigrationsHistory", "public");
}
