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
}
