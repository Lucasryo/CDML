using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// A primeira barreira numa tela inteira: <c>@attribute [ExigePermissao(PermissoesDoFinanceiro.Pagar)]</c>.
/// Sem a permissão, a página nem abre (vai para "acesso negado"). A segunda barreira continua no
/// serviço, que confere <c>IUsuarioAtual.Pode</c> de qualquer jeito. Tela que serve a mais de um módulo (Indicadores)
/// aceita qualquer uma de várias permissões, separadas por <see cref="Ou"/>: <c>[ExigePermissao(A + "|" + B)]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class ExigePermissaoAttribute(string permissao) : AuthorizeAttribute(PoliticasDePermissao.Prefixo + permissao)
{
    /// <summary>Separa as permissões quando basta ter uma delas.</summary>
    public const char Ou = '|';

    public string Permissao { get; } = permissao;
}

public sealed record RequisitoDePermissao(string Permissao) : IAuthorizationRequirement;

/// <summary>Cria a política "permissao:X" sob demanda: nenhum módulo precisa registrar política.</summary>
public sealed class PoliticasDePermissao(IOptions<AuthorizationOptions> opcoes) : IAuthorizationPolicyProvider
{
    public const string Prefixo = "permissao:";

    private readonly DefaultAuthorizationPolicyProvider _padrao = new(opcoes);

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _padrao.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _padrao.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(Prefixo, StringComparison.Ordinal))
        {
            return Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder(NomesDaSessao.Esquema)
                .RequireAuthenticatedUser()
                .AddRequirements(new RequisitoDePermissao(policyName[Prefixo.Length..]))
                .Build());
        }

        return _padrao.GetPolicyAsync(policyName);
    }
}

/// <summary>
/// Um teto POR CIMA das permissões da pessoa: a permissão só vale se o teto também deixar. Só a prévia registra um
/// (<c>VerComoNaPrevia</c>: ver o sistema como outro perfil); em produção não há implementação registrada e nada muda.
/// </summary>
public interface ILimiteDePermissoes
{
    bool Permite(Guid usuarioId, string permissao);
}

public sealed class ConferenciaDePermissao(CacheDeAcessos cache, ILimiteDePermissoes? limite = null) : AuthorizationHandler<RequisitoDePermissao>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, RequisitoDePermissao requirement)
    {
        if (Guid.TryParse(context.User.FindFirstValue(NomesDaSessao.AfirmacaoId), out var id) &&
            await cache.ObterAsync(id) is { Ativo: true } foto &&
            requirement.Permissao.Split(ExigePermissaoAttribute.Ou).Any(p => foto.Permissoes.Contains(p) && (limite is null || limite.Permite(id, p))))
        {
            context.Succeed(requirement);
        }
    }
}
