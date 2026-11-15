using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>Um modelo como a tela Integrações mostra: o nome que vale neste servidor e o texto a cadastrar na Meta.</summary>
public sealed record ModeloNaTela(FinalidadeDaMensagem Finalidade, string Nome, string Idioma, string Categoria, string Corpo, IReadOnlyList<string> Botoes, string? Rodape);

/// <summary>O último teste: como a Meta respondeu e, depois, o que o webhook contou (entregue, lida).</summary>
public sealed record UltimoTesteDoWhatsApp(DateTimeOffset Em, string Por, string Para, SituacaoDaMensagem Situacao, string? Motivo);

/// <summary>O WhatsApp para a aba de Integrações. Nunca mostra token, segredo nem número inteiro de paciente.</summary>
/// <param name="EnderecoDoWebhook">O caminho que a clínica põe no painel da Meta (o domínio é o da instalação).</param>
public sealed record EstadoDoWhatsApp(
    ModoDoEnvioDeWhatsApp Modo,
    bool Configurado,
    string? NumeroExibido,
    IReadOnlyList<string> Pendencias,
    bool ConfirmacaoLigada,
    TimeOnly HoraDaConfirmacao,
    bool OfertaDeVagaLigada,
    DateTimeOffset? AlteradaEm,
    string? AlteradaPor,
    IReadOnlyList<ModeloNaTela> Modelos,
    UltimoTesteDoWhatsApp? UltimoTeste,
    string EnderecoDoWebhook);

public sealed record DadosDoWhatsApp(bool ConfirmacaoLigada, TimeOnly? HoraDaConfirmacao, bool OfertaDeVagaLigada);

/// <summary>O teste foi feito: a resposta da Meta (ou "só em arquivo"), numa frase.</summary>
public sealed record TesteDoWhatsApp(DesfechoExterno Desfecho, bool SoEmArquivo, string Frase);

/// <summary>Uma mensagem do paciente para a recepção (as que pedem ação e as recentes).</summary>
/// <param name="Horario">O horário a que a resposta se refere ("ter 18/11 às 09:00"), quando se sabe; com <paramref name="Profissional"/>.</param>
public sealed record MensagemDoPacienteNaTela(Guid Id, DateTimeOffset RecebidaEm, Guid? PacienteId, string Quem, string TelefoneMascarado, Guid? AgendamentoId,
    string? Horario, string? Profissional, TipoDaMensagemRecebida Tipo, RespostaDoPaciente Interpretacao, string? Texto, string Efeito, bool PedeAcao, DateTimeOffset? ResolvidaEm,
    string? ResolvidaPor);

/// <summary>Um horário do dia com o que aconteceu (ou vai acontecer) com a confirmação por WhatsApp.</summary>
/// <param name="Situacao">Nulo: nenhuma mensagem (veja <paramref name="SemEnvio"/> e <paramref name="Previsto"/>).</param>
/// <param name="SemEnvio">Por que este horário não recebe ("Sem consentimento para WhatsApp"…), para a recepção ligar.</param>
/// <param name="Previsto">Quando o envio está previsto, se ainda não saiu ("seg 17/11 a partir das 10:00").</param>
public sealed record ConfirmacaoDoHorario(Guid AgendamentoId, Guid PacienteId, string Paciente, string Profissional, DateOnly Data, TimeOnly Inicio,
    SituacaoDoAgendamento SituacaoDoAgendamento, SituacaoDaMensagem? Situacao, RespostaDoPaciente Resposta, string? Motivo, string? SemEnvio, string? Previsto,
    DateTimeOffset? EnviadaEm);

/// <summary>As confirmações de um dia: os horários e os números do topo.</summary>
public sealed record ConfirmacoesDoDia(DateOnly Data, bool Ligada, ModoDoEnvioDeWhatsApp Modo, IReadOnlyList<ConfirmacaoDoHorario> Itens);

/// <summary>O selo no agendamento (agenda, fila do dia): o texto É o estado; o tom é do Selo (sucesso, atencao, erro, info, "").</summary>
public sealed record SeloDoWhatsApp(string Texto, string Tom, string? Apoio);

/// <summary>Pedido de oferta de vaga (lista de espera). Quem chama é a frente da agenda, pela porta IAvisoDeVagaAoPaciente.</summary>
/// <param name="ReferenciaId">O pedido da lista de espera (para a trilha e a resposta voltarem a ele).</param>
public sealed record OfertaDeVagaPorWhatsApp(Guid PacienteId, Guid ProfissionalId, DateOnly Data, TimeOnly Hora, Guid? ReferenciaId);

/// <summary>O que aconteceu com a oferta. Só "Enviada" e "SoEmArquivo" querem dizer que a mensagem foi; o resto diz por quê.</summary>
public enum DesfechoDaOferta
{
    Enviada,
    SoEmArquivo,
    SemConsentimento,
    SemCelular,
    Desligada,
    Recusada,
    NaoSeSabe,
    JaOferecida
}

public sealed record OfertaFeita(DesfechoDaOferta Desfecho, Guid? MensagemId, string Frase);

/// <summary>
/// O WhatsApp oficial para as telas: a aba de Integrações (só administração), a tela WhatsApp da recepção (respostas e
/// confirmações do dia), o selo no agendamento e a oferta de vaga. Toda regra está no motor; a tela só desenha.
/// </summary>
public interface IServicoDoWhatsApp
{
    /// <summary>Financeiro.Configurar (administração, como o e-mail).</summary>
    Task<EstadoDoWhatsApp> EstadoAsync(CancellationToken ct = default);

    Task<Resultado> SalvarAsync(DadosDoWhatsApp dados, CancellationToken ct = default);

    Task<Resultado<TesteDoWhatsApp>> EnviarTesteAsync(string? numero, CancellationToken ct = default);

    /// <summary>Recepcao.Ver: as que pedem ação primeiro, depois as dos últimos 7 dias.</summary>
    Task<IReadOnlyList<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Agendar: a recepção leu e resolveu (ligou, remarcou, ofereceu a outro).</summary>
    Task<Resultado> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver: os horários de um dia e a confirmação por WhatsApp de cada um.</summary>
    Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default);

    /// <summary>Recepcao.Ver ou Recepcao.VerPropriaAgenda: o selo de cada agendamento que tem mensagem.</summary>
    Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default);

    /// <summary>Quantas mensagens de paciente pedem ação (o sino). Zero para quem não tem Recepcao.Ver.</summary>
    Task<int> PendentesAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Agendar: oferece por WhatsApp um horário que abriu a quem está na lista de espera.</summary>
    Task<Resultado<OfertaFeita>> OferecerVagaAsync(OfertaDeVagaPorWhatsApp oferta, CancellationToken ct = default);
}
