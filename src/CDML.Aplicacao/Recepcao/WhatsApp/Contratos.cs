using CDML.Aplicacao.Filtros;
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
    string EnderecoDoWebhook,
    int? HorasDeAntecedencia = null);

/// <param name="HorasDeAntecedencia">"N horas antes" da consulta; nulo: no dia útil anterior, na hora escolhida.</param>
public sealed record DadosDoWhatsApp(bool ConfirmacaoLigada, TimeOnly? HoraDaConfirmacao, bool OfertaDeVagaLigada, int? HorasDeAntecedencia = null);

/// <summary>O teste foi feito: a resposta da Meta (ou "só em arquivo"), numa frase.</summary>
public sealed record TesteDoWhatsApp(DesfechoExterno Desfecho, bool SoEmArquivo, string Frase);

/// <summary>
/// Uma mensagem do paciente para a recepção (o selo do horário e o sino): os pedidos de remarcar e cancelar, o texto
/// livre e as respostas que pedem leitura, e as já encerradas dos últimos 7 dias.
/// </summary>
/// <param name="Horario">O horário a que a resposta se refere ("ter 18/11 às 09:00"), quando se sabe; com <paramref name="Profissional"/>.</param>
/// <param name="EhPedido">Pedido de remarcar ou cancelar: fecha cancelando, remarcando ou mantendo (não "marcar como lida").</param>
/// <param name="HorarioMudou">O horário do agendamento já não é o que a mensagem levou (remarcado depois do envio).</param>
/// <param name="Convite">Resposta a um convite de retenção: o nome da regra.</param>
/// <param name="ProfissionalId">O profissional do horário, para o filtro dos pedidos.</param>
public sealed record MensagemDoPacienteNaTela(Guid Id, DateTimeOffset RecebidaEm, Guid? PacienteId, string Quem, string TelefoneMascarado, Guid? AgendamentoId,
    string? Horario, string? Profissional, TipoDaMensagemRecebida Tipo, RespostaDoPaciente Interpretacao, string? Texto, string Efeito, bool PedeAcao, DateTimeOffset? ResolvidaEm,
    string? ResolvidaPor, DesfechoDoPedido Desfecho = DesfechoDoPedido.Aberto, bool EhPedido = false, DateOnly? Data = null, SituacaoDoAgendamento? SituacaoDoAgendamento = null,
    bool HorarioMudou = false, string? Convite = null, Guid? ProfissionalId = null)
{
    /// <summary>Resposta "Quero agendar" a um convite de retenção: a ação é ligar e marcar (não há horário a mexer).</summary>
    public bool QuerAgendar => Interpretacao == RespostaDoPaciente.QuerAgendar;

    public bool Aberta => PedeAcao && ResolvidaEm is null;
}

/// <summary>Um horário do dia e em que pé está a confirmação dele (a regra é <see cref="RegrasDaConfirmacao"/>).</summary>
/// <param name="Situacao">A mensagem do horário atual; nula: nenhuma mensagem (veja <paramref name="Estado"/>).</param>
/// <param name="Previsto">Quando o envio está previsto, se ainda não saiu ("seg 17/11, a partir das 10:00").</param>
/// <param name="PedidoId">O pedido aberto do paciente (remarcar, cancelar), para a secretária resolver.</param>
public sealed record ConfirmacaoDoHorario(Guid AgendamentoId, Guid PacienteId, string Paciente, string Profissional, DateOnly Data, TimeOnly Inicio,
    SituacaoDoAgendamento SituacaoDoAgendamento, SituacaoDaMensagem? Situacao, RespostaDoPaciente Resposta, string? Motivo, string? Previsto,
    DateTimeOffset? EnviadaEm, EstadoDaConfirmacao Estado, Guid? PedidoId, string? ConfirmadoPor, Guid ProfissionalId = default, Guid? ConvenioId = null,
    string? Convenio = null, Guid? TipoDeAtendimentoId = null);

/// <summary>As confirmações de um dia: os horários e os números do topo.</summary>
/// <param name="EnvioLigado">A clínica ligou a confirmação automática e o servidor não está desligado.</param>
public sealed record ConfirmacoesDoDia(DateOnly Data, bool Ligada, ModoDoEnvioDeWhatsApp Modo, IReadOnlyList<ConfirmacaoDoHorario> Itens, int? SemFiltro = null)
{
    /// <summary>Quantos horários o dia tem sem filtro (para "12 de 33").</summary>
    public int Total => SemFiltro ?? Itens.Count;

    public bool EnvioLigado => Ligada && Modo != ModoDoEnvioDeWhatsApp.Desligado;

    public int Quantos(GrupoDaConfirmacao grupo) => Itens.Count(i => RegrasDaConfirmacao.Grupo(i.Estado) == grupo);

    public (int Confirmados, int Total) Progresso => RegrasDaConfirmacao.Progresso(Itens.Select(i => i.SituacaoDoAgendamento));
}

