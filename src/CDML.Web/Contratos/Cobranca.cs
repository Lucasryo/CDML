namespace CDML.Web.Contratos;

public enum CanalDeCobranca
{
    Email,
    TarefaDeWhatsApp
}

/// <summary>Uma etapa da régua: quantos dias antes (negativo) ou depois (positivo) do vencimento, por qual canal, com qual modelo.</summary>
public sealed record EtapaDaRegua(Guid Id, int DiasDoVencimento, CanalDeCobranca Canal, Guid ModeloId, string NomeDoModelo, bool Ativa);

public sealed record ModeloDeMensagem(Guid Id, string Nome, string? Assunto, string Corpo, IReadOnlyList<string> Variaveis);

/// <summary>Uma faixa de atraso. As faixas são configuração do gestor (padrão: 1–5, 6–15, 16–30, 31–60, acima de 60 dias); a tela só lê.</summary>
public sealed record FaixaDeAtraso(string Faixa, int Devedores, int Titulos, decimal Valor);

public sealed record EnvioPrevisto(DateOnly Data, string Devedor, string Etapa, CanalDeCobranca Canal, decimal Valor, bool SemContato);

public enum EstadoDaTarefa
{
    Pendente,
    Feita
}

/// <summary>Tarefa de WhatsApp: o sistema não envia; prepara a mensagem e a pessoa envia do celular da clínica.</summary>
public sealed record TarefaDeWhatsApp(Guid Id, DateOnly Data, string Devedor, string? Telefone, string Mensagem, decimal Valor, EstadoDaTarefa Estado);

public enum DesfechoDoEnvio
{
    Enviado,
    Recusado,
    NaoSeSabe,
    TarefaFeita,
    TarefaPendente
}

public sealed record EnvioRealizado(DateTimeOffset Quando, string Etapa, CanalDeCobranca Canal, DesfechoDoEnvio Desfecho, string? Detalhe);

public sealed record DevedorNaCobranca(Guid Id, string Nome, int Titulos, decimal Valor, int DiasDeAtraso);

public sealed record HistoricoDoDevedor(DevedorNaCobranca Devedor, IReadOnlyList<EnvioRealizado> Envios);

public sealed record PainelDaCobranca(IReadOnlyList<FaixaDeAtraso> Faixas, decimal TotalVencido, IReadOnlyList<EnvioPrevisto> Proximos,
    IReadOnlyList<TarefaDeWhatsApp> Tarefas, IReadOnlyList<DevedorNaCobranca> Devedores, bool EmailConfigurado);

public sealed record ComandoDeEtapa(Guid? Id, int? DiasDoVencimento, CanalDeCobranca? Canal, Guid? ModeloId, bool Ativa);

public interface IReguaDeCobranca
{
    Task<PainelDaCobranca> LerAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EtapaDaRegua>> EtapasAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ModeloDeMensagem>> ModelosAsync(CancellationToken ct = default);
    /// <summary>O modelo com as variáveis trocadas por um devedor de exemplo (a regra de troca é da régua).</summary>
    string Previa(ModeloDeMensagem modelo);
    Task<ResultadoDaAcao> SalvarEtapaAsync(ComandoDeEtapa comando, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarModeloAsync(ModeloDeMensagem modelo, CancellationToken ct = default);
    Task<ResultadoDaAcao> MarcarTarefaFeitaAsync(Guid tarefaId, CancellationToken ct = default);
    Task<HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default);
}
