using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Dominio.Financeiro;
using Microsoft.Extensions.Configuration;

namespace CDML.Web.Previa;

/// <summary>
/// As metas de receita da prévia, em memória, com valores FICTÍCIOS: a meta do mês corrente, a da semana corrente e as
/// anteriores (para a sugestão e para a aba "Receita e meta"). Definir e alterar passam pela regra de verdade
/// (<see cref="MetaDeReceita"/>), com o histórico. Com <c>Telas__PreviaSemMeta=true</c>, o mês e a semana correntes começam
/// sem meta: para ver o cartão "Sem meta" e o aviso do Início.
/// </summary>
public sealed class MetasDaPrevia
{
    public const string ChaveSemMeta = "Telas:PreviaSemMeta";

    private readonly List<MetaDeReceita> _metas = [];
    private readonly List<AlteracaoDeMetaDeReceita> _historico = [];

    /// <param name="configuracao">Sem configuração (testes das telas), as metas do mês e da semana existem.</param>
    public MetasDaPrevia(IRelogio relogio, IConfiguration? configuracao = null)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        Hoje = relogio.Hoje;
        var gerente = new Autor(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Renata Gerente");
        var semMeta = configuracao?.GetValue<bool>(ChaveSemMeta) ?? false;
        var mes = PeriodoDaMeta.De(TipoDeMeta.Mensal, Hoje).Inicio;
        var semana = PeriodoDaMeta.De(TipoDeMeta.Semanal, Hoje).Inicio;
        // Metas de períodos já passados são semeadas como se tivessem sido definidas no início deles.
        void Semear(TipoDeMeta tipo, DateOnly dia, decimal valor)
        {
            var (inicio, _) = PeriodoDaMeta.De(tipo, dia);
            var (meta, h) = MetaDeReceita.Definir(tipo, dia, valor, gerente, new DateTimeOffset(inicio.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3)), inicio);
            _metas.Add(meta);
            _historico.Add(h);
        }

        Semear(TipoDeMeta.Mensal, mes.AddMonths(-2), 9800m);
        Semear(TipoDeMeta.Mensal, mes.AddMonths(-1), 10200m);
        for (var s = PeriodoDaMeta.De(TipoDeMeta.Semanal, mes).Inicio; s < semana; s = s.AddDays(7))
        {
            Semear(TipoDeMeta.Semanal, s, 2400m);
        }

        if (!semMeta)
        {
            Semear(TipoDeMeta.Mensal, mes, 10500m);
            Semear(TipoDeMeta.Semanal, semana, 4800m);
        }
    }

    public DateOnly Hoje { get; }

    public object Trava { get; } = new();

    public IReadOnlyDictionary<(TipoDeMeta, DateOnly), decimal> Valores()
    {
        lock (Trava)
        {
            return _metas.ToDictionary(m => (m.Tipo, m.Inicio), m => m.Valor);
        }
    }

    public MetaDoPeriodo DoPeriodo(TipoDeMeta tipo, DateOnly dia)
    {
        var (inicio, fim) = PeriodoDaMeta.De(tipo, dia);
        lock (Trava)
        {
            var meta = _metas.FirstOrDefault(m => m.Tipo == tipo && m.Inicio == inicio);
            var anterior = _metas.Where(m => m.Tipo == tipo && m.Inicio < inicio).MaxBy(m => m.Inicio);
            var historico = meta is null ? [] : _historico.Where(h => h.MetaId == meta.Id).OrderByDescending(h => h.Em)
                .Select(h => new LinhaDoHistoricoDaMeta(h.ValorAnterior, h.ValorNovo, h.Motivo, h.PorNome, h.Em)).ToList();
            return new MetaDoPeriodo(tipo, inicio, fim, meta?.Valor, anterior?.Valor, anterior?.Inicio, historico);
        }
    }

    /// <summary>A mesma regra do serviço: define, ou altera com motivo. Lança <see cref="RegraVioladaException"/> com o campo.</summary>
    public void Definir(TipoDeMeta tipo, decimal valor, string? motivo, Autor autor, DateTimeOffset agora)
    {
        var (inicio, _) = PeriodoDaMeta.De(tipo, Hoje);
        lock (Trava)
        {
            var meta = _metas.FirstOrDefault(m => m.Tipo == tipo && m.Inicio == inicio);
            if (meta is null)
            {
                var (nova, h) = MetaDeReceita.Definir(tipo, Hoje, valor, autor, agora, Hoje);
                _metas.Add(nova);
                _historico.Add(h);
            }
            else
            {
                _historico.Add(meta.Alterar(valor, motivo, autor, agora, Hoje));
            }
        }
    }

    public IReadOnlyList<MetaQueFalta> QueFaltam()
    {
        var mes = PeriodoDaMeta.De(TipoDeMeta.Mensal, Hoje).Inicio;
        var semana = PeriodoDaMeta.De(TipoDeMeta.Semanal, Hoje).Inicio;
        lock (Trava)
        {
            return RegraDoAvisoDeMeta.Avaliar(Hoje, _metas.Any(m => m.Tipo == TipoDeMeta.Mensal && m.Inicio == mes), _metas.Any(m => m.Tipo == TipoDeMeta.Semanal && m.Inicio == semana),
                _metas.Any(m => m.Tipo == TipoDeMeta.Semanal && m.Inicio < semana));
        }
    }
}

/// <summary>O calendário da prévia quando a instalação não tem o de verdade (testes das telas): segunda a sexta, sem feriado.</summary>
internal sealed class SoDiasDeSemana : ICalendarioDeDiasUteis
{
    public static readonly SoDiasDeSemana Instancia = new();

    public bool EhDiaUtil(DateOnly data) => data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public DateOnly ProximoDiaUtil(DateOnly data)
    {
        while (!EhDiaUtil(data)) data = data.AddDays(1);
        return data;
    }

    public DateOnly SomarDiasUteis(DateOnly data, int dias)
    {
        for (var i = 0; i < dias; i++) data = ProximoDiaUtil(data.AddDays(1));
        return data;
    }

    public IReadOnlyList<Feriado> FeriadosDoAno(int ano) => [];
}
