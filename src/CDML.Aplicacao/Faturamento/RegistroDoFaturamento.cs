using CDML.Aplicacao.Faturamento.Servicos;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Aplicacao.Faturamento;

/// <summary>
/// Registro do faturamento de convênios. O Program.cs chama depois de <c>AddFinanceiro()</c> (usa a
/// mesma porta de dados, o relógio, o usuário atual e o calendário de dias úteis).
/// </summary>
public static class RegistroDoFaturamento
{
    public static IServiceCollection AddFaturamento(this IServiceCollection servicos)
    {
        servicos.AddScoped<IServicoDeConvenios, ServicoDeConvenios>();
        servicos.AddScoped<IServicoDeGuias, ServicoDeGuias>();
        servicos.AddScoped<IConsultasDoFaturamento, ConsultasDoFaturamento>();
        servicos.AddScoped<IServicoDeCadastrosDoFaturamento, ServicoDeCadastrosDoFaturamento>();
        servicos.AddScoped<IServicoDeLotes, ServicoDeLotes>();
        return servicos;
    }
}
