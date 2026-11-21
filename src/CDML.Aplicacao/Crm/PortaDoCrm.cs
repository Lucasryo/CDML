using CDML.Aplicacao.Portas;

namespace CDML.Aplicacao.Crm;

// Contrato da porta do CRM, combinado entre a Clínica CDML (núcleo do CRM) e o Financeiro CDML (lado WhatsApp) na madrugada de
// 21/11/2026. Este arquivo é IDÊNTICO nos dois ramos (clinica/crm-nucleo e financeiro/crm-whatsapp): mude nos dois juntos.

/// <summary>Os modelos que o CRM manda. Cada um aponta para um modelo (template) cadastrado em Integrações › Modelos do WhatsApp.</summary>
public enum ModeloDoCrm
{
    ConfirmacaoDeConsulta = 1,
    Retorno = 2,
    Reativacao = 3,
}

/// <param name="Para">O celular só com algarismos, com o 55.</param>
/// <param name="Variaveis">primeiro_nome, clinica, profissional, data (dd/MM/aaaa), hora (HH:mm). Nada de dado de saúde.</param>
/// <param name="ChaveDeIdempotencia">"crm:{interacaoId}". A mesma chave é o mesmo envio: nunca sai duas vezes.</param>
public sealed record MensagemDoCrm(Guid ContatoId, Guid? PacienteId, Guid? AgendamentoId, string Para, ModeloDoCrm Modelo,
    IReadOnlyDictionary<string, string> Variaveis, string ChaveDeIdempotencia);

/// <summary>O desfecho do envio. <see cref="DesfechoExterno.NaoSeSabe"/> nunca é repetido sozinho. Simulado: nada saiu.</summary>
public sealed record EnvioDoCrm(DesfechoExterno Desfecho, string? IdExterno, string? Motivo, bool Simulado);

/// <summary>A saída do CRM. O padrão (EnvioSimuladoDoCrm) não manda nada; o lado WhatsApp registra o seu por cima.</summary>
public interface IEnvioDeMensagemDoCrm
{
    bool Simulado { get; }

    Task<EnvioDoCrm> EnviarAsync(MensagemDoCrm mensagem, CancellationToken ct = default);
}

/// <summary>O padrão até o WhatsApp estar ligado: nada sai.</summary>
public sealed class EnvioSimuladoDoCrm : IEnvioDeMensagemDoCrm
{
    public bool Simulado => true;

    public Task<EnvioDoCrm> EnviarAsync(MensagemDoCrm mensagem, CancellationToken ct = default) =>
        Task.FromResult(new EnvioDoCrm(DesfechoExterno.Sucesso, null, "Modo simulado: nada saiu.", true));
}

/// <summary>A resposta do paciente à confirmação.</summary>
public enum RespostaDaConfirmacao
{
    Confirmou = 1,
    QuerRemarcar = 2,
    QuerCancelar = 3,
    NaoRespondeu = 4,
}

/// <summary>
/// Onde a resposta da confirmação é registrada (o núcleo do CRM implementa; o IServicoDoCrm herda desta interface). O webhook do
/// WhatsApp chama com origem "whatsapp"; a recepção, com "recepcao".
/// </summary>
public interface IRegistroDaRespostaDoCrm
{
    Task RegistrarRespostaDaConfirmacaoAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, string origem, CancellationToken ct = default);
}
