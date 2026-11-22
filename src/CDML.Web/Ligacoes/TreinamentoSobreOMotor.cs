using CDML.Aplicacao.Treinamento;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O treinamento das telas sobre <see cref="IServicoDoTreinamento"/>: só tradução.</summary>
public sealed class TreinamentoSobreOMotor(IServicoDoTreinamento servico) : ITreinamentoNaTela
{
    public Task<TreinamentoDaPessoa> CarregarAsync(CancellationToken ct = default) => servico.ParaQuemEstaAquiAsync(ct);
}
