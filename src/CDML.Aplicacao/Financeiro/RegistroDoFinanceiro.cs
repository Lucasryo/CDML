using Microsoft.Extensions.DependencyInjection;

namespace CDML.Aplicacao.Financeiro;

/// <summary>Registro dos serviços do financeiro. Dono: frente do motor financeiro. O Program.cs só chama este método.</summary>
public static class RegistroDoFinanceiro
{
    public static IServiceCollection AddFinanceiro(this IServiceCollection servicos) => servicos;
}
