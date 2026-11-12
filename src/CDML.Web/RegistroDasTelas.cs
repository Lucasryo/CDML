using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using Microsoft.Extensions.DependencyInjection.Extensions;

[assembly: HostingStartup(typeof(CDML.Web.InicioDasTelas))]

namespace CDML.Web;

/// <summary>Registro do que é das telas (diálogos, notificações) e, só na prévia, dos serviços falsos com dados fictícios.</summary>
public static class RegistroDasTelas
{
    /// <summary>A chave de configuração que liga a prévia: Telas__Previa=true. Nunca ligada em produção.</summary>
    public const string ChaveDaPrevia = "Telas:Previa";

    public static IServiceCollection AddTelas(this IServiceCollection servicos)
    {
        servicos.TryAddScoped<Dialogos>();
        servicos.TryAddScoped<Notificacoes>();
        // As telas sobre os serviços do motor financeiro (Ligacoes/: só tradução). Na prévia, os falsos valem por cima.
        servicos.TryAddScoped<IContagensDoMenu, Ligacoes.ContagensSobreOMotor>();
        servicos.TryAddScoped<IPainelFinanceiro, Ligacoes.PainelSobreOMotor>();
        servicos.TryAddScoped<IContasAReceber, Ligacoes.ContasAReceberSobreOMotor>();
        servicos.TryAddScoped<IContasAPagar, Ligacoes.ContasAPagarSobreOMotor>();
        servicos.TryAddScoped<ICaixaDoDia, Ligacoes.CaixaSobreOMotor>();
        servicos.TryAddScoped<IConciliacao, Ligacoes.ConciliacaoSobreOMotor>();
        servicos.TryAddScoped<IFluxoDeCaixa, Ligacoes.FluxoSobreOMotor>();
        servicos.TryAddScoped<IFechamentoDoMes, Ligacoes.FechamentoSobreOMotor>();
        servicos.TryAddScoped<ICadastros, Ligacoes.CadastrosSobreOMotor>();
        servicos.TryAddScoped<IIntegracoesDaClinica, Ligacoes.IntegracoesSobreOMotor>();
        servicos.TryAddScoped<IReguaDeCobranca, Ligacoes.ReguaSobreOServico>();
        return servicos;
    }

    /// <summary>Os serviços falsos da prévia. Registrados SEM "Try": na prévia, eles valem sobre qualquer outro.</summary>
    public static IServiceCollection AddPreviaDasTelas(this IServiceCollection servicos)
    {
        servicos.AddSingleton<BancoDaPrevia>();
        servicos.AddScoped<IUsuarioAtual, UsuarioDaPrevia>();
        servicos.AddScoped<IContagensDoMenu, ContagensDaPrevia>();
        servicos.AddScoped<IPainelFinanceiro, PainelDaPrevia>();
        servicos.AddScoped<IContasAReceber, ContasAReceberDaPrevia>();
        servicos.AddScoped<IContasAPagar, ContasAPagarDaPrevia>();
        servicos.AddScoped<ICaixaDoDia, CaixaDaPrevia>();
        servicos.AddSingleton<IConciliacao, ConciliacaoDaPrevia>();
        servicos.AddScoped<IFluxoDeCaixa, FluxoDaPrevia>();
        servicos.AddScoped<IFechamentoDoMes, FechamentoDaPrevia>();
        servicos.AddScoped<ICadastros, CadastrosDaPrevia>();
        servicos.AddScoped<IIntegracoesDaClinica, IntegracoesDaPrevia>();
        servicos.AddScoped<IReguaDeCobranca, ReguaDaPrevia>();
        servicos.TryAddSingleton<IGeradorDePix, PixDaPrevia>();
        return servicos;
    }
}

/// <summary>
/// Liga as telas sem mexer no Program.cs (que é de quem integra): o ASP.NET carrega este início
/// porque ele está no próprio assembly da aplicação. Quem integra pode trocar por chamadas explícitas
/// a AddTelas/AddPreviaDasTelas no Program.cs.
/// </summary>
public sealed class InicioDasTelas : IHostingStartup
{
    public void Configure(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureServices((contexto, servicos) =>
        {
            servicos.AddTelas();
            if (contexto.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPrevia)) servicos.AddPreviaDasTelas();
        });
    }
}
