using System.Reflection;
using System.Runtime.ExceptionServices;
using CDML.Web.Entrada.Sessao;

namespace CDML.Web.Ligacoes;

/// <summary>
/// A tela vive o circuito inteiro; o banco não pode viver junto. Cada chamada a um contrato de tela (IContasAPagar etc.)
/// abre um escopo novo com <see cref="EscopoDeOperacao"/> (que leva QUEM está na tela), resolve a ligação real dentro dele,
/// executa e fecha o escopo quando a tarefa termina. Assim nenhum DbContext atravessa cliques, e cada operação audita o
/// usuário certo. As ligações (Ligacoes/*) continuam simples: recebem os serviços do motor no construtor.
/// </summary>
public static class PorOperacao
{
    /// <summary>O contrato da tela que abre um escopo por chamada. Sem a entrada registrada (teste), usa um escopo comum.</summary>
    public static TContrato Criar<TContrato, TLigacao>(IServiceProvider circuito)
        where TContrato : class
        where TLigacao : class, TContrato
    {
        ArgumentNullException.ThrowIfNull(circuito);
        var proxy = DispatchProxy.Create<TContrato, OperacaoNoProprioEscopo<TContrato, TLigacao>>();
        var operacao = circuito.GetService<EscopoDeOperacao>();
        var fabrica = circuito.GetRequiredService<IServiceScopeFactory>();
        ((OperacaoNoProprioEscopo<TContrato, TLigacao>)(object)proxy).Abrir = operacao is not null ? operacao.Abrir : fabrica.CreateAsyncScope;
        return proxy;
    }
}

/// <summary>O intermediário de <see cref="PorOperacao"/>: um escopo por chamada, fechado quando a tarefa termina.</summary>
public class OperacaoNoProprioEscopo<TContrato, TLigacao> : DispatchProxy
    where TContrato : class
    where TLigacao : class, TContrato
{
    private static readonly MethodInfo EsperarComValor = typeof(OperacaoNoProprioEscopo<TContrato, TLigacao>).GetMethod(nameof(EsperarValorAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    internal Func<AsyncServiceScope> Abrir { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        var metodo = targetMethod;
        var escopo = Abrir();
        object? resposta;
        try
        {
            resposta = metodo.Invoke(escopo.ServiceProvider.GetRequiredService<TLigacao>(), args);
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            escopo.Dispose();
            ExceptionDispatchInfo.Throw(e.InnerException);
            throw;
        }
        catch
        {
            escopo.Dispose();
            throw;
        }

        switch (resposta)
        {
            case Task tarefa when metodo.ReturnType.IsGenericType:
                return EsperarComValor.MakeGenericMethod(metodo.ReturnType.GetGenericArguments()[0]).Invoke(null, [tarefa, escopo]);
            case Task tarefa:
                return EsperarAsync(tarefa, escopo);
            default:
                escopo.Dispose();
                return resposta;
        }
    }

    private static async Task<T> EsperarValorAsync<T>(Task<T> tarefa, AsyncServiceScope escopo)
    {
        try { return await tarefa.ConfigureAwait(false); }
        finally { await escopo.DisposeAsync().ConfigureAwait(false); }
    }

    private static async Task EsperarAsync(Task tarefa, AsyncServiceScope escopo)
    {
        try { await tarefa.ConfigureAwait(false); }
        finally { await escopo.DisposeAsync().ConfigureAwait(false); }
    }
}
