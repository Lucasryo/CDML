using System.Globalization;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Infraestrutura.Persistencia.Cobranca;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Infraestrutura.Cobranca;

/// <summary>
/// O lado de infraestrutura da régua: repositório e tarefa em segundo plano. O Program.cs chama
/// depois de <c>AddCobranca()</c>. As portas de leitura dos títulos e dos dados da clínica são
/// ligadas por quem integra.
/// </summary>
public static class RegistroDaCobrancaNaInfraestrutura
{
    public static IServiceCollection AddCobrancaNaInfraestrutura(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var secao = configuracao.GetSection("Cobranca");
        var opcoes = new OpcoesDaReguaDeCobranca(
            int.TryParse(secao["IntervaloEmMinutos"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutos) && minutos > 0 ? minutos : 10,
            !bool.TryParse(secao["TarefaLigada"], out var ligada) || ligada);

        servicos.AddSingleton(opcoes);
        servicos.AddScoped<IRepositorioDaCobranca, RepositorioDaCobranca>();

        // O modo do e-mail (Arquivo = homologação, nada sai ao paciente). As Integrações podem registrar outro antes.
        servicos.TryAddSingleton<IModoDoEmail>(new ModoDoEmailPelaConfiguracao(configuracao));
        servicos.AddHostedService<TarefaDaReguaDeCobranca>();
        return servicos;
    }
}
