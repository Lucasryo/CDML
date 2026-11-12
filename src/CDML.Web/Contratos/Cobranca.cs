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
    IReadOnlyList<PendenciaDaRegua> Pendencias, IReadOnlyList<EtapaDaRegua> Etapas, IReadOnlyList<string> Variaveis);

/// <summary>Uma pendência da régua para o aviso no topo de todas as abas: texto pronto, tom ("atencao" quando nada sai ao paciente, "info" quando só limita) e o atalho.</summary>
public sealed record PendenciaDaRegua(string Texto, string Tom, string? Acao, string? Href);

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
/// <param name="Telefone">Já mascarado para a tela ("(00) 9••••-4821"); o número inteiro só vai no link.</param>
/// <param name="CanalTrocado">Por que a etapa virou WhatsApp (ex.: sem e-mail autorizado), quando virou.</param>
public sealed record TarefaDeWhatsApp(Guid Id, Guid DevedorId, DateOnly Data, string Devedor, string? Telefone, string? Link, string Mensagem, decimal Valor, int DiasEmAtraso, string Etapa,
    string? CanalTrocado = null);

/// <summary>Os motivos do "Não consegui". O último tira a pessoa de todas as mensagens da régua.</summary>
public static class MotivosDeNaoConseguiu
{
    public const string PediuParaNaoReceber = "Pediu para não receber (PARAR)";

    public static readonly IReadOnlyList<string> Todos = ["Número não tem WhatsApp", "Número errado", "Sem resposta", PediuParaNaoReceber];
}

/// <summary>Um aviso para a equipe: etapa "ligar", tarefa manual (sem canal autorizado, pediu para parar, dados da clínica), promessa vencida ou convênio em atraso.</summary>
public sealed record AvisoDaRegua(Guid Id, DateOnly Data, Guid DevedorId, string Devedor, string Titulo, string Texto, decimal Valor, bool Convenio);

/// <summary>Um e-mail que não saiu: recusado pelo provedor ou sem confirmação (pode ter saído).</summary>
public sealed record EmailQueNaoSaiu(Guid Id, DateOnly Data, string Devedor, string Etapa, string Situacao, bool PodeTerSaido);

/// <param name="NaoConfigurados">Quantos ficaram registrados como "e-mail não configurado" e podem ser reenviados quando ele for ligado.</param>
/// <param name="SoEmArquivo">Quantos foram só gravados em arquivo (modo Arquivo, homologação): nada saiu ao paciente.</param>
/// <param name="EntregaDeVerdade">Falso no modo Arquivo: reenviar só gravaria outro arquivo.</param>
public sealed record EmailsQueNaoSairam(bool EmailConfigurado, int NaoConfigurados, IReadOnlyList<EmailQueNaoSaiu> Lista, int SoEmArquivo = 0, bool EntregaDeVerdade = true)
{
    /// <summary>Reenviar em lote faz sentido: o e-mail está ligado e entrega de verdade.</summary>
    public bool PodeReenviar => EmailConfigurado && EntregaDeVerdade;
}

/// <summary>As pausas que a tela registra além da promessa (que tem método próprio).</summary>
public enum MotivoDaPausaNaTela
{
    PedidoDoPaciente,
    Contestacao
}

/// <summary>Um envio no histórico. Situação e tom prontos do serviço; QuemMarcou = quem registrou a tarefa (não há responsável).</summary>
public sealed record EnvioRealizado(DateTimeOffset Quando, string Etapa, CanalDeCobranca Canal, string Situacao, string Tom, string? QuemMarcou, string? Detalhe);

public sealed record PausaNaTela(Guid Id, DateOnly Ate, string Motivo, string RegistradaPor, bool EmVigor);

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
    /// <summary>Com o motivo <see cref="MotivosDeNaoConseguiu.PediuParaNaoReceber"/>, registra também o pedido: a pessoa sai de todas as mensagens.</summary>
    Task<ResultadoDaAcao> MarcarNaoConseguiuAsync(Guid tarefaId, Guid devedorId, string? motivo, CancellationToken ct = default);
    Task<ResultadoDaAcao> RegistrarPromessaAsync(Guid devedorId, DateOnly? ate, string? observacao, CancellationToken ct = default);
    Task<ResultadoDaAcao> RegistrarPausaAsync(Guid devedorId, MotivoDaPausaNaTela motivo, DateOnly? ate, string? observacao, CancellationToken ct = default);
    Task<ResultadoDaAcao> EncerrarPausaAsync(Guid pausaId, CancellationToken ct = default);
    /// <summary>Verdadeiro registra o pedido para não receber mensagens; falso o retira.</summary>
    Task<ResultadoDaAcao> NaoQuerReceberAsync(Guid devedorId, bool naoQuer, CancellationToken ct = default);
    Task<HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default);
    Task<IReadOnlyList<AvisoDaRegua>> AvisosAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> ResolverAvisoAsync(Guid avisoId, CancellationToken ct = default);
    Task<EmailsQueNaoSairam> EmailsAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> ReenviarEmailAsync(Guid envioId, CancellationToken ct = default);
    Task<ResultadoDaAcao> ReenviarNaoConfiguradosAsync(CancellationToken ct = default);
    /// <summary>Manda agora, fora da régua, a mensagem de uma etapa (e-mail ou WhatsApp) com tudo o que a pessoa deve.</summary>
    Task<ResultadoDaAcao> EnviarAgoraAsync(Guid devedorId, Guid? etapaId, CancellationToken ct = default);
}
