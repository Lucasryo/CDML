using CDML.Aplicacao.Recepcao.WhatsApp;

namespace CDML.Web.Contratos;

/// <summary>A resposta do teste: Ok falso = nada foi tentado (número inválido, sem permissão), com o erro no campo "Numero".</summary>
public sealed record ResultadoDoTesteDoWhatsApp(bool Ok, TesteDoWhatsApp? Teste, string Mensagem, IReadOnlyDictionary<string, string> Erros)
{
    public string? Erro(string campo) => Erros.TryGetValue(campo, out var e) ? e : null;
}

/// <summary>
/// O WhatsApp oficial nas telas: a aba WhatsApp de Integrações (administração), a tela WhatsApp da recepção (o que os
/// pacientes responderam e as confirmações de cada dia) e o selo do agendamento na agenda e na fila. Só tradução: as regras
/// estão no motor (<see cref="IServicoDoWhatsApp"/>).
/// </summary>
public interface IWhatsAppNaTela
{
    Task<EstadoDoWhatsApp> EstadoAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> SalvarAsync(bool confirmacaoLigada, TimeOnly? hora, bool ofertaDeVagaLigada, CancellationToken ct = default);

    Task<ResultadoDoTesteDoWhatsApp> EnviarTesteAsync(string? numero, CancellationToken ct = default);

    Task<IReadOnlyList<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default);

    Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default);

    Task<int> PendentesAsync(CancellationToken ct = default);
}
