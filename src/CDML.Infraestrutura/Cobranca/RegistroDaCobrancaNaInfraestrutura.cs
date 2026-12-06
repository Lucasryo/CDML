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
        servicos.AddScoped<IRepositorioDaCobranca, RepositorioDaCobranca>();

        // O modo do e-mail (Arquivo = homologação, nada sai ao paciente). As Integrações podem registrar outro antes.
        servicos.TryAddSingleton<IModoDoEmail>(new ModoDoEmailPelaConfiguracao(configuracao));
        // v115 (dono, 06/12/2026): a clínica não usa régua de cobrança. Nenhuma tarefa de fundo roda e nenhuma mensagem de cobrança sai;
        // a leitura de inadimplência (ConsultasDaCobranca) e o banco ficam como estão.
        return servicos;
    }
}
