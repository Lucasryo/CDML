namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// Tela Blazor vive o dia inteiro; o banco não pode viver junto. Cada clique abre um escopo
/// (banco novo, serviços novos) e leva para ele QUEM está na tela, para o IUsuarioAtual do escopo
/// responder certo. Uso: <c>await using var escopo = Operacao.Abrir();</c>
/// </summary>
public sealed class EscopoDeOperacao(IServiceScopeFactory fabrica, SessaoDaConexao sessao, CDML.Aplicacao.Financeiro.Dados.LeiturasDaClinica? leituras = null)
{
    public AsyncServiceScope Abrir()
    {
        var escopo = fabrica.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<SessaoDaConexao>().DefinirPeloCircuito(sessao.Usuario);
        // v117: a operação usa o horário da clínica e a configuração do balcão que o circuito já leu (LeiturasDaClinica).
        if (leituras is not null) escopo.ServiceProvider.GetService<CDML.Aplicacao.Financeiro.Dados.LeiturasDaClinica>()?.UsarOsDoCircuito(leituras);
        return escopo;
    }
}
