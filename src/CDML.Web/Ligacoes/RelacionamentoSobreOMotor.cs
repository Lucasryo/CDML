using CDML.Aplicacao.Recepcao.Relacionamento;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Aniversariantes e comprovante sobre ConsultasDoRelacionamento. Só traduz.</summary>
public sealed class RelacionamentoSobreOMotor(IConsultasDoRelacionamento consultas) : IRelacionamentoNaTela
{
    /// <summary>O comprovante não tem formulário: a recusa (horário cancelado, falta) vem com a frase inteira, sem campo.</summary>
    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>();

    public async Task<AniversariantesDaSemana> AniversariantesAsync(CancellationToken ct = default)
    {
        var r = await consultas.AniversariantesAsync(ct);
        return r.Sucesso && r.Valor is { } v ? v : throw new InvalidOperationException(r.Mensagem ?? "Não consegui ler os aniversariantes.");
    }

    public async Task<ComprovanteNaTela> ComprovanteAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await consultas.ComprovanteAsync(agendamentoId, ct);
        return new(DaRecepcao.Traduzir(r, "Comprovante pronto.", Campos, agendamentoId), r.Sucesso ? r.Valor : null);
    }

    public async Task<TextosDoBalcao> TextosDoBalcaoAsync(CancellationToken ct = default)
    {
        var r = await consultas.TextosDoBalcaoAsync(ct);
        return r.Sucesso && r.Valor is { } v ? v : throw new InvalidOperationException(r.Mensagem ?? "Não consegui ler os textos do WhatsApp.");
    }
}
