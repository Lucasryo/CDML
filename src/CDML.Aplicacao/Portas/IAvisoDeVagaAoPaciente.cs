namespace CDML.Aplicacao.Portas;

/// <summary>A vaga que se avisa a quem está na lista de espera: só o necessário para a mensagem (nenhum dado clínico).</summary>
/// <remarks><see cref="PedidoId"/> é o pedido da lista de espera (a referência da mensagem, para a trilha).</remarks>
public sealed record AvisoDeVaga(Guid PacienteId, string Paciente, string? Telefone, Guid ProfissionalId, string Profissional, DateOnly Data, TimeOnly Inicio,
    Guid? PedidoId = null);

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
/// (<see cref="LigadoAsync"/> falso: a tela nem mostra o botão); o WhatsApp oficial liga quando o servidor tem o envio e a clínica
/// ligou a oferta de vaga (LGPD: envio a terceiro, decisão registrada). Quem chama registra a resposta e nunca repete o envio sozinho.
/// </summary>
public interface IAvisoDeVagaAoPaciente
{
    /// <summary>Há um envio de verdade por trás. Falso: a recepção oferece a vaga por telefone.</summary>
    Task<bool> LigadoAsync(CancellationToken ct = default);

    Task<RespostaDoAvisoDeVaga> AvisarAsync(AvisoDeVaga aviso, CancellationToken ct = default);
}
