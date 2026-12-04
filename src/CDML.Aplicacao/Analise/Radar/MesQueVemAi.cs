using System.Globalization;

namespace CDML.Aplicacao.Analise.Radar;

/// <summary>Os limiares de "O mês que vem aí", num lugar só (v111). Mudar um número aqui muda a conta e a frase juntas.</summary>
public static class LimiaresDoMesQueVem
{
    /// <summary>Quantos dias à frente a previsão olha (de amanhã em diante).</summary>
    public const int Dias = 30;

    /// <summary>Quantas semanas para trás contam para saber de cada 100 marcados quantos vêm.</summary>
    public const int SemanasDeHistorico = 8;

    /// <summary>Com menos semanas válidas que isto, não há faixa: a conta considera que todos vêm e diz isso.</summary>
    public const int SemanasMinimas = 2;

    /// <summary>A semana só conta com pelo menos estes horários decididos (atendido ou falta); semana quase vazia distorce a taxa.</summary>
    public const int MinimoPorSemana = 5;
}

/// <summary>Uma semana do histórico: quantos vieram e quantos faltaram.</summary>
public sealed record SemanaDeComparecimento(int Atendidos, int Faltas);

/// <summary>
/// O que o banco diz sobre os próximos dias. <paramref name="ReceitaMarcada"/> é o valor de todos os horários marcados (se todos
/// vierem); <paramref name="AReceberDoParticular"/> é a parte do particular ainda não paga; <paramref name="ContasAReceber"/> já
/// vem sem as contas desses mesmos atendimentos (para não contar duas vezes); <paramref name="ContasAPagar"/> inclui as recorrentes.
/// </summary>
public sealed record FatosDoMesQueVem(DateOnly Hoje, int Horarios, int SemPreco, decimal ReceitaMarcada, decimal AReceberDoParticular, decimal ReceitaDeConvenio,
    IReadOnlyList<SemanaDeComparecimento> Semanas, decimal ContasAReceber, decimal ContasAPagar, decimal VencidoAReceber, decimal SaldoHoje);

/// <summary>De cada 100 marcados, quantos vêm (0 a 1): a pior semana, o conjunto e a melhor semana do histórico.</summary>
public sealed record ComparecimentoHistorico(decimal Menor, decimal Provavel, decimal Maior, int Semanas);

/// <summary>Uma faixa provável, nunca um número só.</summary>
public sealed record FaixaProvavel(decimal Menor, decimal Provavel, decimal Maior);

/// <summary>"O mês que vem aí": a receita e o caixa dos próximos dias, em faixa, com as frases que explicam.</summary>
public sealed record MesQueVemAi(DateOnly De, DateOnly Ate, FatosDoMesQueVem Fatos, ComparecimentoHistorico? Comparecimento, FaixaProvavel Receita, FaixaProvavel Entradas,
    decimal Saidas, FaixaProvavel SaldoNoFim, IReadOnlyList<string> Frases);

/// <summary>A leitura de "O mês que vem aí". Só para quem vê o financeiro.</summary>
public interface IMesQueVemAi
{
    Task<MesQueVemAi> DosProximosDiasAsync(CancellationToken ct = default);
}

