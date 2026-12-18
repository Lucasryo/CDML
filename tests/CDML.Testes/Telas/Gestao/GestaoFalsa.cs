using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Analise.Relatorios;

namespace CDML.Testes.Telas.Gestao;

/// <summary>As leituras da gestão com números fictícios fixos (v122): cheias, vazias ou falhando, para os três estados.</summary>
internal sealed class GestaoFalsa(GestaoFalsa.Modo modo = GestaoFalsa.Modo.Cheio) : IResultadoEProjecao, IProducaoEAgenda
{
    public enum Modo { Cheio, Vazio, Falha }

    public static readonly Guid Ana = Guid.Parse("0f0e0d0c-0000-4000-8000-000000000001");
    public static readonly Guid Bruno = Guid.Parse("0f0e0d0c-0000-4000-8000-000000000002");

    public List<FiltroDaGestao> Pedidos { get; } = [];

    private T Ou<T>(T cheio, T vazio) => modo switch
    {
        Modo.Falha => throw new InvalidOperationException("leitura fictícia falhou"),
        Modo.Vazio => vazio,
        _ => cheio,
    };

    public Task<ResultadoDaGestao> ResultadoAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        var antes = new ResultadoDoPeriodo(inicio.AddMonths(-1), fim.AddMonths(-1), 8_000m, 2_000m, 3_000m, [new("Particular", 8_000m)], [new("Dra. Ana Fictícia", 2_000m)], [new("Aluguel", 3_000m)]);
        var agora = new ResultadoDoPeriodo(inicio, fim, 10_000m, 2_500m, 3_500m, [new("Particular", 9_000m), new("Convênio", 1_000m)], [new("Dra. Ana Fictícia", 2_500m)], [new("Aluguel", 3_500m)]);
        var nada = new ResultadoDoPeriodo(inicio, fim, 0m, 0m, 0m, [], [], []);
        return Task.FromResult(Ou(new ResultadoDaGestao(agora, antes), new ResultadoDaGestao(nada, nada with { Inicio = inicio.AddMonths(-1) })));
    }

    public Task<ProjecaoDeCaixa> ProjecaoAsync(int dias, CancellationToken ct = default)
    {
        var hoje = new DateOnly(2026, 11, 12);
        var porDia = Enumerable.Range(0, dias + 1).Select(i => new DiaDaProjecao(hoje.AddDays(i), i % 2, 100m * (i % 2), 50m, i == 3 ? 2_000m : 0m, 0m, 1_000m + 150m * i - (i >= 3 ? 2_000m : 0m))).ToList();
        return Task.FromResult(Ou(new ProjecaoDeCaixa(hoje, dias, 1_000m, 0m, 0, porDia), new ProjecaoDeCaixa(hoje, dias, 0m, 0m, 0, [])));
    }

    public Task<IReadOnlyList<OpcaoDoRelatorio>> ProfissionaisAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<OpcaoDoRelatorio>>([new(Ana, "Dra. Ana Fictícia"), new(Bruno, "Dr. Bruno Exemplo")]);

    public Task<ProducaoDaGestao> ProducaoAsync(FiltroDaGestao filtro, CancellationToken ct = default)
    {
        Pedidos.Add(filtro);
        var cheio = new ProducaoDaGestao(filtro.Inicio, filtro.Fim,
            [new(Ana, "Dra. Ana Fictícia", 10, 2, 0, 2_400m, 2_000m, 800m), new(Bruno, "Dr. Bruno Exemplo", 4, 0, 1, 600m, 600m, null)], "Dr. Bruno Exemplo");
        return Task.FromResult(Ou(cheio, new ProducaoDaGestao(filtro.Inicio, filtro.Fim, [], null)));
    }

    public Task<OcupacaoDaGestao> AgendaAsync(FiltroDaGestao filtro, CancellationToken ct = default)
    {
        Pedidos.Add(filtro);
        OcupacaoDaAgenda ana = new("Dra. Ana Fictícia", 40, 30, 27, 3, 2), bruno = new("Dr. Bruno Exemplo", 20, 10, 10, 0, 0);
        var cheio = new OcupacaoDaGestao(filtro.Inicio, filtro.Fim, [ana, bruno], [new("Segunda", 30, 20, 18, 2, 1), new("Terça", 30, 20, 19, 1, 1)], new("Total", 60, 40, 37, 3, 2));
        var nada = new OcupacaoDaAgenda("Total", 0, 0, 0, 0, 0);
        return Task.FromResult(Ou(cheio, new OcupacaoDaGestao(filtro.Inicio, filtro.Fim, [], [], nada)));
    }

    public Task<RankingDaGestao> RankingAsync(FiltroDaGestao filtro, CancellationToken ct = default)
    {
        Pedidos.Add(filtro);
        var cheio = new RankingDaGestao(filtro.Inicio, filtro.Fim, [new("Consulta clínica", 12, 1_800m, 150m, 0), new("Ultrassom fictício", 3, 600m, 200m, 0), new("Sessão do pacote", 4, 0m, null, 4)]);
        return Task.FromResult(Ou(cheio, new RankingDaGestao(filtro.Inicio, filtro.Fim, [])));
    }
}
