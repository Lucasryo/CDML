using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// "Liberar sem pagamento" (rodada v13; desenho do UX, v13/desenho-pagamento-recepcao.md): o particular que ainda não pagou só é
/// chamado e só entra no consultório depois de pagar, salvo esta liberação, que tem motivo e fica na trilha. Uma por agendamento.
/// Tabela nova: LiberacoesDoPagamento (a migração é gerada na integração).
/// </summary>
public sealed class LiberacaoDoPagamento
{
    public const int MotivoMaximo = 300;

    private LiberacaoDoPagamento()
    {
        Motivo = string.Empty;
        LiberadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public string Motivo { get; private set; }

    public Guid? LiberadaPorId { get; private set; }

    public string LiberadaPorNome { get; private set; }

    public DateTimeOffset LiberadaEm { get; private set; }

    public static LiberacaoDoPagamento Registrar(Guid agendamentoId, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var m = motivo?.Trim();
        if (string.IsNullOrEmpty(m))
        {
            throw new RegraVioladaException("Diga por que libera sem pagamento (fica na trilha).", "motivo");
        }

        if (m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma.", "motivo");
        }

        return new LiberacaoDoPagamento
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamentoId, Motivo = m, LiberadaPorId = autor.Id, LiberadaPorNome = autor.Nome, LiberadaEm = agora,
        };
    }
}
