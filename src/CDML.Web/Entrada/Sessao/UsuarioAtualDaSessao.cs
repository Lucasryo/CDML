using System.Security.Claims;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// Quem está nesta conexão. Numa requisição comum vem do cookie (HttpContext); numa tela Blazor
/// vem do circuito, posto aqui pelo <see cref="CircuitoDeAcesso"/> antes de cada evento. Um por
/// escopo: injetado, nunca estático.
/// </summary>
public sealed class SessaoDaConexao(IHttpContextAccessor http)
{
    private ClaimsPrincipal? _doCircuito;

    public ClaimsPrincipal Usuario => _doCircuito ?? http.HttpContext?.User ?? new ClaimsPrincipal(new ClaimsIdentity());

    public void DefinirPeloCircuito(ClaimsPrincipal usuario) => _doCircuito = usuario;
}

/// <summary>Leva o usuário do estado de autenticação do Blazor para a <see cref="SessaoDaConexao"/> antes de cada atividade do circuito.</summary>
public sealed class CircuitoDeAcesso(AuthenticationStateProvider autenticacao, SessaoDaConexao sessao) : CircuitHandler, IDisposable
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async contexto =>
        {
            sessao.DefinirPeloCircuito((await autenticacao.GetAuthenticationStateAsync()).User);
            await next(contexto);
        };

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        autenticacao.AuthenticationStateChanged += AoMudar;
        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }

    public void Dispose() => autenticacao.AuthenticationStateChanged -= AoMudar;

    private async void AoMudar(Task<AuthenticationState> tarefa)
    {
        try
        {
            sessao.DefinirPeloCircuito((await tarefa).User);
        }
        catch (InvalidOperationException)
        {
            // Circuito encerrando: nada a atualizar.
        }
    }
}

/// <summary>A implementação de <see cref="IUsuarioAtual"/> que os módulos recebem.</summary>
public sealed class UsuarioAtualDaSessao(SessaoDaConexao sessao, CacheDeAcessos cache, CatalogoDePermissoes catalogo, ILogger<UsuarioAtualDaSessao> log)
    : IUsuarioAtual
{
    public Guid? Id =>
        sessao.Usuario.Identity?.IsAuthenticated == true && Guid.TryParse(sessao.Usuario.FindFirstValue(NomesDaSessao.AfirmacaoId), out var id) ? id : null;

    public string Perfil => Id is { } id ? cache.Tentar(id)?.Perfil ?? string.Empty : string.Empty;

    public string Nome => Id is { } id ? cache.Tentar(id)?.Nome ?? sessao.Usuario.FindFirstValue(NomesDaSessao.AfirmacaoNome) ?? string.Empty : string.Empty;

    /// <summary>
    /// Verdadeiro só com sessão aberta, conta ativa e a permissão dada. Permissão que nenhum
    /// módulo declarou é sempre falsa (até para o Gestor) e deixa um aviso no registro: é erro de
    /// digitação ou falta o [Permissao] na constante.
    /// </summary>
    public bool Pode(string permissao)
    {
        if (!catalogo.Existe(permissao))
        {
            log.PermissaoNaoDeclarada(permissao);
            return false;
        }

        return Id is { } id && cache.Tentar(id) is { Ativo: true } foto && foto.Permissoes.Contains(permissao);
    }
}
