using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Previa;

namespace CDML.Web.Telas.Financeiro;

/// <summary>
/// O que as telas do particular leem: o dia no balcão (Início) e os indicadores (Análise). Os registros são os da aplicação
/// (<see cref="DiaDoParticular"/>, <see cref="IndicadoresDoParticular"/>): a tela só desenha, nada é calculado aqui.
/// </summary>
public interface IInicioDoParticular
{
    Task<DiaDoParticular> DiaAsync(CancellationToken ct = default);

    Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default);
}

/// <summary>Sobre o motor: só repassa ILeiturasDoParticular.</summary>
public sealed class InicioDoParticularSobreOMotor(ILeiturasDoParticular leituras) : IInicioDoParticular
{
    public Task<DiaDoParticular> DiaAsync(CancellationToken ct = default) => leituras.DiaAsync(null, ct);

    public Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default) => leituras.IndicadoresAsync(inicio, fim, ct);
}

/// <summary>
/// A prévia (dados fictícios): o recebido no balcão e os atendimentos são números fixos e coerentes entre si; o a receber
/// do particular e dos convênios vem dos títulos fictícios do banco da prévia, para bater com Contas a receber.
/// </summary>
public sealed class InicioDoParticularDaPrevia(BancoDaPrevia b, IRelogio relogio) : IInicioDoParticular
{
    private static readonly (string Nome, int Peso)[] Profissionais = [("Dra. Ana Exemplo", 5), ("Dr. Bruno Exemplo", 4), ("Dra. Carla Exemplo", 3)];

    public Task<DiaDoParticular> DiaAsync(CancellationToken ct = default)
    {
        var hoje = relogio.Hoje;
        TotalComQuantidade Total(IEnumerable<TituloAReceber> t)
        {
            var l = t.ToList();
            return new TotalComQuantidade(l.Sum(x => x.Saldo), l.Count, l.Count == 0 ? null : l.Min(x => x.Vencimento));
        }

        lock (b.Trava)
        {
            var abertos = b.Titulos.Where(t => t.Saldo > 0).ToList();
            var particular = abertos.Where(t => t.Origem == OrigemDoTitulo.Particular).ToList();
            var aReceber = new AReceberDoParticular(Total(particular), Total(particular.Where(t => t.Vencimento < hoje)),
                Total(particular.Where(t => t.Vencimento >= hoje && t.Vencimento <= hoje.AddDays(7))), particular.Select(t => t.Devedor).Distinct().Count());
            var abertoEm = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(10, 58)), TimeSpan.Zero);
            var dia = new DiaDoParticular(
                hoje,
                new RecebidoNoDia(2550m, 420m, 1150m, 980m, 380m, 600m, 9),
                new CaixasDoDia([new CaixaNoDia(Guid.Parse("7d3c0b2e-1a40-4c0e-9c55-000000000001"), "Gaveta da recepção", true, "Joana Exemplo", abertoEm, null)], 1),
                new AtendimentosDoDia(18, 8, 8, 2, 1, 7, 560m, Aguardando: 1, EmAtendimento: 1),
                aReceber,
                Total(abertos.Where(t => t.Origem == OrigemDoTitulo.Convenio)));
            return Task.FromResult(dia);
        }
    }

    public Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        if (fim < inicio)
        {
            (inicio, fim) = (fim, inicio);
        }

        // Dias úteis com movimento fixo e determinado pelo número do dia (sem sorteio): a prévia não muda a cada abertura.
        var dias = new List<DiaNoPeriodo>();
        for (var d = inicio; d <= fim && d <= relogio.Hoje; d = d.AddDays(1))
        {
            var util = d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            var atendidos = util ? 12 + (d.Day % 5) : 0;
            var faltas = util ? d.Day % 3 : 0;
            dias.Add(new DiaNoPeriodo(d, atendidos, faltas, atendidos * 265m));
        }

        var totalAtendidos = dias.Sum(x => x.Atendimentos);
        var totalFaltas = dias.Sum(x => x.Faltas);
        var recebido = dias.Sum(x => x.Recebido);
        var pesoTotal = Profissionais.Sum(p => p.Peso);
        var porProfissional = Profissionais.Select((p, i) =>
        {
            // O primeiro fica com o resto da divisão: a soma por profissional bate com o total.
            var at = (totalAtendidos * p.Peso / pesoTotal) + (i == 0 ? totalAtendidos - Profissionais.Sum(q => totalAtendidos * q.Peso / pesoTotal) : 0);
            var fa = (totalFaltas * p.Peso / pesoTotal) + (i == 0 ? totalFaltas - Profissionais.Sum(q => totalFaltas * q.Peso / pesoTotal) : 0);
            return new ProfissionalNoPeriodo(Guid.Parse($"5b1e0c2a-0000-4000-8000-00000000000{i + 1}"), p.Nome, at, fa, at * 265m);
        }).ToList();
        return Task.FromResult(new IndicadoresDoParticular(inicio, fim, recebido, totalAtendidos, totalAtendidos == 0 ? null : 265m,
            totalAtendidos, totalFaltas, totalAtendidos + totalFaltas == 0 ? null : Math.Round(totalFaltas * 100m / (totalAtendidos + totalFaltas), 1, MidpointRounding.AwayFromZero),
            porProfissional, dias));
    }
}
