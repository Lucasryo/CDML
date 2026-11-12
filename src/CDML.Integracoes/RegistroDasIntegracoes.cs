using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Integracoes;

/// <summary>Registro dos adaptadores (extrato, PIX, CNPJ, calendário, e-mail). Dono: frente das integrações.</summary>
public static class RegistroDasIntegracoes
{
    public static IServiceCollection AddIntegracoes(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        return servicos;
    }
}
