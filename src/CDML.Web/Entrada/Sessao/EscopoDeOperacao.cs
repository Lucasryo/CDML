namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// Tela Blazor vive o dia inteiro; o banco não pode viver junto. Cada clique abre um escopo
/// (banco novo, serviços novos) e leva para ele QUEM está na tela, para o IUsuarioAtual do escopo
/// responder certo. Uso: <c>await using var escopo = Operacao.Abrir();</c>
/// </summary>
public sealed class EscopoDeOperacao(IServiceScopeFactory fabrica, SessaoDaConexao sessao)
{
    public AsyncServiceScope Abrir()
    {
        var escopo = fabrica.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<SessaoDaConexao>().DefinirPeloCircuito(sessao.Usuario);
        return escopo;
    }
}
