namespace CDML.Web.Contratos;

/// <summary>O próximo passo sugerido pelo sistema (um só), com a ação que resolve.</summary>
public sealed record ProximoPasso(string Texto, string? Apoio, string? Acao, string? Href);

/// <summary>Recebido no mês, dia a dia, contra o previsto pelos vencimentos.</summary>
/// <param name="RealizadoAcumulado">Um valor por dia até hoje.</param>
/// <param name="PrevistoAcumulado">Um valor por dia até o fim do mês.</param>
public sealed record RecebidoNoMes(decimal Recebido, decimal Previsto, decimal PrevistoAteHoje,
    IReadOnlyList<decimal> RealizadoAcumulado, IReadOnlyList<decimal> PrevistoAcumulado,
    decimal Entradas, decimal Saidas, decimal ResultadoDeCaixa);

/// <summary>Quanto há a receber de cada origem (convênio, particular…), com o vencido.</summary>
public sealed record AReceberPorOrigem(string Nome, decimal Valor, bool TemVencido);

public sealed record IndicadoresDoPainel(
    decimal AReceberVencido, int TitulosVencidos, DateOnly? VencidoMaisAntigo,
    decimal APagarHoje, int ContasHoje,
    decimal SaldoNasContas, DateOnly? ExtratoConferidoAte,
    decimal AReceberHoje, int TitulosHoje,
    decimal PacientesEmAberto = 0m, int ContasDePacientes = 0);

/// <summary>Tudo o que o painel desenha, lido de uma vez. Sem movimento nenhum = <see cref="SemMovimento"/>.</summary>
public sealed record PainelDoFinanceiro(
    bool SemMovimento,
    IndicadoresDoPainel Indicadores,
    ProximoPasso? ProximoPasso,
    IReadOnlyList<Pendencia> Pendencias,
    RecebidoNoMes Recebido,
    IReadOnlyList<AReceberPorOrigem> PorOrigem,
    IReadOnlyList<TrechoNotado>? Notou = null);

/// <summary>Um pedaço da frase de "O sistema notou"; <see cref="Destaque"/> marca o número realçado. A frase vem pronta do motor
/// (RegraDoDestaqueDoDia): a tela só desenha, e sem frase não mostra o bloco.</summary>
public sealed record TrechoNotado(string Texto, bool Destaque);

/// <summary>Leitura do painel do financeiro. Dono do contrato real: motor financeiro.</summary>
public interface IPainelFinanceiro
{
    Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>v117: a leitura do sino (a cada moldura): sem os alertas do dinheiro, que só o "Precisa de você" do Início lê.</summary>
    Task<PainelDoFinanceiro> LerParaOSinoAsync(int ano, int mes, CancellationToken ct = default) => LerAsync(ano, mes, ct);
}
