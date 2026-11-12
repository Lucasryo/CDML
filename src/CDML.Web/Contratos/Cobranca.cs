namespace CDML.Web.Contratos;

/// <summary>Por onde a etapa cobra. Tarefa de WhatsApp = a equipe envia do celular da clínica; aviso interno = só para a equipe.</summary>
public enum CanalDeCobranca
{
    Email,
    TarefaDeWhatsApp,
    AvisoInterno
}

/// <summary>Uma etapa da régua, com o modelo da mensagem DENTRO dela (não há biblioteca de modelos).</summary>
/// <param name="Quando">Pronto do serviço: "3 dias antes do vencimento", "no vencimento", "5 dias depois".</param>
/// <param name="AvisosDeTom">O que a prévia acusa no texto (tom agressivo, caixa alta).</param>
public sealed record EtapaDaRegua(Guid Id, string Nome, int Dias, string Quando, CanalDeCobranca Canal, bool Ligada, string Assunto, string Texto, IReadOnlyList<string> AvisosDeTom);

/// <summary>
/// A régua inteira: ligada ou não (nasce desligada), a janela de envio (só dia útil), o limite por devedor e as
/// pendências que impedem mensagem ao paciente (ex.: dados da clínica para o CDC art. 42-A). Tudo pronto do serviço.
/// </summary>
public sealed record ConfiguracaoDaReguaNaTela(bool Ligada, TimeOnly Inicio, TimeOnly Fim, int MaximoPorSemana, bool EmailConfigurado,
    IReadOnlyList<string> Pendencias, IReadOnlyList<EtapaDaRegua> Etapas, IReadOnlyList<string> Variaveis);

/// <summary>O texto da etapa com as variáveis trocadas por um devedor de exemplo, e o que está errado ou soa mal nele.</summary>
public sealed record PreviaDaEtapa(string Assunto, string Texto, IReadOnlyList<string> Erros, IReadOnlyList<string> AvisosDeTom);

public sealed record ComandoDeEtapa(Guid? Id, string? Nome, int? Dias, CanalDeCobranca? Canal, string? Assunto, string? Texto);

/// <summary>Uma faixa de atraso. As faixas são configuração do gestor (padrão 1–5, 6–15, 16–30, 31–60, acima de 60); a tela só lê.</summary>
public sealed record FaixaDeAtraso(string Faixa, int Devedores, int Parcelas, decimal Valor);

/// <summary>Um devedor em atraso, com a pausa (promessa, pedido, contestação) e a próxima etapa prevista.</summary>
public sealed record DevedorNaCobranca(Guid Id, string Nome, int Parcelas, decimal Valor, int DiasDeAtraso, string Faixa, DateOnly? PausadaAte, string? MotivoDaPausa,
    bool PediuParaNaoReceber, string? ProximaEtapa, DateOnly? ProximaEtapaEm);

public sealed record PainelDeInadimplencia(decimal Total, int QuantidadeDeDevedores, IReadOnlyList<FaixaDeAtraso> Faixas, IReadOnlyList<DevedorNaCobranca> Devedores);

/// <summary>Um envio previsto nos próximos dias (só dia útil, dentro da janela).</summary>
public sealed record EnvioPrevisto(DateOnly Data, Guid DevedorId, string Devedor, string Etapa, CanalDeCobranca Canal, decimal Valor, string? Observacao);

/// <summary>Uma parcela que venceria cobrança e não será cobrada, com o motivo (pausa, pediu para não receber, limite da semana…).</summary>
public sealed record ForaDaRegua(DateOnly Data, string Devedor, string Motivo);

public sealed record ProximosEnvios(bool ReguaLigada, IReadOnlyList<EnvioPrevisto> Envios, IReadOnlyList<ForaDaRegua> Fora);

/// <summary>Tarefa de WhatsApp: o sistema não envia; prepara a mensagem (e o link, quando há telefone) e a equipe envia.</summary>
public sealed record TarefaDeWhatsApp(Guid Id, Guid DevedorId, DateOnly Data, string Devedor, string? Telefone, string? Link, string Mensagem, decimal Valor, int DiasEmAtraso, string Etapa);

/// <summary>Um envio no histórico. Situação e tom prontos do serviço; QuemMarcou = quem registrou a tarefa (não há responsável).</summary>
public sealed record EnvioRealizado(DateTimeOffset Quando, string Etapa, CanalDeCobranca Canal, string Situacao, string Tom, string? QuemMarcou, string? Detalhe);

public sealed record PausaNaTela(DateOnly Ate, string Motivo, string RegistradaPor, bool EmVigor);

public sealed record HistoricoDoDevedor(Guid DevedorId, IReadOnlyList<EnvioRealizado> Envios, IReadOnlyList<PausaNaTela> Pausas, bool PediuParaNaoReceber);

public interface IReguaDeCobranca
{
    Task<ConfiguracaoDaReguaNaTela> ConfiguracaoAsync(CancellationToken ct = default);
    Task<PreviaDaEtapa> PreviaAsync(ComandoDeEtapa etapa, CancellationToken ct = default);
    Task<ResultadoDaAcao> LigarAsync(bool ligada, CancellationToken ct = default);
    Task<ResultadoDaAcao> DefinirHorarioAsync(TimeOnly? inicio, TimeOnly? fim, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarEtapaAsync(ComandoDeEtapa etapa, CancellationToken ct = default);
    Task<ResultadoDaAcao> LigarEtapaAsync(Guid etapaId, bool ligada, CancellationToken ct = default);
    Task<PainelDeInadimplencia> InadimplenciaAsync(CancellationToken ct = default);
    Task<ProximosEnvios> ProximosEnviosAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TarefaDeWhatsApp>> TarefasAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> MarcarEnviadaAsync(Guid tarefaId, CancellationToken ct = default);
    Task<ResultadoDaAcao> MarcarNaoConseguiuAsync(Guid tarefaId, string? motivo, CancellationToken ct = default);
    Task<ResultadoDaAcao> RegistrarPromessaAsync(Guid devedorId, DateOnly? ate, string? observacao, CancellationToken ct = default);
    Task<HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default);
}
