namespace CDML.Web.Design;

/// <summary>Uma pergunta de confirmação em espera de resposta.</summary>
public sealed record PerguntaDeConfirmacao(string Titulo, string Texto, string Confirmar, bool Perigo, TaskCompletionSource<bool> Resposta);

/// <summary>
/// Diálogo de confirmação em HTML (nunca a caixa do navegador). Um por conexão. A tela pergunta e espera:
/// <c>if (!await dialogos.ConfirmarAsync(...)) return;</c>. Cancelar é "não", nunca uma resposta vazia.
/// </summary>
public sealed class Dialogos
{
    public PerguntaDeConfirmacao? Atual { get; private set; }

    public event Action? Mudou;

    public Task<bool> ConfirmarAsync(string titulo, string texto, string confirmar = "Confirmar", bool perigo = false)
    {
        Atual?.Resposta.TrySetResult(false);
        var p = new PerguntaDeConfirmacao(titulo, texto, confirmar, perigo, new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
        Atual = p;
        Mudou?.Invoke();
        return p.Resposta.Task;
    }

    public void Responder(bool sim)
    {
        var p = Atual;
        Atual = null;
        Mudou?.Invoke();
        p?.Resposta.TrySetResult(sim);
    }
}

/// <summary>Uma notificação passageira (ex.: "Recebimento registrado"), com desfazer quando a ação permite.</summary>
public sealed record Notificacao(Guid Id, string Texto, string Tipo, Func<Task>? Desfazer);

/// <summary>Avisos passageiros depois de uma ação. Um por conexão. O que pede ação NÃO vai aqui: vai para a tela e para Pendências.</summary>
public sealed class Notificacoes
{
    private readonly List<Notificacao> _itens = [];

    public IReadOnlyList<Notificacao> Itens => _itens;

    public event Action? Mudou;

    public void Sucesso(string texto, Func<Task>? desfazer = null) => Adicionar(new(Guid.NewGuid(), texto, "sucesso", desfazer));

    public void Erro(string texto) => Adicionar(new(Guid.NewGuid(), texto, "erro", null));

    public void Remover(Guid id)
    {
        _itens.RemoveAll(n => n.Id == id);
        Mudou?.Invoke();
    }

    private void Adicionar(Notificacao n)
    {
        _itens.Add(n);
        Mudou?.Invoke();
    }
}
