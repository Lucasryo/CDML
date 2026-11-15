namespace CDML.Dominio.Financeiro;

/// <summary>
/// Um ajuste no valor de um título que já existia, feito por quem o originou (hoje: a glosa do convênio abate o recebível,
/// o recurso acatado devolve o que recuperou). O título não se reescreve em silêncio: cada ajuste fica gravado, com valor
/// (negativo = abatimento, positivo = acréscimo), o mês em que conta, de onde veio, quem fez, quando e por quê. Nada se apaga:
/// ajuste errado se corrige com outro ajuste.
/// </summary>
public sealed class AjusteDeValorDoTitulo
{
    public const int MaximoDoMotivo = 500;

    private AjusteDeValorDoTitulo()
    {
        Motivo = string.Empty;
        Origem = string.Empty;
        FeitoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid TituloId { get; private set; }

    public Guid ParcelaId { get; private set; }

    /// <summary>Negativo abate o valor do título; positivo devolve. Duas casas, nunca zero.</summary>
    public decimal Valor { get; private set; }

    /// <summary>O dia do fato que causou o ajuste (o retorno da operadora, a resposta do recurso).</summary>
    public DateOnly Data { get; private set; }

    /// <summary>
    /// O mês (dia 1) em que o ajuste conta no resultado. É a competência do título quando ela está aberta; com ela fechada,
    /// é o mês do fato (mês fechado não se altera: o ajuste entra no mês aberto, como a baixa do convênio já faz).
    /// </summary>
    public DateOnly Competencia { get; private set; }

    /// <summary>De onde veio ("glosa", "recurso"): só informa, nenhuma regra decide por ele.</summary>
    public string Origem { get; private set; }

    /// <summary>O registro que causou o ajuste (a guia), quando há.</summary>
    public Guid? ReferenciaId { get; private set; }

    public string Motivo { get; private set; }

    public DateTimeOffset FeitoEm { get; private set; }

    public Guid? FeitoPorId { get; private set; }

    public string FeitoPorNome { get; private set; }

    internal static AjusteDeValorDoTitulo Novo(Titulo titulo, Parcela parcela, decimal valor, DateOnly data, DateOnly competencia, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga o motivo do ajuste no valor do título.", "motivo");
        }

        return new AjusteDeValorDoTitulo
        {
            Id = Guid.NewGuid(),
            TituloId = titulo.Id,
            ParcelaId = parcela.Id,
            Valor = valor,
            Data = data,
            Competencia = Titulo.PrimeiroDia(competencia),
            Origem = origem.Trim(),
            ReferenciaId = referenciaId,
            Motivo = m.Length > MaximoDoMotivo ? m[..MaximoDoMotivo] : m,
            FeitoEm = agora,
            FeitoPorId = autor.Id,
            FeitoPorNome = autor.Nome,
        };
    }
}