/// <summary>O selo no agendamento (agenda, fila do dia): o texto É o estado; o tom é do Selo (sucesso, atencao, erro, info, "").</summary>
/// <param name="PedidoId">Há um pedido do paciente aberto (remarcar, cancelar): o selo leva até ele.</param>
/// <param name="Marca">A marca curta do cartão da agenda ("Confirmou", "Pediu para remarcar", "Aguardando confirmação", "Não recebeu");
/// nula quando não há o que marcar (pedido já resolvido, só em arquivo). Vem do mesmo motor do selo: uma verdade só.</param>
/// <param name="TomDaMarca">O tom da marca (sucesso, atencao, erro, ""): pedido aberto em atenção, para saltar aos olhos.</param>
public sealed record SeloDoWhatsApp(string Texto, string Tom, string? Apoio, Guid? PedidoId = null, string? Marca = null, string TomDaMarca = "")
{
    /// <summary>O que o médico vê (só leitura): confirmou ou pediu para remarcar/cancelar. O resto é trabalho da recepção.</summary>
    public bool InteressaAoMedico => PedidoId is not null || TomDaMarca == "sucesso";
}

/// <summary>O pedido aberto de um horário (para marcar o bloco da agenda).</summary>
public sealed record PedidoAbertoDoHorario(Guid PedidoId, RespostaDoPaciente Pedido);

/// <summary>O pedido encerrado. <paramref name="VagaAberta"/>: o horário que vagou (cancelado agora), para oferecer a quem espera.</summary>
public sealed record PedidoResolvido(DesfechoDoPedido Desfecho, VagaPedida? VagaAberta);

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

    /// <summary>Recepcao.Ver: as que pedem ação primeiro (pedidos, depois leituras), depois as dos últimos 7 dias.</summary>
    Task<IReadOnlyList<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Ver: as mesmas, com o filtro (tipo de pedido, profissional, recebido em) e a contagem com e sem ele.</summary>
    Task<ListaFiltrada<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(FiltroDosPedidos filtro, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar: a recepção leu e resolveu (texto livre, resposta a horário que mudou, resposta à oferta de vaga).</summary>
    Task<Resultado> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Agendar: fecha o pedido de remarcar ou cancelar. <see cref="DesfechoDoPedido.HorarioCancelado"/> cancela o horário
    /// (motivo "o paciente pediu pelo WhatsApp") e devolve a vaga; <see cref="DesfechoDoPedido.Mantido"/> deixa como está;
    /// <see cref="DesfechoDoPedido.HorarioRemarcado"/> só fecha o que a agenda já remarcou (remarcar na agenda fecha sozinho).
    /// Tudo num salvamento, com a trilha; o segundo clique é recusado ("já resolvido").
    /// </summary>
    Task<Resultado<PedidoResolvido>> ResolverPedidoAsync(Guid mensagemRecebidaId, DesfechoDoPedido desfecho, CancellationToken ct = default);

    /// <summary>Recepcao.Ver ou Recepcao.VerPropriaAgenda: os pedidos abertos dos horários (o bloco da agenda mostra o selo).</summary>
    Task<IReadOnlyDictionary<Guid, PedidoAbertoDoHorario>> PedidosAbertosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default);

    /// <summary>Recepcao.Ver: os horários de um dia e a confirmação por WhatsApp de cada um.</summary>
    Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver: as confirmações do dia com o filtro (profissional, convênio, tipo, grupo). <see cref="ConfirmacoesDoDia.Total"/>
    /// diz quantos horários o dia tem sem filtro.
    /// </summary>
    Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, FiltroDasConfirmacoes filtro, CancellationToken ct = default);

    /// <summary>Recepcao.Ver ou Recepcao.VerPropriaAgenda: o selo de cada agendamento que tem mensagem.</summary>
    Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default);

    /// <summary>Quantas mensagens de paciente pedem ação (o sino). Zero para quem não tem Recepcao.Ver.</summary>
    Task<int> PendentesAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Agendar: oferece por WhatsApp um horário que abriu a quem está na lista de espera.</summary>
    Task<Resultado<OfertaFeita>> OferecerVagaAsync(OfertaDeVagaPorWhatsApp oferta, CancellationToken ct = default);

    /// <summary>"Avisar" / "Lembrar de novo" da Rodada do dia: a confirmação deste horário agora, à mão (um lembrete no máximo).</summary>
    Task<Resultado<OfertaFeita>> AvisarAgoraAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// Regras da Meta (opt-in): o paciente disse à recepção que aceita mensagens pelo WhatsApp. Grava o consentimento com a data, quem
    /// registrou e a origem (obrigatória), sem mexer nos outros canais. Atalho da Rodada do dia para os pacientes antigos.
    /// </summary>
    Task<Resultado> RegistrarConsentimentoAsync(Guid pacienteId, string? origem, CancellationToken ct = default);
}
