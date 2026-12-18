using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// Quem vê qual relatório, pelas permissões que já existem (sem permissão nova):
/// <list type="bullet">
/// <item>Financeiro, Particular: <c>Financeiro.Ver</c>. Convênios: <c>Faturamento.Ver</c>.</item>
/// <item>Atendimentos, Produção e Pacientes: <c>Recepcao.Ver</c> ou <c>Financeiro.Ver</c>. A Recepção não vê dinheiro: a
/// produção sai sem as colunas de valor (decisão do dono, 15/11/2026).</item>
/// <item>O profissional (só <c>Recepcao.VerPropriaAgenda</c>): Atendimentos e Produção, travados na própria agenda, com o valor
/// do que ele mesmo produziu.</item>
/// </list>
/// </summary>
public sealed record AcessoAosRelatorios(IReadOnlyList<TipoDeRelatorio> Disponiveis, bool VeDinheiro, bool SoOProprio)
{
    public static AcessoAosRelatorios De(IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var financeiro = usuario.Pode(PermissoesDoFinanceiro.Ver);
        var recepcao = usuario.Pode(PermissoesDaRecepcao.Ver);
        var faturamento = usuario.Pode(PermissoesDoFaturamento.Ver);
        var propria = !financeiro && !recepcao && usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda);
        var lista = new List<TipoDeRelatorio>();
        if (financeiro || recepcao || propria)
        {
            lista.AddRange([TipoDeRelatorio.Atendimentos, TipoDeRelatorio.Producao]);
        }

        if (financeiro)
        {
            lista.AddRange([TipoDeRelatorio.Financeiro, TipoDeRelatorio.Particular, TipoDeRelatorio.ReceitaPrevista, TipoDeRelatorio.Rdo, TipoDeRelatorio.DescontosEAjustes]);
        }

        if (financeiro || recepcao)
        {
            lista.Add(TipoDeRelatorio.Pacientes);
        }

        if (faturamento)
        {
            lista.Add(TipoDeRelatorio.Convenios);
        }

        return new AcessoAosRelatorios(lista, financeiro, propria);
    }

    public static string Titulo(TipoDeRelatorio tipo) => tipo switch
    {
        TipoDeRelatorio.Atendimentos => "Atendimentos",
        TipoDeRelatorio.Producao => "Produção por profissional",
        TipoDeRelatorio.Financeiro => "Financeiro",
        TipoDeRelatorio.Particular => "Particular",
        TipoDeRelatorio.Pacientes => "Pacientes",
        TipoDeRelatorio.ReceitaPrevista => "Receita prevista da agenda",
        TipoDeRelatorio.Rdo => CentralDeRelatorios.TituloDoRdo,
        TipoDeRelatorio.DescontosEAjustes => "Descontos e ajustes",
        _ => "Convênios",
    };

    public static string FraseSemAcesso(TipoDeRelatorio tipo) => tipo switch
    {
        TipoDeRelatorio.Financeiro or TipoDeRelatorio.Particular or TipoDeRelatorio.ReceitaPrevista or TipoDeRelatorio.Rdo or TipoDeRelatorio.DescontosEAjustes => $"O relatório {Titulo(tipo)} pede acesso ao financeiro.",
        TipoDeRelatorio.Convenios => "O relatório Convênios pede acesso ao faturamento.",
        _ => $"O relatório {Titulo(tipo)} pede acesso à recepção, ao financeiro ou à própria agenda.",
    };
}

/// <summary>Registro da central de relatórios (chamado por <c>AddAnalise()</c>).</summary>
public static class RegistroDosRelatorios
{
    public static IServiceCollection AddRelatorios(this IServiceCollection servicos)
    {
        servicos.AddScoped<ICentralDeRelatorios, CentralDeRelatorios>();
        servicos.AddScoped<CDML.Aplicacao.Analise.Radar.IRadarDoDia, CentralDeRelatorios>();   // v111: o Radar do dia usa as leituras do RDO
        servicos.AddScoped<CDML.Aplicacao.Analise.Radar.IMesQueVemAi, CentralDeRelatorios>();   // v111: O mês que vem aí
        servicos.AddScoped<CDML.Aplicacao.Analise.Gestao.IResultadoEProjecao, CentralDeRelatorios>();   // v122: Gestão › Resultado e projeção
        servicos.AddScoped<CDML.Aplicacao.Analise.Gestao.IProducaoEAgenda, CentralDeRelatorios>();   // v122: Gestão › Produção e agenda
        // v115: o resumo do dia da gestão lê a central (agenda, receita prevista e o Recebido do Radar); as glosas com prazo e os
        // repasses a fechar entram em "Precisa de você" do Início (IPendenciasDaGestao), não no resumo.
        servicos.TryAddScoped<CentralDeRelatorios>();
        servicos.AddScoped<CDML.Aplicacao.Analise.Resumo.IResumoDaGestao, CDML.Aplicacao.Analise.Resumo.ServicoDoResumoDaGestao>();
        servicos.AddScoped<CDML.Aplicacao.Analise.Resumo.IPendenciasDaGestao, CDML.Aplicacao.Analise.Resumo.ServicoDasPendenciasDaGestao>();
        return servicos;
    }
}
