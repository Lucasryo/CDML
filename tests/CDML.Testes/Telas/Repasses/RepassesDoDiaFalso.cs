using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Testes.Telas;

/// <summary>
/// O repasse do dia em memória: Dra. Ana Lima com duas consultas a fechar hoje (e uma ontem), Dr. Caio Reis com a consulta de hoje
/// já fechada às 08:30. Guarda o que a tela leu e pediu. O mês e o resto do IRepasses são a prévia; o estorno de um fechamento do
/// dia vem para cá, como no serviço real (um estorno só).
/// </summary>
internal sealed class RepassesDoDiaFalso(IRelogio relogio) : IRepassesDoDia, IRepasses
{
    public static readonly Guid Ana = Guid.Parse("6d1f3a2e-0000-4000-8000-0000000000a1");
    public static readonly Guid Caio = Guid.Parse("6d1f3a2e-0000-4000-8000-0000000000c1");
    public static readonly Guid FechamentoDoCaio = Guid.Parse("6d1f3a2e-0000-4000-8000-0000000000f1");

    private readonly object _trava = new();
    private readonly Dictionary<Guid, string> _nomes = new() { [Ana] = "Dra. Ana Lima", [Caio] = "Dr. Caio Reis" };
    private readonly List<(Guid Prof, DateOnly Dia, LinhaDaProducao Linha)> _aFechar = Semente(relogio.Hoje);
    private readonly List<(Guid Prof, FechamentoDoDia F)> _fechados =
        [(Caio, new FechamentoDoDia(FechamentoDoCaio, relogio.Hoje, 45m, new DateTimeOffset(2026, 11, 12, 8, 30, 0, TimeSpan.FromHours(-3)), "Gestora de teste", Guid.NewGuid(), relogio.Hoje,
            [Consulta(relogio.Hoje, "C", 90m, 45m)]))];
    private readonly List<(Guid Prof, DateOnly Dia, RepasseEstornado E)> _reabertos = [];
    private IRepasses _mes = null!;

    public bool ChegaOutroDepoisDeFechar { get; set; }
    /// <summary>Linhas do dia sem valor, com o motivo que o serviço diria.</summary>
    public List<ProfissionalNoDia> SemValor { get; } = [];
    /// <summary>A conta do fechamento nasce acima do limite e espera aprovação.</summary>
    public bool ContaAguarda { get; set; }
    public List<DateOnly> Lidos { get; } = [];
    public List<PedidoDeFechamentoDoDia> Pedidos { get; } = [];
    public List<PedidoDeFechamentoDoDiaEmLote> Lotes { get; } = [];
    public List<(Guid, string?)> Reaberturas { get; } = [];
    public List<PedidoDeCorrecaoDoDia> Correcoes { get; } = [];
    public List<(Guid, string?)> Desfeitas { get; } = [];
    private readonly List<(Guid Prof, DateOnly Dia, CorrecaoDoDia C)> _correcoes = [];

    public RepassesDoDiaFalso Sobre(IRepasses mes)
    {
        _mes = mes;
        return this;
    }

    private static List<(Guid, DateOnly, LinhaDaProducao)> Semente(DateOnly hoje) =>
        [(Ana, hoje, Consulta(hoje, "A", 180m, 90m)), (Ana, hoje, Consulta(hoje, "B", 180m, 90m)), (Ana, hoje.AddDays(-1), Consulta(hoje.AddDays(-1), "D", 180m, 90m))];

    private static LinhaDaProducao Consulta(DateOnly dia, string paciente, decimal baseDoRepasse, decimal valor) =>
        new(OrigemDaProducao.Particular, $"teste:{Guid.NewGuid():N}", Guid.NewGuid(), dia, "Consulta particular", $"Paciente {paciente} · recibo {Recibo(paciente)}",
            1, baseDoRepasse, null, TipoDeRepasse.Percentual, 50m, "50% do líquido do particular", valor);

    private static int Recibo(string paciente) => paciente switch { "A" => 1, "B" => 2, "C" => 3, "D" => 4, _ => 5 };

