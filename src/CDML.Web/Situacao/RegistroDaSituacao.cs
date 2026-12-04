using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Web.Situacao;

/// <summary>v113: liga os medidores do sistema (chamado pelo AddTelas). Vale igual na clínica e na prévia.</summary>
public static class RegistroDaSituacao
{
    public static IServiceCollection AddSituacaoDoSistema(this IServiceCollection servicos)
    {
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton<SituacaoDoSistema>();
        servicos.TryAddSingleton<ISituacaoDoSistema>(sp => sp.GetRequiredService<SituacaoDoSistema>());
        servicos.TryAddEnumerable(ServiceDescriptor.Scoped<CircuitHandler, CircuitoMedido>());
        // O ouvinte começa a ouvir quando o servidor sobe, não na primeira vez que alguém abre a tela da Situação.
        servicos.AddHostedService<LigarOsMedidores>();
        return servicos;
    }

    private sealed class LigarOsMedidores(SituacaoDoSistema situacao) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.FromResult(situacao.Retrato());

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
