using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Crm;

namespace CDML.Aplicacao.Crm;

// ───────────── A porta do CRM (contrato combinado com a Clínica CDML, madrugada de 21/11/2026) ─────────────

/// <summary>O pedido de envio: um modelo aprovado, para um telefone, com as variáveis nomeadas (sem dado de saúde).</summary>
/// <param name="ChaveDeIdempotencia">A mesma chave é o mesmo envio. Confirmação: "crm:confirmacao:{agendamentoId:N}".</param>
/// <param name="Modelo">O nome do modelo cadastrado em Configuração › Modelos do WhatsApp (igual ao da Meta).</param>
public sealed record PedidoDoCrm(string ChaveDeIdempotencia, string Modelo, Guid? PacienteId, string Telefone,
    IReadOnlyDictionary<string, string> Variaveis, Guid? AgendamentoId = null);

/// <summary>Um envio como a tela e o CRM o veem. <paramref name="Duplicado"/>: a chave já existia e nada foi enviado de novo.</summary>
public sealed record EnvioDoCrmNaTela(Guid Id, string ChaveDeIdempotencia, string Modelo, SituacaoDoEnvioDoCrm Situacao, bool Simulado, bool Duplicado,
    string? Motivo, DateTimeOffset EnfileiradoEm, Guid? AgendamentoId)
{
    public bool Incerto { get; init; }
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

/// <summary>
/// Saída do CRM pelo WhatsApp (modelos aprovados). Idempotente pela chave; nunca repete sozinho; reenvio só manual, com motivo.
/// Sem a API configurada ou com o recurso "crm-whatsapp" desligado, nada vai à rede (modo simulado).
/// </summary>
public interface IEnvioDeMensagemDoCrm
{
    Task<Resultado<EnvioDoCrmNaTela>> EnfileirarAsync(PedidoDoCrm pedido, CancellationToken ct = default);

    Task<EnvioDoCrmNaTela?> SituacaoAsync(string chaveDeIdempotencia, CancellationToken ct = default);

    Task<Resultado<EnvioDoCrmNaTela>> ReenviarAsync(Guid envioId, string motivo, CancellationToken ct = default);
}

/// <summary>A resposta do paciente a um envio do CRM, como o webhook entendeu.</summary>
public sealed record RespostaDoPacienteNoCrm(Guid EnvioId, string ChaveDeIdempotencia, Guid? PacienteId, Guid? AgendamentoId,
    IntencaoDaResposta Intencao, string TextoOriginal, DateTimeOffset Quando);

/// <summary>
/// Entrada do CRM: o webhook chama quando o paciente responde a um envio do CRM. A Clínica CDML implementa (confirma o horário
/// na agenda, abre a tarefa de remarcar); o padrão registrado aqui não faz nada.
/// </summary>
public interface IRespostaDoCrm
{
    Task ReceberAsync(RespostaDoPacienteNoCrm resposta, CancellationToken ct = default);
}

/// <summary>O padrão até o núcleo do CRM registrar o seu: a resposta já fica no envio e na trilha; nada mais acontece.</summary>
public sealed class RespostaDoCrmQueNaoFazNada : IRespostaDoCrm
{
    public Task ReceberAsync(RespostaDoPacienteNoCrm resposta, CancellationToken ct = default) => Task.CompletedTask;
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

    /// <summary>A fila de saída, do mais novo ao mais antigo (até 200).</summary>
    Task<IReadOnlyList<EnvioDoCrmNaTela>> EnviosAsync(CancellationToken ct = default);

    /// <summary>O texto do modelo com valores de exemplo (fictícios), para conferir antes de cadastrar na Meta.</summary>
    string Previa(string corpo);
}