    public Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        lock (_trava)
        {
            Lidos.Add(dia);
            var linhas = _nomes.Keys.Select(p => Profissional(p, dia)).Where(p => p.AFechar > 0 || p.Fechado > 0).Concat(SemValor).ToList();
            return Task.FromResult(new ResumoDoDia(dia, linhas.Sum(l => l.AFechar), linhas.Sum(l => l.Fechado), linhas.Count(l => l.AFechar > 0), null, linhas));
        }
    }

    private ProfissionalNoDia Profissional(Guid p, DateOnly dia)
    {
        var aFechar = _aFechar.Where(x => x.Prof == p && x.Dia == dia).ToList();
        var fechados = _fechados.Where(x => x.Prof == p && x.F.Dia == dia).ToList();
        return new ProfissionalNoDia(p, _nomes[p], null, aFechar.Sum(x => x.Linha.Valor), fechados.Sum(x => x.F.Total), aFechar.Count, fechados.Count);
    }

    public Task<PreviaDoDia?> DetalharDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default)
    {
        lock (_trava)
        {
            if (!_nomes.TryGetValue(profissionalId, out var nome)) return Task.FromResult<PreviaDoDia?>(null);
            var linhas = _aFechar.Where(x => x.Prof == profissionalId && x.Dia == dia).Select(x => x.Linha).ToList();
            return Task.FromResult<PreviaDoDia?>(new PreviaDoDia(profissionalId, nome, null, dia, "Regra do particular: 50% do líquido.", linhas, linhas.Sum(l => l.Valor), [],
                linhas.Count == 0 ? "Não há valor de repasse a fechar neste dia." : null, [],
                _fechados.Where(x => x.Prof == profissionalId && x.F.Dia == dia).Select(x => x.F).OrderByDescending(f => f.FechadoEm).ToList(),
                _reabertos.Where(x => x.Prof == profissionalId && x.Dia == dia).Select(x => x.E).ToList())
            {
                Correcoes = _correcoes.Where(x => x.Prof == profissionalId && x.Dia == dia && linhas.Any(l => l.ChaveDeOrigem == x.C.ChaveDoAjuste)).Select(x => x.C).ToList(),
            });
        }
    }

    /// <summary>A correção como o serviço a grava: a linha fica, a diferença entra como linha de ajuste do dia.</summary>
    public Task<ResultadoDaAcao> CorrigirLinhaAsync(PedidoDeCorrecaoDoDia pedido, CancellationToken ct = default)
    {
        lock (_trava)
        {
            Correcoes.Add(pedido);
            if (pedido.ValorCerto is null || string.IsNullOrWhiteSpace(pedido.Motivo))
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string>
                    { [pedido.ValorCerto is null ? "Valor" : "Motivo"] = pedido.ValorCerto is null ? "Informe o valor certo da linha." : "Diga o motivo da correção: sai no demonstrativo do profissional." }));
            var linha = _aFechar.First(x => x.Linha.ChaveDeOrigem == pedido.ChaveDaLinha).Linha;
            var atual = linha.Valor + _correcoes.Where(x => x.C.ChaveDaLinha == pedido.ChaveDaLinha).Sum(x => x.C.Valor);
            if (atual != pedido.ValorVisto)
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Linha"] = "O valor desta linha mudou desde que a tela foi aberta: recarregue e confira." }));
            var ajuste = AjusteDeRepasse.CorrigirLinhaDoDia(pedido.ProfissionalId, pedido.Dia, pedido.ChaveDaLinha, atual, pedido.ValorCerto.Value, pedido.Motivo, new Autor(null, "Gestora de teste"), relogio.Agora);
            _aFechar.Add((pedido.ProfissionalId, pedido.Dia, ajuste.ComoLinha()));
            _correcoes.Add((pedido.ProfissionalId, pedido.Dia, new CorrecaoDoDia(ajuste.Id, pedido.ChaveDaLinha, ajuste.ChaveDeOrigem, ajuste.Valor, ajuste.Motivo, ajuste.CriadoPorNome, ajuste.CriadoEm)));
            return Task.FromResult(ResultadoDaAcao.Feito("Valor corrigido. A correção entra no fechamento do dia, com o motivo.", ajuste.Id));
        }
    }

    public Task<ResultadoDaAcao> DesfazerCorrecaoAsync(Guid ajusteId, string? motivo, CancellationToken ct = default)
    {
        lock (_trava)
        {
            Desfeitas.Add((ajusteId, motivo));
            if (string.IsNullOrWhiteSpace(motivo))
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo de desfazer a correção: fica na trilha." }));
            var c = _correcoes.First(x => x.C.AjusteId == ajusteId);
            _correcoes.Remove(c);
            _aFechar.RemoveAll(x => x.Linha.ChaveDeOrigem == c.C.ChaveDoAjuste);
            return Task.FromResult(ResultadoDaAcao.Feito("Correção desfeita. Fica na trilha, com o motivo."));
        }
    }

    public Task<ResultadoDaAcao> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default)
    {
        lock (_trava)
        {
            Pedidos.Add(pedido);
            if (pedido.Vencimento is null)
                return Task.FromResult(ResultadoDaAcao.Recusado("Informe o vencimento da conta a pagar.", new Dictionary<string, string> { ["Vencimento"] = "Informe o vencimento da conta a pagar." }));
            Fechar(pedido.ProfissionalId, pedido.Dia, pedido.Vencimento);
            return Task.FromResult(ResultadoDaAcao.Feito("Dia fechado. A conta a pagar foi gerada.", _fechados[^1].F.FechamentoId));
        }
    }

    private decimal Fechar(Guid prof, DateOnly dia, DateOnly? vencimento)
    {
        var linhas = _aFechar.Where(x => x.Prof == prof && x.Dia == dia).ToList();
        _aFechar.RemoveAll(x => x.Prof == prof && x.Dia == dia);
        var total = linhas.Sum(x => x.Linha.Valor);
        _fechados.Add((prof, new FechamentoDoDia(Guid.NewGuid(), dia, total, relogio.Agora, "Gestora de teste", Guid.NewGuid(), vencimento, linhas.Select(x => x.Linha).ToList())
        {
            AguardaAprovacao = ContaAguarda,
            Conta = $"Repasse do dia {dia:dd/MM/yyyy} · {_nomes[prof]}",
        }));
        if (ChegaOutroDepoisDeFechar) _aFechar.Add((prof, dia, Consulta(dia, "E", 100m, 50m)));
        return total;
    }

    public Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        lock (_trava)
        {
            var todos = _nomes.Keys.Select(p => Profissional(p, dia)).ToList();
            var prontos = todos.Where(p => p.AFechar > 0).Select(p => new RepasseProntoNoLote(p.ProfissionalId, p.Nome, p.AFechar, p.AFechar, 0m, p.Atendimentos)).ToList();
            var fora = todos.Where(p => p.AFechar == 0 && p.Fechado > 0)
                .Select(p => new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Fechado, MotivoDeFicarForaDoLote.JaFechado, "Já fechado neste dia.")).ToList();
            return Task.FromResult(new PreviaDoLoteDeRepasse(dia.Year, dia.Month, null, prontos, fora) { Dia = dia });
        }
    }

    public Task<RespostaDoLote> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default)
    {
        lock (_trava)
        {
            Lotes.Add(pedido);
            var itens = pedido.Profissionais.Select(p => new RepasseNoLote(p, _nomes[p], DesfechoNoLote.Fechado, Fechar(p, pedido.Dia, pedido.Vencimento), null, "Fechado.")).ToList();
            var lote = new ResultadoDoLoteDeRepasse(pedido.Dia.Year, pedido.Dia.Month, itens) { Dia = pedido.Dia };
            return Task.FromResult(new RespostaDoLote(ResultadoDaAcao.Feito($"{itens.Count} repasse fechado."), lote));
        }
    }

    public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default)
    {
        lock (_trava)
        {
            if (_fechados.FirstOrDefault(x => x.F.FechamentoId == fechamentoId) is not { F: not null } achado) return _mes.EstornarAsync(fechamentoId, motivo, ct);
            Reaberturas.Add((fechamentoId, motivo));
            _fechados.Remove(achado);
            _aFechar.AddRange(achado.F.Producao.Select(l => (achado.Prof, achado.F.Dia, l)));
            _reabertos.Add((achado.Prof, achado.F.Dia, new RepasseEstornado(fechamentoId, achado.F.Total, achado.F.FechadoEm, achado.F.FechadoPor, relogio.Agora, "Gestora de teste", motivo!)));
            return Task.FromResult(ResultadoDaAcao.Feito("Fechamento estornado. A conta a pagar foi cancelada e o repasse voltou a fechar."));
        }
    }

    public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => _mes.ResumirAsync(ano, mes, ct);
    public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => _mes.DetalharAsync(profissionalId, ano, mes, ct);
    public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default) => _mes.FecharAsync(pedido, ct);
    public Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default) => _mes.PreverLoteAsync(ano, mes, ct);
    public Task<RespostaDoLote> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default) => _mes.FecharEmLoteAsync(pedido, ct);
    public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => _mes.IncluirAjusteAsync(ajuste, ct);
    public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => _mes.CancelarAjusteAsync(ajusteId, motivo, ct);
    public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => _mes.RegrasAsync(incluirEncerradas, ct);
    public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => _mes.OpcoesDeRegraAsync(ct);
    public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => _mes.IncluirRegraAsync(regra, ct);
    public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => _mes.EncerrarRegraAsync(regraId, ultimoDia, ct);
}
