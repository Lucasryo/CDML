using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Integracoes.Teleconsulta;

/// <summary>
/// v115: a sala de vídeo pela configuração "Teleconsulta". Sem adaptador (o padrão), nada é registrado aqui e vale a
/// <see cref="SemSalaDeVideo"/> (AddConsultorio): nenhuma chamada a ninguém. Adaptador desconhecido para a subida com a frase.
/// </summary>
public static class RegistroDaTeleconsulta
{
    public static IServiceCollection AddTeleconsulta(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var opcoes = configuracao.GetSection(OpcoesDaTeleconsulta.Secao).Get<OpcoesDaTeleconsulta>() ?? new OpcoesDaTeleconsulta();
        servicos.AddSingleton(new ConfiguracaoDaTeleconsulta { MinutosAntes = opcoes.MinutosAntes });
        switch (opcoes.Adaptador?.Trim().ToLowerInvariant())
        {
            case null or "" or "nenhum":
                break;
            case OpcoesDaTeleconsulta.AdaptadorJitsi:
                servicos.AddSingleton<ISalaDeVideo>(sp => new SalaNoJitsi(opcoes, sp.GetRequiredService<IRelogio>()));
                break;
            case OpcoesDaTeleconsulta.AdaptadorLinkExterno:
                servicos.AddSingleton<ISalaDeVideo, SalaPorLinkExterno>();
                break;
            default:
                throw new InvalidOperationException("Teleconsulta:Adaptador (variável Teleconsulta__Adaptador) só aceita jitsi, link-externo ou vazio.");
        }

        return servicos;
    }
}
