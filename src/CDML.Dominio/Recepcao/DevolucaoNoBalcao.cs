using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// v106 (dono, 02/12/2026): a devolução de PARTE de um comprovante do balcão. O dinheiro mora no movimento de devolução (na conta
/// da forma escolhida, que pode não ser a do recebimento: PIX recebido, devolução em dinheiro); aqui fica o laço com o comprovante,
/// a forma, o valor, o motivo e quem fez. O comprovante continua válido pelo resto. Nada se apaga.
/// </summary>
public sealed class DevolucaoNoBalcao
{
    private DevolucaoNoBalcao()
    {
        Motivo = string.Empty;
        FeitaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid RecebimentoId { get; private set; }

    public Guid AgendamentoId { get; private set; }

    /// <summary>O movimento de devolução (o dinheiro que saiu).</summary>
    public Guid MovimentoId { get; private set; }

    /// <summary>A forma em que o paciente recebeu de volta.</summary>
    public FormaNoBalcao Forma { get; private set; }

    public decimal Valor { get; private set; }

    public string Motivo { get; private set; }

    /// <summary>O dia da devolução (o dia em que o dinheiro saiu).</summary>
    public DateOnly Data { get; private set; }

    public DateTimeOffset FeitaEm { get; private set; }

    public Guid? FeitaPorId { get; private set; }

    public string FeitaPorNome { get; private set; }

    /// <summary>Gerada pela tela ao abrir a devolução: o duplo clique manda a mesma chave e não devolve duas vezes.</summary>
    public Guid ChaveDeIdempotencia { get; private set; }

    /// <summary>As regras da devolução de parte, antes de mexer no dinheiro. Devolve o motivo limpo.</summary>
    public static string Conferir(RecebimentoNoBalcao r, decimal jaDevolvido, decimal valor, string? motivo)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Estornado)
        {
            throw new RegraVioladaException("Este recebimento já foi devolvido inteiro.", "recebimento");
        }

        var resta = r.Total - jaDevolvido;
        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Diga quanto devolver: maior que zero, com duas casas.", "valor");
        }

        if (valor > resta)
        {
            throw new RegraVioladaException($"A devolução passa do que sobra neste comprovante ({Dinheiro.Formatar(resta)}).", "valor");
        }

        var limpo = (motivo ?? string.Empty).Trim();
        if (limpo.Length == 0)
        {
            throw new RegraVioladaException("Diga o motivo da devolução (valor lançado errado, pagou a mais…): ele fica na trilha.", "motivo");
        }

        if (limpo.Length > RegrasDoBalcao.MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo tem até {RegrasDoBalcao.MotivoMaximo} caracteres.", "motivo");
        }

        return limpo;
    }

    /// <summary>
    /// Registra a devolução de parte de <paramref name="r"/>. <paramref name="jaDevolvido"/>: o que outras devoluções parciais já
    /// tiraram dele. Recusa comprovante devolvido inteiro, valor zero, acima do que sobra ou com mais de duas casas, e motivo vazio.
    /// </summary>
    public static DevolucaoNoBalcao Registrar(RecebimentoNoBalcao r, decimal jaDevolvido, FormaNoBalcao forma, decimal valor, string? motivo, Guid movimentoId,
        Guid chaveDeIdempotencia, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var limpo = Conferir(r, jaDevolvido, valor, motivo);

        return new DevolucaoNoBalcao
        {
            Id = Guid.NewGuid(),
            RecebimentoId = r.Id,
            AgendamentoId = r.AgendamentoId,
            MovimentoId = movimentoId,
            Forma = forma,
            Valor = valor,
            Motivo = limpo,
            Data = hoje,
            FeitaEm = agora,
            FeitaPorId = autor.Id,
            FeitaPorNome = autor.Nome,
            ChaveDeIdempotencia = chaveDeIdempotencia,
        };
    }

    /// <summary>
    /// v118 (A9): o registro que desfaz <paramref name="original"/>, com o valor negativo: as somas do comprovante voltam a zero sem
    /// apagar nada. A chave é o próprio <see cref="Id"/> da devolução desfeita (o índice único impede desfazer duas vezes).
    /// </summary>
    public static DevolucaoNoBalcao Desfazer(DevolucaoNoBalcao original, Guid movimentoId, string motivo, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(autor);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        if (original.Valor <= 0) throw new RegraVioladaException("Isto já é o desfazer de uma devolução.", "motivo");
        var limpo = motivo.Trim();
        if (limpo.Length > RegrasDoBalcao.MotivoMaximo) throw new RegraVioladaException($"O motivo tem até {RegrasDoBalcao.MotivoMaximo} caracteres.", "motivo");

        return new DevolucaoNoBalcao
        {
            Id = Guid.NewGuid(),
            RecebimentoId = original.RecebimentoId,
            AgendamentoId = original.AgendamentoId,
            MovimentoId = movimentoId,
            Forma = original.Forma,
            Valor = -original.Valor,
            Motivo = limpo,
            Data = hoje,
            FeitaEm = agora,
            FeitaPorId = autor.Id,
            FeitaPorNome = autor.Nome,
            ChaveDeIdempotencia = original.Id,
        };
    }
}
