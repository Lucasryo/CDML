using Microsoft.Extensions.DependencyInjection;

namespace CDML.Aplicacao.Cobranca;

/// <summary>Registro da régua de cobrança. Dono: frente da régua. O Program.cs só chama este método.</summary>
public static class RegistroDaCobranca
{
    public static IServiceCollection AddCobranca(this IServiceCollection servicos) => servicos;
}
