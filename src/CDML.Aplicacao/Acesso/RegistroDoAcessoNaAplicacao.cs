using Microsoft.Extensions.DependencyInjection;

namespace CDML.Aplicacao.Acesso;

/// <summary>Os serviços de aplicação do acesso. Quem chama é o RegistroDoAcesso (src/CDML.Web/Entrada), que liga também banco e sessão.</summary>
public static class RegistroDoAcessoNaAplicacao
{
    public static IServiceCollection AddAcessoNaAplicacao(this IServiceCollection servicos)
    {
        servicos.AddSingleton(_ => new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema()));
        servicos.AddScoped<ServicoDeEntrada>();
        servicos.AddScoped<ServicoDeUsuarios>();
        servicos.AddScoped<PreparacaoDoAcesso>();
        return servicos;
    }
}
