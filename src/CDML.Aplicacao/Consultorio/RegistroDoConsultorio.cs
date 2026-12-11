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
        // O seletor "Profissional" das telas do consultório (o Master vê o de todos; decisão do dono, 19/11/2026).
        servicos.AddScoped<IVisaoDoConsultorio, ServicoDaVisaoDoConsultorio>();
        servicos.AddScoped<IServicoDoConsultorio, ServicoDoConsultorio>();
        servicos.AddScoped<IConsultasDoConsultorio, ConsultasDoConsultorio>();
        servicos.AddScoped<IServicoDosExamesTrazidos, ServicoDosExamesTrazidos>();
        // v111, Copiloto do consultório: o "Antes de entrar" sobre as leituras que já existem (nenhuma tabela nova).
        servicos.AddScoped<Copiloto.IServicoDoAntesDeEntrar, Copiloto.ServicoDoAntesDeEntrar>();
        // v115: o assistente da consulta (IA). Sem adaptador ligado nas Integrações, nunca aparece (padrão desligado).
        servicos.AddScoped<Assistente.IServicoDoAssistenteDaConsulta, Assistente.ServicoDoAssistenteDaConsulta>();
        // v111: a pré-consulta do portal (o paciente responde, o médico lê no atendimento, a recepção só vê o selo).
        servicos.AddScoped<Portal.IServicoDaPreConsulta, Portal.ServicoDaPreConsulta>();
        // v115: a teleconsulta (desligada por padrão). Sem servidor de vídeo configurado (AddIntegracoes), a sala que não chama ninguém.
        servicos.TryAddSingleton<Teleconsulta.ISalaDeVideo, Teleconsulta.SemSalaDeVideo>();
        servicos.TryAddSingleton(new Teleconsulta.ConfiguracaoDaTeleconsulta());
        servicos.AddScoped<Teleconsulta.IServicoDaTeleconsulta, Teleconsulta.ServicoDaTeleconsulta>();
        servicos.AddScoped<IServicoDoAtendimentoV8, ServicoDoAtendimentoV8>();
        servicos.AddScoped<IAgendaDoMedico, ServicoDaAgendaDoMedico>();
        servicos.AddScoped<IServicoDosDocumentos, ServicoDosDocumentos>();
        servicos.AddScoped<IDocumentosProfissionais, DocumentosProfissionais>();
        servicos.AddScoped<IConsultasDosDocumentos, ConsultasDosDocumentos>();
        servicos.AddScoped<IConsultasDosEmitidos, ConsultasDosEmitidos>();   // v118: a aba Documentos emitidos
        servicos.AddScoped<IMedidasDosLaudos, MedidasDosLaudos>(); // v111: as medidas dos laudos anteriores (comparar)

        // O núcleo clínico: alergias e problemas, central de documentos e leituras do prontuário (LGPD). A base de medicamentos é
        // o catálogo inicial até a DCB da ANVISA entrar.
        servicos.AddScoped<IServicoDoClinico, ServicoDoClinico>();
        // A auditoria da gestão (dono, 25/11/2026): as trilhas de ações, leituras do prontuário e acesso numa linha do tempo.
        servicos.AddScoped<Gestao.IConsultasDaAuditoria, Gestao.ConsultasDaAuditoria>();
        // As evoluções anteriores (dono, 22/11/2026): ver, comparar, imprimir, copiar a última e os modelos do médico.
        servicos.AddScoped<IServicoDasEvolucoes, ServicoDasEvolucoes>();
        // Os kits por diagnóstico do médico (dono, 22/11/2026).
        servicos.AddScoped<IServicoDosKits, ServicoDosKits>();
        // v111, a escrita: atalhos de texto, a trilha do "Conferir antes de assinar" e a busca no prontuário.
        servicos.AddScoped<Escrita.IServicoDaEscrita, Escrita.ServicoDaEscrita>();
        servicos.AddScoped<IConsultasDoClinico, ConsultasDoClinico>();
        servicos.AddScoped<IServicoDaSala, ServicoDaSala>();
        servicos.TryAddSingleton<Portas.ICatalogoDeMedicamentos, Portas.CatalogoDeMedicamentosInicial>();

        // A cobrança do particular ao finalizar: a consulta pela tabela do particular mais os procedimentos marcados (v8), a
        // mesma conta do balcão. Quem integra pode trocar a implementação.
        servicos.TryAddScoped<ICobrancaDoParticular, CobrancaComProcedimentos>();
        return servicos;
    }
}
