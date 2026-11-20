using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>A montagem do mapa do paciente, num lugar só (o motor e a prévia usam a mesma).</summary>
public static class MapaDoPacienteMontado
{
    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>O dia na clínica (nunca o dia em UTC: um pedido às 22h ainda é do mesmo dia).</summary>
    public static DateOnly DiaNaClinica(DateTimeOffset quando) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quando, FusoDaClinica).DateTime);

    /// <summary>O exame por região na ordem do corpo.</summary>
    public static IReadOnlyList<AchadoPorRegiaoNaTela> NaOrdem(IEnumerable<AchadoPorRegiao> achados, Func<string?, string?> autor) =>
        achados.Select(x => (x, r: RegioesDoCorpo.Achar(x.Regiao))).OrderBy(t => t.r?.Ordem ?? int.MaxValue)
            .Select(t => new AchadoPorRegiaoNaTela(t.x.Id, t.x.Regiao, t.r?.Nome ?? t.x.Regiao, t.r?.Ordem ?? 99, t.x.Achado, t.x.Lado, t.x.Estado, t.x.Conduta,
                autor(t.x.AlteradoPorNome ?? t.x.RegistradoPorNome)!, t.x.AlteradoEm ?? t.x.RegistradoEm)).ToList();

    /// <summary>O último exame de cada região: o mais recente; no mesmo dia, o resultado vence o pedido.</summary>
    public static IReadOnlyList<ExameDaRegiao> Ultimos(IEnumerable<ExameDaRegiao> exames) =>
        exames.GroupBy(e => e.Regiao).Select(g => g.OrderByDescending(e => e.Data).ThenBy(e => e.SoPedido).First())
            .OrderBy(e => RegioesDoCorpo.Achar(e.Regiao)?.Ordem ?? 99).ToList();

    /// <summary>Uma série por tipo de exame com medida, com os valores em ordem de data.</summary>
    public static IReadOnlyList<SerieDaRegiao> Series(IEnumerable<ResultadoDeExame> resultados, IReadOnlyDictionary<Guid, TipoDeAtendimentoDaAgenda> tipos) =>
        resultados.Where(r => r.Valor is not null && tipos.TryGetValue(r.TipoDeExameId, out var t) && t.MedidaDaSerie is not null)
            .GroupBy(r => r.TipoDeExameId)
            .Select(g =>
            {
                var t = tipos[g.Key];
                return new SerieDaRegiao(t.RegiaoDoCorpo!, t.Nome, t.MedidaDaSerie!, t.UnidadeDaSerie, t.ReferenciaDaSerie, t.ReferenciaEhMinima,
                    g.OrderBy(r => r.RealizadoEm).ThenBy(r => r.RegistradoEm).Select(r => new PontoDaSerie(r.RealizadoEm, r.Valor!.Value)).ToList());
            })
            .OrderBy(s => RegioesDoCorpo.Achar(s.Regiao)?.Ordem ?? 99).ToList();
}
