using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Crm;

namespace CDML.Aplicacao.Crm;

// A porta do CRM (IEnvioDeMensagemDoCrm, MensagemDoCrm, EnvioDoCrm) mora em PortaDoCrm.cs, igual nos dois ramos.

/// <summary>Um envio como a tela e o CRM o veem. <paramref name="Duplicado"/>: a chave já existia e nada foi enviado de novo.</summary>
public sealed record EnvioDoCrmNaTela(Guid Id, string ChaveDeIdempotencia, string Modelo, SituacaoDoEnvioDoCrm Situacao, bool Simulado, bool Duplicado,
    string? Motivo, DateTimeOffset EnfileiradoEm, Guid? AgendamentoId)
{
    public bool Incerto { get; init; }
    public string? IdNaMeta { get; init; }
    public string ParaMascarado { get; init; } = string.Empty;
    public string Texto { get; init; } = string.Empty;
    public int Tentativas { get; init; }
    public IntencaoDaResposta? Intencao { get; init; }
    public DateTimeOffset? EnviadoEm { get; init; }
    public DateTimeOffset? EntregueEm { get; init; }
    public DateTimeOffset? LidoEm { get; init; }
    public DateTimeOffset? RespondidoEm { get; init; }
    public DateTimeOffset? FalhouEm { get; init; }
}

// ───────────── A tela: modelos e fila de saída ─────────────

public sealed record ModeloDoCrmNaTela(Guid Id, string Nome, string Idioma, CategoriaDoModeloDoCrm Categoria, FinalidadeDoModeloDoCrm Finalidade, string Corpo,
    IReadOnlyList<string> Botoes, IReadOnlyList<string> Variaveis, bool Ativo, DateTimeOffset CriadoEm);

public sealed record ModeloDoCrmInformado(string Nome, string Idioma, CategoriaDoModeloDoCrm Categoria, FinalidadeDoModeloDoCrm Finalidade, string Corpo, string? Botoes);

/// <summary>O modo do envio, para a tela dizer a verdade: simulado até a API estar configurada e o recurso ligado.</summary>
/// <param name="Pendencias">O que falta para enviar de verdade, uma frase por item (sem segredo).</param>
public sealed record ModoDoCrm(bool Simulado, bool RecursoLigado, bool ApiConfigurada, IReadOnlyList<string> Pendencias);

public interface IServicoDoCrmNaTela
{
    Task<ModoDoCrm> ModoAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ModeloDoCrmNaTela>> ModelosAsync(CancellationToken ct = default);

    Task<Resultado<Guid>> SalvarModeloAsync(Guid? id, ModeloDoCrmInformado modelo, CancellationToken ct = default);

    Task<Resultado> DefinirAtivoAsync(Guid id, bool ativo, CancellationToken ct = default);

    /// <summary>Cria os modelos de confirmação e de lembrete de consulta que faltam (os textos sugeridos; a clínica ajusta).</summary>
    Task<Resultado<int>> CriarModelosSugeridosAsync(CancellationToken ct = default);

    /// <summary>Reenvio é sempre manual, com motivo: só o que falhou ou ficou sem resposta da Meta.</summary>
    Task<Resultado<EnvioDoCrmNaTela>> ReenviarAsync(Guid envioId, string motivo, CancellationToken ct = default);

    /// <summary>A situação do envio pela chave (a tela e o núcleo do CRM, para mostrar na linha do tempo).</summary>
    Task<EnvioDoCrmNaTela?> SituacaoAsync(string chaveDeIdempotencia, CancellationToken ct = default);

    /// <summary>A fila de saída, do mais novo ao mais antigo (até 200).</summary>
    Task<IReadOnlyList<EnvioDoCrmNaTela>> EnviosAsync(CancellationToken ct = default);

    /// <summary>O texto do modelo com valores de exemplo (fictícios), para conferir antes de cadastrar na Meta.</summary>
    string Previa(string corpo);
}

/// <summary>O envio do CRM quando ninguém registrou a Cloud API: nunca vai à rede (modo simulado).</summary>
public sealed class EnvioDoCrmSempreSimulado : CDML.Aplicacao.Portas.IEnvioDeTemplateDoWhatsApp
{
    public bool Real => false;

    public IReadOnlyList<string> Pendencias => ["O envio pela API oficial do WhatsApp não está configurado neste servidor."];

    public Task<CDML.Aplicacao.Portas.RespostaDoWhatsApp> EnviarAsync(CDML.Aplicacao.Portas.TemplateDoWhatsApp modelo, CancellationToken ct = default) =>
        Task.FromResult(new CDML.Aplicacao.Portas.RespostaDoWhatsApp(CDML.Aplicacao.Portas.DesfechoExterno.NaoConfigurado, null, "Modo simulado."));

