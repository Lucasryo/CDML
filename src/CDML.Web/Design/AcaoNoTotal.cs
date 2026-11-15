namespace CDML.Web.Design;

/// <summary>
/// A última ação da tela que pode mudar os totais do topo (baixar guia, registrar recebimento, suprimento, glosa,
/// estorno). O <see cref="Valor"/> e a <see cref="Contagem"/> só giram os dígitos (D2) quando o número muda JUNTO com uma
/// ação nova; troca de filtro, aba ou período muda o número sem movimento. <see cref="Delta"/> é o que a ação somou, como
/// o serviço devolveu (nunca calculado na tela): é o "+ R$ X" que aparece ao lado do total (D3).
/// </summary>
/// <remarks>A tela guarda uma e, depois de gravar e ANTES de reler, troca por <c>_acao = _acao.Depois(resultado.Valor)</c>: o
/// número novo precisa chegar junto com a ação (se chegar antes, num desenho intermediário, muda parado).</remarks>
public readonly record struct AcaoNoTotal(int Vez, decimal? Delta = null)
{
    /// <summary>A próxima ação: outra vez, com o valor que ela somou (ou nulo, quando não soma: estorno, glosa).</summary>
    public AcaoNoTotal Depois(decimal? delta = null) => new(Vez + 1, delta);
}
