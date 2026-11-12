using CDML.Aplicacao.Portas;
using CDML.Integracoes.Calendario;
using CDML.Integracoes.Pix;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Integracoes;

/// <summary>Registro dos adaptadores (extrato, PIX, CNPJ, calendário, e-mail). Dono: frente das integrações.</summary>
public static class RegistroDasIntegracoes
{
    public static IServiceCollection AddIntegracoes(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);

        // Calendário: feriados locais são cadastro; quem integra troca a implementação vazia pela que lê o banco.
        servicos.TryAddSingleton<IFeriadosLocais, SemFeriadosLocais>();
        servicos.AddScoped<ICalendarioDeDiasUteis, CalendarioBancario>();

        servicos.AddSingleton<IGeradorDePix, GeradorDePixEstatico>();

        return servicos;
    }
}
