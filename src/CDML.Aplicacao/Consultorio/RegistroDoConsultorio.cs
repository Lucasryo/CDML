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
        servicos.AddScoped<IServicoDoAtendimentoV8, ServicoDoAtendimentoV8>();
        servicos.AddScoped<IAgendaDoMedico, ServicoDaAgendaDoMedico>();
        servicos.AddScoped<IServicoDosDocumentos, ServicoDosDocumentos>();
        servicos.AddScoped<IConsultasDosDocumentos, ConsultasDosDocumentos>();

        // O núcleo clínico: alergias e problemas, central de documentos e leituras do prontuário (LGPD). A base de medicamentos é
        // o catálogo inicial até a DCB da ANVISA entrar.
        servicos.AddScoped<IServicoDoClinico, ServicoDoClinico>();
        servicos.AddScoped<IConsultasDoClinico, ConsultasDoClinico>();
        servicos.AddScoped<IServicoDaTriagem, ServicoDaTriagem>();
        servicos.AddScoped<IServicoDaSala, ServicoDaSala>();
        servicos.TryAddSingleton<Portas.ICatalogoDeMedicamentos, Portas.CatalogoDeMedicamentosInicial>();

        // A cobrança do particular ao finalizar: a consulta pela tabela do particular mais os procedimentos marcados (v8), a
        // mesma conta do balcão. Quem integra pode trocar a implementação.
        servicos.TryAddScoped<ICobrancaDoParticular, CobrancaComProcedimentos>();
        return servicos;
    }
}