/// <summary>
/// As regras de "O mês que vem aí" (v111), sem banco: horários já marcados × preço × de cada 100 marcados quantos vêm, mais as
/// contas a receber e a pagar previstas. Regra fixa e histórico da própria clínica; nenhum modelo, nenhum serviço de fora.
/// </summary>
public static class RegrasDoMesQueVem
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static ComparecimentoHistorico? Comparecimento(IReadOnlyList<SemanaDeComparecimento> semanas)
    {
        ArgumentNullException.ThrowIfNull(semanas);
        var validas = semanas.Where(s => s.Atendidos + s.Faltas >= LimiaresDoMesQueVem.MinimoPorSemana).ToList();
        if (validas.Count < LimiaresDoMesQueVem.SemanasMinimas) return null;
        static decimal Taxa(SemanaDeComparecimento s) => s.Atendidos / (decimal)(s.Atendidos + s.Faltas);
        var geral = validas.Sum(s => s.Atendidos) / (decimal)validas.Sum(s => s.Atendidos + s.Faltas);
        return new ComparecimentoHistorico(validas.Min(Taxa), geral, validas.Max(Taxa), validas.Count);
    }

    public static MesQueVemAi Montar(FatosDoMesQueVem f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var c = Comparecimento(f.Semanas);
        var (menor, provavel, maior) = c is null ? (1m, 1m, 1m) : (c.Menor, c.Provavel, c.Maior);
        FaixaProvavel Faixa(decimal queDepende, decimal certo) => new(Centavos(queDepende * menor) + certo, Centavos(queDepende * provavel) + certo, Centavos(queDepende * maior) + certo);
        var receita = Faixa(f.ReceitaMarcada, 0m);
        var entradas = Faixa(f.AReceberDoParticular, f.ContasAReceber);
        var saldo = new FaixaProvavel(f.SaldoHoje + entradas.Menor - f.ContasAPagar, f.SaldoHoje + entradas.Provavel - f.ContasAPagar, f.SaldoHoje + entradas.Maior - f.ContasAPagar);
        var de = f.Hoje.AddDays(1);
        var ate = f.Hoje.AddDays(LimiaresDoMesQueVem.Dias);
        return new MesQueVemAi(de, ate, f, c, receita, entradas, f.ContasAPagar, saldo, Frases(f, de, ate, c, receita, entradas, saldo));
    }

    private static List<string> Frases(FatosDoMesQueVem f, DateOnly de, DateOnly ate, ComparecimentoHistorico? c, FaixaProvavel receita, FaixaProvavel entradas, FaixaProvavel saldo)
    {
        var periodo = $"de {Data(de)} a {Data(ate)}";
        var frases = new List<string>();
        if (f.Horarios == 0)
        {
            frases.Add($"Não há horário marcado nos próximos {LimiaresDoMesQueVem.Dias} dias ({periodo}).");
        }
        else
        {
            var semPreco = f.SemPreco > 0 ? $" {(f.SemPreco == 1 ? "1 está sem preço e ficou" : $"{f.SemPreco} estão sem preço e ficaram")} fora do valor." : string.Empty;
            frases.Add($"Nos próximos {LimiaresDoMesQueVem.Dias} dias ({periodo}) há {(f.Horarios == 1 ? "1 horário marcado, que soma" : $"{f.Horarios.ToString(PtBr)} horários marcados, que somam")} {Reais(f.ReceitaMarcada)} se todos vierem.{semPreco}");
            frases.Add(c is null
                ? $"Ainda não há {LimiaresDoMesQueVem.SemanasMinimas} semanas de histórico de faltas: a conta considera que todos vêm, e o valor real tende a ser menor."
                : $"Nas últimas {c.Semanas} semanas com movimento, de cada 100 marcados vieram {Cem(c.Provavel)} (a pior semana teve {Cem(c.Menor)}, a melhor {Cem(c.Maior)}). Por isso a receita provável é {Reais(receita.Provavel)}, entre {Reais(receita.Menor)} e {Reais(receita.Maior)}.");
        }

        frases.Add($"Devem entrar no caixa {EmFaixa(entradas)}: a parte do particular ainda não paga e {Reais(f.ContasAReceber)} de contas a receber.");
        if (f.ReceitaDeConvenio > 0m) frases.Add($"Os {Reais(f.ReceitaDeConvenio)} de convênio não entram no caixa destes {LimiaresDoMesQueVem.Dias} dias: o convênio paga depois.");
        frases.Add($"Devem sair {Reais(f.ContasAPagar)} em contas a pagar, com as que se repetem todo mês.");
        frases.Add($"Com o saldo de hoje, {Reais(f.SaldoHoje)}, o caixa deve chegar a {Data(ate)} com {EmFaixa(saldo)}.");
        if (saldo.Menor < 0m) frases.Add("Na pior semana do histórico o caixa fica negativo: confira as contas a pagar do período.");
        if (f.VencidoAReceber > 0m) frases.Add($"Há {Reais(f.VencidoAReceber)} a receber já vencidos, que não entram na conta: dinheiro atrasado não é dinheiro certo.");
        frases.Add("Só entra o que já está marcado e lançado: horário que ainda vai ser marcado não conta.");
        return frases;
    }

    private static string EmFaixa(FaixaProvavel x) => x.Menor == x.Maior ? Reais(x.Provavel) : $"{Reais(x.Provavel)} (entre {Reais(x.Menor)} e {Reais(x.Maior)})";

    private static decimal Centavos(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static string Reais(decimal v) => (v < 0m ? "-R$ " : "R$ ") + Math.Abs(v).ToString("N2", PtBr);

    private static string Cem(decimal taxa) => Math.Round(taxa * 100m, 0, MidpointRounding.AwayFromZero).ToString("0", PtBr);

    private static string Data(DateOnly d) => d.ToString("dd/MM", CultureInfo.InvariantCulture);
}
