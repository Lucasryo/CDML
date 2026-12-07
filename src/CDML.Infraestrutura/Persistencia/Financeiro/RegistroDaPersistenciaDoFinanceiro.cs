using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Infraestrutura.Arquivos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>
/// Registro da persistência do financeiro, do armazenamento de comprovantes e da tarefa diária das recorrências. Chamado por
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

        servicos.AddScoped<LeiturasDaClinica>();
        servicos.AddScoped<IDadosDoFinanceiro, DadosDoFinanceiroEf>();
        // v113: a busca de pacientes que perdoa erro de digitação (pg_trgm + unaccent; sem as extensões, a busca de sempre).
        servicos.AddSingleton<CDML.Infraestrutura.Persistencia.Recepcao.ExtensoesDaBuscaParecida>();
        servicos.AddScoped<CDML.Aplicacao.Recepcao.BuscaParecida.IBuscaParecidaDePacientes, CDML.Infraestrutura.Persistencia.Recepcao.BuscaParecidaDePacientesNoPostgres>();
        servicos.AddScoped<CDML.Aplicacao.Portal.IContadorDeFalhasDoPortal, CDML.Infraestrutura.Persistencia.Acesso.FalhasNoBanco>();
        servicos.AddSingleton<IArmazenamentoDeArquivos>(_ => new ArmazenamentoEmDisco(pasta));
        servicos.AddSingleton<IFeriadosLocaisCadastrados, FeriadosLocaisDoBanco>();
        servicos.AddHostedService<CargaDosFeriadosLocais>();

        // Tarefa diária das recorrências; Financeiro__TarefasLigadas=false desliga (ex.: máquina reserva).
        servicos.AddSingleton(new OpcoesDasTarefasDoFinanceiro(!bool.TryParse(configuracao["Financeiro:TarefasLigadas"], out var ligadas) || ligadas));
        servicos.AddHostedService<TarefaDasRecorrencias>();
        // Caixa simples (26/11/2026): o caixa dos dias anteriores fecha sozinho às 00h05 de Brasília (e ao subir).
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddHostedService<TarefaDoFechamentoAutomatico>();
        return servicos;
    }
}
