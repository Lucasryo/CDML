namespace CDML.Aplicacao.Portas;

/// <summary>
/// Uma transação que junta vários casos de uso (rodada v88: o "Cadastrar" do profissional completo grava o profissional, a agenda,
/// o acesso e os valores, cada serviço com o próprio salvar). Ou tudo fica, ou nada fica: sem <see cref="ITransacaoAberta.ConfirmarAsync"/>,
/// fechar desfaz o que os serviços gravaram e esquece o que ficou carregado.
/// </summary>
public interface ITransacaoDoBanco
{
    Task<ITransacaoAberta> AbrirAsync(CancellationToken ct = default);
}

/// <summary>A transação aberta: confirmar grava; fechar sem confirmar desfaz.</summary>
public interface ITransacaoAberta : IAsyncDisposable
{
    Task ConfirmarAsync(CancellationToken ct = default);
}
