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
        var intermediario = (OperacaoNoProprioEscopo<TContrato, TLigacao>)(object)proxy;
        intermediario.Abrir = operacao is not null ? operacao.Abrir : fabrica.CreateAsyncScope;
        // O teto de conexões ao mesmo tempo do circuito (v96). Sem ele registrado (teste solto), sem teto.
        intermediario.Limite = circuito.GetService<LimiteDeLeituras>();
        // v98: o que a pessoa grava descarta o retrato da moldura dela (os números do menu e o sino releem na próxima tela).
        if (circuito.GetService<Moldura.CacheDaMoldura>() is { } moldura && circuito.GetService<CDML.Aplicacao.Portas.IUsuarioAtual>() is { } quem)
        {
            intermediario.AoGravar = () =>
            {
                try
                {
                    if (quem.Id is { } id) moldura.Invalidar(id);
                }
                catch (ObjectDisposedException) { }   // o circuito fechou antes de a gravação terminar: não há moldura a refazer
            };
        }

        return proxy;
    }
}

/// <summary>
/// v98-2: marca o escopo aberto pelo <see cref="PorOperacao"/>. Um serviço de aplicação que a tela injeta direto é registrado pelo
/// proxy (um escopo por chamada); dentro de uma operação, quem o recebe ganha o próprio serviço, no banco e na transação dela.
/// </summary>
public sealed class DentroDeUmaOperacao
{
    public bool Sim { get; set; }
}

/// <summary>
/// Marca, no contrato de tela, o método que GRAVA mas devolve um dado (Task&lt;Guid&gt;, Task&lt;bool&gt;…): o PorOperacao o trata como
/// gravação (descarta o retrato da moldura da pessoa). Nota da Qualidade sobre o bb432c64.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class GravaAttribute : Attribute;

/// <summary>O intermediário de <see cref="PorOperacao"/>: um escopo por chamada, fechado quando a tarefa termina.</summary>
public class OperacaoNoProprioEscopo<TContrato, TLigacao> : DispatchProxy
    where TContrato : class
    where TLigacao : class, TContrato
{
    private static readonly MethodInfo RodarComValor = typeof(OperacaoNoProprioEscopo<TContrato, TLigacao>).GetMethod(nameof(RodarComValorAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    internal Func<AsyncServiceScope> Abrir { get; set; } = null!;

    /// <summary>O teto do circuito: a chamada assíncrona só vai ao banco com uma vaga (<see cref="LimiteDeLeituras"/>).</summary>
    internal LimiteDeLeituras? Limite { get; set; }

    /// <summary>Chamado quando termina uma chamada que grava (devolve um Resultado, ou só Task): o retrato da moldura da pessoa sai do cache.</summary>
    internal Action? AoGravar { get; set; }

    /// <summary>
    /// Grava: marcada com <see cref="GravaAttribute"/> no contrato, ou devolve Task sem valor ou Task de um Resultado (ResultadoDaAcao,
    /// Resultado&lt;T&gt;…). Leitura devolve o dado. GravacoesDosContratosTests confere que todo método com verbo de gravação cai aqui.
    /// </summary>
    internal static bool Grava(MethodInfo metodo) =>
        metodo.GetCustomAttribute<GravaAttribute>() is not null || metodo.ReturnType == typeof(Task) || (metodo.ReturnType.IsGenericType && metodo.ReturnType.GetGenericArguments()[0].Name.StartsWith("Resultado", StringComparison.Ordinal));

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        var metodo = targetMethod;
        // O escopo abre AQUI, na thread do circuito (leva quem está na tela); o trabalho roda fora dela.
        var escopo = Abrir();
        // Quem for resolvido dentro desta operação e pedir um serviço que a tela também usa recebe o direto, no mesmo banco
        // (RegistroDasTelas.PelaOperacao): a gravação de dentro continua na mesma transação.
        if (escopo.ServiceProvider.GetService<DentroDeUmaOperacao>() is { } dentro) dentro.Sim = true;
        if (typeof(Task).IsAssignableFrom(metodo.ReturnType))
        {
            // Fora do contexto do renderizador: uma espera síncrona dentro de um serviço (ex.: um .GetAwaiter().GetResult())
            // não trava a tela inteira esperando a própria thread.
            var tarefa = metodo.ReturnType.IsGenericType
                ? (Task)RodarComValor.MakeGenericMethod(metodo.ReturnType.GetGenericArguments()[0]).Invoke(null, [metodo, args, escopo, Limite])!
                : RodarAsync(metodo, args, escopo, Limite);
            if (AoGravar is { } aviso && Grava(metodo)) _ = tarefa.ContinueWith(_ => aviso(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return tarefa;
        }

        // Chamada síncrona: roda na thread do circuito, uma por vez, sem vaga (esperar aqui travaria a tela).
        try { return Chamar(metodo, args, escopo); }
        finally { escopo.Dispose(); }
    }

    private static object? Chamar(MethodInfo metodo, object?[]? args, AsyncServiceScope escopo)
    {
        try
        {
            return metodo.Invoke(escopo.ServiceProvider.GetRequiredService<TLigacao>(), args);
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(e.InnerException);
            throw;
        }
    }

    // A vaga é pega ANTES de resolver a ligação (o banco só abre conexão na consulta) e devolvida DEPOIS de fechar o escopo (o
    // BancoCdml devolve a conexão ao pool no Dispose). Quem espera a vaga não segura conexão nenhuma.
    private static Task<T> RodarComValorAsync<T>(MethodInfo metodo, object?[]? args, AsyncServiceScope escopo, LimiteDeLeituras? limite) => Task.Run(async () =>
    {
        var comVaga = false;
        try
        {
            if (limite is not null)
            {
                comVaga = await limite.EntrarAsync().ConfigureAwait(false);
                // Pedida antes de o circuito fechar (comVaga falso): roda mesmo assim, sem vaga, leitura ou gravação (decisão do Chefe,
                // 30/11). O escopo desta operação foi aberto pela fábrica raiz na hora do pedido, com quem estava na tela copiado para a
                // sessão dele (EscopoDeOperacao.Abrir): não depende do circuito. Uma leitura a mais no banco; nenhuma gravação some.
            }

            return await ((Task<T>)Chamar(metodo, args, escopo)!).ConfigureAwait(false);
        }
        finally
        {
            await escopo.DisposeAsync().ConfigureAwait(false);
            if (comVaga) limite!.Sair();
        }
    });

    private static Task RodarAsync(MethodInfo metodo, object?[]? args, AsyncServiceScope escopo, LimiteDeLeituras? limite) => Task.Run(async () =>
    {
        var comVaga = false;
        try
        {
            if (limite is not null)
            {
                comVaga = await limite.EntrarAsync().ConfigureAwait(false);
                // Pedida antes de o circuito fechar (comVaga falso): roda mesmo assim, sem vaga, leitura ou gravação (decisão do Chefe,
                // 30/11). O escopo desta operação foi aberto pela fábrica raiz na hora do pedido, com quem estava na tela copiado para a
                // sessão dele (EscopoDeOperacao.Abrir): não depende do circuito. Uma leitura a mais no banco; nenhuma gravação some.
            }

            await ((Task)Chamar(metodo, args, escopo)!).ConfigureAwait(false);
        }
        finally
        {
            await escopo.DisposeAsync().ConfigureAwait(false);
            if (comVaga) limite!.Sair();
        }
    });
}
