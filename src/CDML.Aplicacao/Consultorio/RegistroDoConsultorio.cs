using CDML.Aplicacao.Consultorio.Portas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// Registro do consultório. O Program.cs chama depois de <c>AddRecepcao()</c>: usa a mesma porta de dados, o relógio, o
/// usuário atual e a porta de arquivos do financeiro (<c>IArmazenamentoDeArquivos</c>).
/// </summary>
public static class RegistroDoConsultorio
{
    public static IServiceCollection AddConsultorio(this IServiceCollection servicos)
    {
        servicos.AddScoped<IServicoDoConsultorio, ServicoDoConsultorio>();
        servicos.AddScoped<IConsultasDoConsultorio, ConsultasDoConsultorio>();
        servicos.AddScoped<IServicoDosDocumentos, ServicoDosDocumentos>();
        servicos.AddScoped<IConsultasDosDocumentos, ConsultasDosDocumentos>();

        // A cobrança do particular ao finalizar: pela tabela do particular do balcão. Quem integra pode trocar a implementação.
        servicos.TryAddScoped<ICobrancaDoParticular, CobrancaPelaTabelaDoParticular>();
        return servicos;
    }
}
