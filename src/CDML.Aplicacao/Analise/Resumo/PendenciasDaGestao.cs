using System.Globalization;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;

namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>
/// v115: o que pede ação fora do financeiro e entra em "Precisa de você" do Início, junto das pendências do painel: a glosa com prazo de
/// recurso vencendo ou vencido (a mesma regra do contador de Glosas no menu, <see cref="ResumoDasGlosas.PedemAcao"/>) e o repasse do mês
/// que acabou ainda sem fechamento (o "A fechar" da tela Repasses, <see cref="IServicoDeRepasses.ResumirAsync"/>). Nenhuma regra nova:
/// aqui só se escreve a linha da fila.
/// </summary>
public static class RegrasDasPendenciasDaGestao
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// As glosas na vez da clínica (sem recurso ou em preparo) com o prazo vencido ou vencendo: uma linha, com a quantidade, a glosa em
    /// aberto e o prazo mais perto. Nenhuma: nulo.
    /// </summary>
    public static Pendencia? DeGlosas(IEnumerable<LinhaDeGlosa> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var perto = linhas.Where(l => l.ParaAgir && l.PedeAcao).ToList();
        if (perto.Count == 0) return null;
        var vencidas = perto.Count(l => l.PrazoVencido);
        var proximo = perto.Where(l => !l.PrazoVencido).Min(l => l.PrazoDoRecurso);
        var apoio = proximo is { } p
            ? $"O prazo mais perto vence em {p.ToString("dd/MM", CultureInfo.InvariantCulture)}" + (vencidas > 0 ? $"; {Plural.Contagem(vencidas, "já venceu", "já venceram")}" : string.Empty)
            : vencidas == 1 ? "O prazo de recurso já venceu" : "Os prazos de recurso já venceram";
        var titulo = Plural.Palavra(perto.Count, "Glosa com prazo de recurso", "Glosas com prazo de recurso");
        return new Pendencia(TiposDePendencia.GlosasComPrazo, "Glosas", $"{Plural.Contagem(perto.Count, "glosa", "glosas")} com prazo de recurso vencendo ou vencido.",
            perto.Sum(l => l.GlosaEmAberto), perto.Min(l => l.PrazoDoRecurso), "Recorrer", null, perto.Count, titulo, apoio);
    }

    /// <summary>O repasse da competência que já pode ser fechada com valor a fechar: uma linha. Nada a fechar: nulo.</summary>
    public static Pendencia? DeRepasses(ResumoDosRepasses repasses)
    {
        ArgumentNullException.ThrowIfNull(repasses);
        if (repasses.AFechar <= 0m) return null;
        var mes = PtBr.DateTimeFormat.GetMonthName(repasses.Mes);
        var fim = new DateOnly(repasses.Ano, repasses.Mes, 1).AddMonths(1).AddDays(-1);
        var quem = Plural.Contagem(repasses.ProfissionaisAFechar, "profissional", "profissionais");
        return new Pendencia(TiposDePendencia.RepassesAFechar, "Repasses", $"Os repasses de {mes} ainda não foram fechados ({quem}).", repasses.AFechar, fim, "Fechar", null,
            repasses.ProfissionaisAFechar, $"Repasses de {mes} a fechar", $"{quem} sem fechamento");
    }
}

/// <summary>As pendências de fora do financeiro que entram em "Precisa de você" (<see cref="RegrasDasPendenciasDaGestao"/>).</summary>
public interface IPendenciasDaGestao
{
    Task<IReadOnlyList<Pendencia>> ListarAsync(CancellationToken ct = default);
}

/// <summary>
/// Lê, em sequência, a fila de Glosas (só para quem vê o faturamento) e o resumo dos Repasses do mês que acabou (para quem vê o
/// financeiro). Quem não vê uma das duas não recebe a linha dela.
/// </summary>
public sealed class ServicoDasPendenciasDaGestao(IUsuarioAtual usuario, IRelogio relogio, IConsultasDoFaturamento? faturamento = null, IServicoDeRepasses? repasses = null)
    : IPendenciasDaGestao
{
    public async Task<IReadOnlyList<Pendencia>> ListarAsync(CancellationToken ct = default)
    {
        var lista = new List<Pendencia>();
        if (faturamento is not null && usuario.Pode(PermissoesDoFaturamento.Ver)
            && RegrasDasPendenciasDaGestao.DeGlosas((await faturamento.ListarGlosasAsync(ct).ConfigureAwait(false)).Itens) is { } glosas)
        {
            lista.Add(glosas);
        }

        var anterior = relogio.Hoje.AddMonths(-1);
        if (repasses is not null && usuario.Pode(PermissoesDoFinanceiro.Ver)
            && await repasses.PodeTerAFecharAsync(anterior.Year, anterior.Month, ct).ConfigureAwait(false)
            && RegrasDasPendenciasDaGestao.DeRepasses(await repasses.ResumirAsync(anterior.Year, anterior.Month, ct).ConfigureAwait(false)) is { } repasse)
        {
            lista.Add(repasse);
        }

        return lista;
    }
}
