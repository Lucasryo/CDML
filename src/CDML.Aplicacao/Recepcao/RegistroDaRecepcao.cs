using CDML.Aplicacao.Portas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Registro da recepção. O Program.cs chama depois de <c>AddFaturamento()</c>: usa a mesma porta de dados, o relógio, o usuário
/// atual e o calendário da clínica, e cria o rascunho da guia pelo caso de uso do faturamento.
/// </summary>
public static class RegistroDaRecepcao
{
    public static IServiceCollection AddRecepcao(this IServiceCollection servicos)
    {
        servicos.AddScoped<IServicoDePacientes, ServicoDePacientes>();
        servicos.AddScoped<IServicoDaAgenda, ServicoDaAgenda>();
        servicos.AddScoped<IServicoDoAtendimento, ServicoDoAtendimento>();
        servicos.AddScoped<IConsultasDaRecepcao, ConsultasDaRecepcao>();
        servicos.AddScoped<IServicoDaMarcacao, ServicoDaAgenda>();
        servicos.AddScoped<IConsultasDaAgenda, ConsultasDaRecepcao>();
        // O aviso de vaga ao paciente nasce desligado: a frente do WhatsApp registra o envio de verdade antes (e vale por cima).
        servicos.TryAddSingleton<IAvisoDeVagaAoPaciente, AvisoDeVagaDesligado>();
        return servicos;
    }
}
