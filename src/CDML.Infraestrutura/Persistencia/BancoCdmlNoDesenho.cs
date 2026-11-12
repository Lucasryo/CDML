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
        return new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao).Options);
    }
}
