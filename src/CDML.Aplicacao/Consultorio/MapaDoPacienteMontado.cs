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
        NaOrdem(achados, [], autor);

    /// <summary>O assinado de cada região e, depois dele, os adendos (depois de finalizado), na ordem do corpo e da gravação.</summary>
    public static IReadOnlyList<AchadoPorRegiaoNaTela> NaOrdem(IEnumerable<AchadoPorRegiao> achados, IEnumerable<AdendoAoExamePorRegiao> adendos, Func<string?, string?> autor) =>
        achados.Select(x => new AchadoPorRegiaoNaTela(x.Id, x.Regiao, Nome(x.Regiao), Ordem(x.Regiao), x.Achado, x.Lado, x.Estado, x.Conduta,
                autor(x.AlteradoPorNome ?? x.RegistradoPorNome)!, x.AlteradoEm ?? x.RegistradoEm))
            .Concat(adendos.Select(x => new AchadoPorRegiaoNaTela(x.Id, x.Regiao, Nome(x.Regiao), Ordem(x.Regiao), x.Achado, x.Lado, x.Estado, x.Conduta,
                autor(x.RegistradoPorNome)!, x.RegistradoEm, Adendo: true)))
            .OrderBy(x => x.Ordem).ThenBy(x => x.Adendo).ThenBy(x => x.Em).ToList();

    private static string Nome(string regiao) => RegioesDoCorpo.Achar(regiao)?.Nome ?? regiao;

    private static int Ordem(string regiao) => RegioesDoCorpo.Achar(regiao)?.Ordem ?? 99;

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
