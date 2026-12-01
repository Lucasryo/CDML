using CDML.Aplicacao.Recepcao.Relacionamento;

namespace CDML.Web.Contratos;

// Recepção v8 · relacionamento: os aniversariantes (Recepção do dia) e o comprovante de agendamento (impressão e
// "Compartilhar" por link wa.me). Só leitura: nada é enviado pelo sistema. A regra mora em ConsultasDoRelacionamento.

/// <summary>O comprovante na tela: emitido ou recusado (horário cancelado, falta), com a frase.</summary>
public sealed record ComprovanteNaTela(ResultadoDaAcao Resultado, ComprovanteDeAgendamento? Comprovante);

/// <summary>Aniversariantes e comprovante de agendamento.</summary>
public interface IRelacionamentoNaTela
{
    /// <summary>Quem faz aniversário hoje e nos próximos 6 dias. Falha de leitura vira exceção (a tela mostra a falha).</summary>
    Task<AniversariantesDaSemana> AniversariantesAsync(CancellationToken ct = default);

    Task<ComprovanteNaTela> ComprovanteAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>v100: o nome, o endereço e os textos da clínica para as mensagens do balcão (wa.me). Falha de leitura vira exceção.</summary>
    Task<TextosDoBalcao> TextosDoBalcaoAsync(CancellationToken ct = default);
}
