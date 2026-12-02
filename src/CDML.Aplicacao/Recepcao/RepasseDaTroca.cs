using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v101 (Chefe, 02/12/2026): o repasse depois da troca do atendimento e da devolução, num lugar só.
/// <list type="bullet">
/// <item>Repasse fechado é fechado: a troca não refaz o recibo já repassado; a diferença (tipo novo menos o que foi pago ao
///   profissional) entra como ajuste no próximo repasse dele, com a linha "Ajuste da troca de dd/MM/aaaa".</item>
/// <item>A devolução ao paciente ligada ao atendimento abate o repasse percentual (o percentual é sobre o recebido menos o
///   devolvido), como ajuste no repasse ainda aberto. O valor fixo não muda com a devolução.</item>
/// </list>
/// O ajuste é o de sempre (<see cref="AjusteDeRepasse"/>): aparece na prévia do repasse, com o motivo, e a gestão pode cancelá-lo.
/// </summary>
public static class RepasseDaTroca
{
    /// <summary>A trilha que liga a saída da devolução ao ajuste que ela gerou (para o estorno da saída desfazer o ajuste).</summary>
    public const string AcaoDoAjusteDaDevolucao = "repasse.ajuste.devolucao";

    /// <summary>O primeiro mês, a partir de hoje, em que o repasse do profissional ainda não foi fechado.</summary>
    public static async Task<(int Ano, int Mes)> CompetenciaAbertaAsync(IDadosDoFinanceiro dados, Guid profissionalId, DateOnly hoje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var fechados = (await dados.ListarAsync(dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == profissionalId && f.EstornadoEm == null)
            .Select(f => new { f.Ano, f.Mes }), ct).ConfigureAwait(false)).Select(f => (f.Ano, f.Mes)).ToHashSet();
        var mes = new DateOnly(hoje.Year, hoje.Month, 1);
        while (fechados.Contains((mes.Year, mes.Month))) mes = mes.AddMonths(1);
        return (mes.Year, mes.Month);
    }

    /// <summary>A regra de repasse do particular para o atendimento com o tipo dado (nula: sem regra).</summary>
    public static async Task<RegraDeRepasse?> RegraAsync(IDadosDoFinanceiro dados, Agendamento a, TipoDeAgendamento natureza, string? codigo, Guid? tipoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        var prof = a.ProfissionalId;
        var regras = await dados.ListarAsync(dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == prof), ct).ConfigureAwait(false);
        return MotorDoRepasseParticular.EscolherRegra(regras, prof, natureza, codigo, a.Data, tipoId);
    }

    /// <summary>
    /// A diferença que a troca para o tipo dado deixa no que já foi repassado do atendimento (só a consulta: os procedimentos não
    /// mudam com o tipo). Nula: nada repassado ainda (o repasse aberto já segue o tipo novo) ou sem regra para o tipo novo.
    /// </summary>
    public static async Task<decimal?> DiferencaNoFechadoAsync(IDadosDoFinanceiro dados, Agendamento a, TipoDeAgendamento natureza, string? codigo, Guid? tipoId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        var id = a.Id;
        var fechados = await dados.ListarAsync(
            from item in dados.Ler<ItemDaProducaoNoFechamento>()
            join f in dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where item.AgendamentoId == id && item.Origem == OrigemDaProducao.Particular && item.EstornadoEm == null && f.EstornadoEm == null
            select new { item.ChaveDeOrigem, item.Quantidade, item.ValorBase, item.Valor }, ct).ConfigureAwait(false);
        var consulta = fechados.Where(i => i.ChaveDeOrigem.EndsWith(":consulta", StringComparison.Ordinal)).ToList();
        if (consulta.Count == 0) return null;
        if (await RegraAsync(dados, a, natureza, codigo, tipoId, ct).ConfigureAwait(false) is not { } regra) return null;
        var novo = regra.Tipo == TipoDeRepasse.Percentual
            ? consulta.Sum(i => Dinheiro.Arredondar(i.ValorBase * regra.Valor / 100m))
            : Dinheiro.Arredondar(regra.Valor * consulta[0].Quantidade); // o fixo conta uma vez por atendimento
        var diferenca = novo - consulta.Sum(i => i.Valor);
        return diferenca == 0 ? null : diferenca;
    }

    /// <summary>Quanto a devolução tira do repasse do atendimento: o percentual da regra sobre o devolvido; com valor fixo, nada.</summary>
    public static async Task<decimal> AbateDaDevolucaoAsync(IDadosDoFinanceiro dados, Agendamento a, decimal devolvido, CancellationToken ct)
    {
        var regra = await RegraAsync(dados, a, a.Tipo, a.CodigoDoProcedimento, a.TipoDeAtendimentoId, ct).ConfigureAwait(false);
        return regra is { Tipo: TipoDeRepasse.Percentual } ? Dinheiro.Arredondar(devolvido * regra.Valor / 100m) : 0m;
    }

    /// <summary>O ajuste no primeiro repasse ainda aberto do profissional (sem salvar: no mesmo ato de quem chama).</summary>
    public static async Task<AjusteDeRepasse> AjustarAsync(IDadosDoFinanceiro dados, Guid profissionalId, decimal valor, string motivo, DateOnly hoje, Autor autor,
        DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var (ano, mes) = await CompetenciaAbertaAsync(dados, profissionalId, hoje, ct).ConfigureAwait(false);
        var ajuste = AjusteDeRepasse.Criar(profissionalId, ano, mes, valor, motivo, autor, agora);
        dados.Adicionar(ajuste);
        return ajuste;
    }
}
