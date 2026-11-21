using CDML.Aplicacao.Treinamento;

namespace CDML.Web.Contratos;

/// <summary>A aba Treinamento: os vídeos de quem está na tela (o próprio perfil; Master e Gerente veem todos).</summary>
public interface ITreinamentoNaTela
{
    Task<TreinamentoDaPessoa> CarregarAsync(CancellationToken ct = default);
}
