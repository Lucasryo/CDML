using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Crm;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Crm;

/// <summary>Quem vê o CRM: quem vê a recepção. Quem opera (cria contato, registra, pede confirmação): quem agenda.</summary>
public static class PermissoesDoCrm
{
    public const string Ver = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver;
    public const string Operar = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Agendar;
}

/// <summary>
/// Um contato na lista de relacionamento (dono, 21/11/2026: sem funil de venda): a próxima consulta e se está confirmada (o mesmo
/// selo da agenda vem do agendamento), se o paciente aceita WhatsApp (regras da Meta) e o último contato.
/// </summary>
/// <param name="ConsenteWhatsApp">Nulo para quem ainda não é paciente.</param>
public sealed record ContatoNaLista(Guid Id, string Nome, Guid? PacienteId, string? Telefone, string? Origem, string? Responsavel, IReadOnlyList<string> Etiquetas,
    DateTimeOffset CriadoEm, DateTime? ProximaConsulta, DateTimeOffset? UltimoContato, string? UltimoContatoTexto, Guid? ProximoAgendamentoId = null,
    bool ProximaConfirmada = false, bool? ConsenteWhatsApp = null);

public sealed record InteracaoNaTela(Guid Id, TipoDeInteracao Tipo, string Rotulo, string Texto, DateTimeOffset Em, string Autor, Guid? AgendamentoId, string? Envio);

/// <summary>Uma consulta do contato (paciente), para pedir a confirmação e registrar a resposta.</summary>
/// <param name="SemWhatsApp">Por que o paciente não recebe pelo WhatsApp (sem consentimento, sem celular): a mesma regra da
/// confirmação automática (regras da Meta e LGPD); nulo quando pode receber.</param>
public sealed record ConsultaDoContato(Guid AgendamentoId, DateOnly Data, TimeOnly Hora, string Profissional, SituacaoDoAgendamento Situacao, bool ConfirmacaoPedida,
    bool PodePedirConfirmacao, string? SemWhatsApp = null);

public sealed record ContatoDetalhado(ContatoNaLista Contato, string? Email, string? Observacao, IReadOnlyList<InteracaoNaTela> Linha, IReadOnlyList<ConsultaDoContato> Consultas);

public sealed record PainelDoCrm(IReadOnlyList<ContatoNaLista> Contatos, bool EnvioSimulado);

public sealed record FiltroDoCrm(string? Busca = null);

public sealed record DadosDoContato(string? Nome, string? Telefone, string? Email, string? Origem, string? Observacao, IReadOnlyList<string>? Etiquetas, Guid? PacienteId = null);

public interface IServicoDoCrm : IRegistroDaRespostaDoCrm
{
    /// <summary>A lista do CRM (traz para dentro o que a agenda fez, quando quem abre opera o CRM).</summary>
    Task<PainelDoCrm> PainelAsync(FiltroDoCrm? filtro = null, CancellationToken ct = default);

    Task<ContatoDetalhado?> ContatoAsync(Guid contatoId, CancellationToken ct = default);

    /// <summary>O CRM do paciente (aba da ficha): cria o contato se ainda não existe (quem opera) e traz a agenda dele.</summary>
    Task<ContatoDetalhado?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado<Guid>> CriarContatoAsync(DadosDoContato dados, CancellationToken ct = default);

    Task<Resultado> AlterarContatoAsync(Guid contatoId, DadosDoContato dados, CancellationToken ct = default);

    Task<Resultado> AssumirAsync(Guid contatoId, CancellationToken ct = default);

    Task<Resultado<Guid>> RegistrarAsync(Guid contatoId, TipoDeInteracao tipo, string? texto, CancellationToken ct = default);

    /// <summary>Pede ao paciente a confirmação da consulta pela porta de envio (simulada sem chave). Entra na linha do tempo.</summary>
    Task<Resultado<EnvioDoCrm>> PedirConfirmacaoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>A resposta à confirmação: "confirmou" confirma na agenda; as outras ficam na linha do tempo (a recepção remarca ou cancela na agenda).</summary>
    new Task<Resultado> RegistrarRespostaDaConfirmacaoAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, string origem, CancellationToken ct = default);

    /// <summary>Traz para o CRM o que a agenda fez (marcou, confirmou, chegou, faltou, cancelou) e o WhatsApp da confirmação. Idempotente.</summary>
    Task<Resultado<int>> SincronizarAsync(IReadOnlyCollection<Guid>? pacientes = null, CancellationToken ct = default);
}