    public Task<CDML.Aplicacao.Portas.RespostaDoWhatsApp> EnviarTextoAsync(string para, string texto, string chaveDeIdempotencia, CancellationToken ct = default) =>
        Task.FromResult(new CDML.Aplicacao.Portas.RespostaDoWhatsApp(CDML.Aplicacao.Portas.DesfechoExterno.NaoConfigurado, null, "Modo simulado."));
}

// ───────────── A caixa de conversas do CRM (dono, 21/11/2026) ─────────────

/// <summary>As abas da caixa de conversas.</summary>
public enum FiltroDasConversas
{
    Todas = 1,
    Minhas = 2,
    Encerradas = 3,
}

/// <summary>Uma linha da caixa. <paramref name="Situacao"/> é o selo ("Confirmado", "Aguardando paciente"…), com o tom do selo.</summary>
public sealed record ConversaNaLista(string Chave, Guid? PacienteId, string Nome, string TelefoneMascarado, string UltimaMensagem, bool UltimaDoPaciente,
    DateTimeOffset Quando, int NaoLidas, bool Aberta, string Situacao, string TomDaSituacao, string? Responsavel, bool Encerrada, Guid? ResponsavelId = null);

/// <summary>A lista da aba pedida, com as contagens de todas as abas (o número ao lado de "Conversas" é o de Todas).</summary>
public sealed record CaixaDeConversas(IReadOnlyList<ConversaNaLista> Conversas, int Todas, int Minhas, int Encerradas, int NaoLidas);

/// <param name="Origem">O nome humano do modelo, quando foi mensagem automática ("Confirmação da consulta"); nulo no texto escrito.</param>
public sealed record MensagemNaConversa(Guid Id, bool DoPaciente, string Texto, DateTimeOffset Quando, string? Situacao, bool Falhou, string? Origem);

/// <summary>Um horário do paciente na ficha ao lado da conversa, com o que a recepção pode fazer (as mesmas ações da agenda).</summary>
public sealed record HorarioNaConversa(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, string Tipo, string Situacao, bool Aberto, bool Confirmado);

/// <summary>
/// "Do sistema da clínica": o acompanhamento (o último atendimento e há quantos dias), os dados do paciente que a recepção confere
/// (sem dado clínico), o que está pendente e os próximos horários. Documento e carteirinha só com o final.
/// </summary>
public sealed record FichaDaConversa(Guid PacienteId, string Nome, int? Idade, DateOnly? Nascimento, string TelefoneMascarado, string? Convenio,
    string? FinalDaCarteirinha, string? FinalDoDocumento, bool MensagensLiberadas, string? UltimoAtendimento, DateOnly? UltimaSessao, int? DiasSemVir,
    int Sessoes, IReadOnlyList<string> ParaResolver, IReadOnlyList<HorarioNaConversa> Horarios);

/// <param name="Fila">"Agendamento" quando a conversa nasceu da confirmação ou da oferta de horário; "Relacionamento" no resto.</param>
public sealed record ConversaAberta(string Chave, Guid? PacienteId, string Nome, string TelefoneMascarado, IReadOnlyList<MensagemNaConversa> Mensagens,
    DateTimeOffset? JanelaAte, bool Consentiu, bool Simulado, IReadOnlyList<ModeloDoCrmNaTela> Modelos, string Fila, string? Responsavel,
    Guid? ResponsavelId, bool Encerrada, string Situacao, string TomDaSituacao, FichaDaConversa? Ficha);

/// <summary>Uma pessoa da equipe para transferir a conversa.</summary>
public sealed record PessoaDaEquipe(Guid Id, string Nome);

/// <summary>A caixa de conversas do WhatsApp (Recepção › Conversas). Ver: Recepcao.Ver; responder, assumir, transferir e encerrar: Recepcao.Agendar.</summary>
public interface IConversasDoCrm
{
    Task<CaixaDeConversas> ConversasAsync(string? busca, FiltroDasConversas filtro, bool soNaoLidas, CancellationToken ct = default);

    Task<ConversaAberta?> ConversaAsync(string chave, CancellationToken ct = default);

    Task<Resultado> MarcarLidaAsync(string chave, CancellationToken ct = default);

    Task<Resultado<EnvioDoCrmNaTela>> ResponderAsync(string chave, string texto, CancellationToken ct = default);

    Task<Resultado<EnvioDoCrmNaTela>> ResponderComModeloAsync(string chave, Guid modeloId, IReadOnlyDictionary<string, string> variaveis, CancellationToken ct = default);

    Task<Resultado> AssumirAsync(string chave, CancellationToken ct = default);

    Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken ct = default);

    Task<Resultado> TransferirAsync(string chave, Guid usuarioId, CancellationToken ct = default);

    Task<Resultado> EncerrarAsync(string chave, CancellationToken ct = default);

    /// <summary>O resumo da conversa em frases, montado dos dados (sem IA): o que foi mandado, o que o paciente respondeu, o que falta.</summary>
    Task<IReadOnlyList<string>> ResumoAsync(string chave, CancellationToken ct = default);
}
