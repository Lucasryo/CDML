using CDML.Aplicacao.Portas;

namespace CDML.Aplicacao.Crm;

/// <summary>O modelo (template) que o CRM pede para enviar. O texto de cada um mora no adaptador do WhatsApp (Financeiro CDML).</summary>
public enum ModeloDoCrm
{
    ConfirmacaoDeConsulta = 1,
    Retorno = 2,
    Reativacao = 3,
}

/// <summary>
/// Uma mensagem do CRM a um contato (contrato combinado com o Financeiro CDML, 21/11/2026).
/// <paramref name="Para"/>: o celular só com algarismos, com o 55. <paramref name="Variaveis"/>: primeiro_nome, clinica,
/// profissional, data (dd/MM/aaaa), hora (HH:mm); nunca dado de saúde. <paramref name="ChaveDeIdempotencia"/>: "crm:{interacaoId}".
/// </summary>
public sealed record MensagemDoCrm(Guid ContatoId, Guid? PacienteId, Guid? AgendamentoId, string Para, ModeloDoCrm Modelo,
    IReadOnlyDictionary<string, string> Variaveis, string ChaveDeIdempotencia);

/// <summary>Como foi o envio: o desfecho de sempre (Sucesso, Recusado, NaoSeSabe, NaoConfigurado) e se foi só simulado.</summary>
public sealed record EnvioDoCrm(DesfechoExterno Desfecho, string? IdExterno, string? Motivo, bool Simulado);

/// <summary>
/// A porta de envio do CRM. O CRM só CHAMA: o provedor (WhatsApp) é do Financeiro CDML, que troca o registro padrão
/// (<see cref="EnvioSimuladoDoCrm"/>) pelo adaptador quando houver chave e a flag ligada. NaoSeSabe nunca é repetido sozinho.
/// </summary>
public interface IEnvioDeMensagemDoCrm
{
    /// <summary>Verdadeiro enquanto nada sai de verdade (o padrão, sem chave).</summary>
    bool Simulado { get; }

    Task<EnvioDoCrm> EnviarAsync(MensagemDoCrm mensagem, CancellationToken ct = default);
}

/// <summary>O envio padrão: simulado. Guarda o pedido (na linha do tempo do CRM) e responde que nada saiu.</summary>
public sealed class EnvioSimuladoDoCrm : IEnvioDeMensagemDoCrm
{
    public bool Simulado => true;

    public Task<EnvioDoCrm> EnviarAsync(MensagemDoCrm mensagem, CancellationToken ct = default) =>
        Task.FromResult(new EnvioDoCrm(DesfechoExterno.Sucesso, null, "Simulado: nada saiu (sem chave do WhatsApp).", true));
}

/// <summary>A resposta do paciente ao pedido de confirmação (pelo WhatsApp, no webhook do Financeiro, ou registrada pela recepção).</summary>
public enum RespostaDaConfirmacao
{
    Confirmou = 1,
    QuerRemarcar = 2,
    QuerCancelar = 3,
    NaoRespondeu = 4,
}
