namespace CDML.Aplicacao.Portas;

/// <summary>A vaga que se avisa a quem está na lista de espera: só o necessário para a mensagem (nenhum dado clínico).</summary>
public sealed record AvisoDeVaga(Guid PacienteId, string Paciente, string? Telefone, string Profissional, DateOnly Data, TimeOnly Inicio);

/// <summary>As três respostas de toda integração externa (CLAUDE.md, DX 8).</summary>
public enum RespostaDoAvisoDeVaga
{
    /// <summary>O serviço de envio aceitou a mensagem.</summary>
    Enviado = 1,

    /// <summary>O serviço de envio recusou (número inválido, sem consentimento, modelo não aprovado).</summary>
    Recusado = 2,

    /// <summary>Não se sabe (falha de rede, sem resposta). Nunca vira "recusado" e nunca se reenvia sozinho.</summary>
    NaoSei = 3
}

/// <summary>
/// Avisa o paciente da lista de espera que abriu uma vaga que combina com ele. Por padrão NÃO envia nada
/// (<see cref="Ligado"/> falso: a tela nem mostra o botão); a frente do WhatsApp liga o envio depois, com a decisão da direção
/// registrada (LGPD: envio a terceiro). Quem chama registra a resposta e nunca repete o envio sozinho.
/// </summary>
public interface IAvisoDeVagaAoPaciente
{
    /// <summary>Há um envio de verdade por trás. Falso: a recepção oferece a vaga por telefone.</summary>
    bool Ligado { get; }

    Task<RespostaDoAvisoDeVaga> AvisarAsync(AvisoDeVaga aviso, CancellationToken ct = default);
}
