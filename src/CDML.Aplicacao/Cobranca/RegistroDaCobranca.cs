using Microsoft.Extensions.DependencyInjection;

namespace CDML.Aplicacao.Cobranca;

/// <summary>
/// Registro da régua de cobrança. Dono: frente da régua. O Program.cs só chama este método.
/// As portas <see cref="Portas.ILeituraDeTitulosParaCobranca"/> e <see cref="Portas.IDadosDaClinicaParaCobranca"/>
/// são ligadas por quem integra; o repositório e a tarefa em segundo plano, por
/// <c>AddCobrancaNaInfraestrutura</c> (CDML.Infraestrutura.Cobranca).
/// </summary>
public static class RegistroDaCobranca
{
    public static IServiceCollection AddCobranca(this IServiceCollection servicos)
    {
        servicos.AddScoped<MontadorDeEnvios>();
        servicos.AddScoped<ExecutorDaRegua>();
        servicos.AddScoped<ConfiguracaoDaRegua>();
        servicos.AddScoped<AcoesDaEquipe>();
        servicos.AddScoped<ConsultasDaCobranca>();
        return servicos;
    }
}
