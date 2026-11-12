using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Infraestrutura.Arquivos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>
/// Registro da persistência do financeiro e do armazenamento de comprovantes. Chamado por
/// <c>AddInfraestrutura</c> (quem integra liga a linha).
/// </summary>
public static class RegistroDaPersistenciaDoFinanceiro
{
    /// <summary>Pasta dos comprovantes: "Arquivos:Pasta" (variável Arquivos__Pasta); sem ela, "arquivos" ao lado do executável.</summary>
    public static IServiceCollection AddPersistenciaDoFinanceiro(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var pasta = configuracao["Arquivos:Pasta"];
        if (string.IsNullOrWhiteSpace(pasta))
        {
            pasta = Path.Combine(AppContext.BaseDirectory, "arquivos");
        }

        servicos.AddScoped<IDadosDoFinanceiro, DadosDoFinanceiroEf>();
        servicos.AddSingleton<IArmazenamentoDeArquivos>(_ => new ArmazenamentoEmDisco(pasta));
        return servicos;
    }
}
