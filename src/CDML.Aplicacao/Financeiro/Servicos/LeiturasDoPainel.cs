using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Leituras do Painel v5 e do recebimento preenchido. As regras de "entrada", "previsto" e "aberto"
/// são as mesmas do painel (<see cref="BaseDeLeitura"/>), para os números baterem.
/// </summary>
public sealed class LeiturasDoPainel(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio), ILeiturasDoPainel
{
    public const int MaximoDeDiasNaSerie = 366;

    public Task<SerieDiaria> SerieDoMesAsync(int ano, int mes, CancellationToken ct = default)
    {
        var inicio = new DateOnly(ano, mes, 1);
        return SerieAsync(inicio, inicio.AddMonths(1).AddDays(-1), ct);
    }

    public async Task<SerieDiaria> SerieAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        ExigirVer();
        if (fim < inicio)
        {
            (inicio, fim) = (fim, inicio);
        }

        if (fim.DayNumber - inicio.DayNumber + 1 > MaximoDeDiasNaSerie)
        {
            throw new ArgumentOutOfRangeException(nameof(fim), $"A série vai até {MaximoDeDiasNaSerie} dias.");
        }

        var entradas = BaseDeLeitura.Entradas(BaseDeLeitura.SemTransferencias(Dados.Ler<Movimento>().Where(m => m.Data >= inicio && m.Data <= fim)));
        var recebidoPorDia = (await Dados.ListarAsync(entradas.GroupBy(m => m.Data).Select(g => new { Dia = g.Key, Valor = g.Sum(m => m.Valor) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Dia, x => x.Valor);
        var previstas = BaseDeLeitura.Parcelas(Dados).Where(p => !p.Cancelado && p.Natureza == NaturezaDoTitulo.Receber && p.Vencimento >= inicio && p.Vencimento <= fim);
        var previstoPorDia = (await Dados.ListarAsync(previstas.GroupBy(p => p.Vencimento).Select(g => new { Dia = g.Key, Valor = g.Sum(p => p.Valor) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Dia, x => x.Valor);

        var dias = new List<DiaDaSerie>();
        decimal recebidoAcumulado = 0, previstoAcumulado = 0;
        for (var d = inicio; d <= fim; d = d.AddDays(1))
        {
            var r = recebidoPorDia.GetValueOrDefault(d);
            var p = previstoPorDia.GetValueOrDefault(d);
            recebidoAcumulado += r;
            previstoAcumulado += p;
            dias.Add(new DiaDaSerie(d, r, p, recebidoAcumulado, previstoAcumulado));
        }

        var hoje = Hoje;
        var ateHoje = dias.Where(x => x.Dia <= hoje).ToList();
        var recebidoAteHoje = ateHoje.Sum(x => x.Recebido);
        var previstoAteHoje = ateHoje.Sum(x => x.Previsto);
        return new SerieDiaria(inicio, fim, hoje >= inicio && hoje <= fim ? hoje : null, dias, recebidoAcumulado, previstoAcumulado,
            recebidoAteHoje, previstoAteHoje, Math.Max(0m, previstoAteHoje - recebidoAteHoje));
    }

    public (DateOnly Inicio, DateOnly Fim) IntervaloDe(PeriodoDoPainel periodo)
    {
        var hoje = Hoje;
        return periodo switch
        {
            PeriodoDoPainel.Hoje => (hoje, hoje),
            PeriodoDoPainel.Proximos30Dias => (hoje, hoje.AddDays(29)),
            _ => (new DateOnly(hoje.Year, hoje.Month, 1), new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1).AddDays(-1)),
        };
    }

    public async Task<ResumoDoPeriodo> ResumoDoPeriodoAsync(PeriodoDoPainel periodo, CancellationToken ct = default)
    {
        ExigirVer();
        var (inicio, fim) = IntervaloDe(periodo);
        var serie = await SerieAsync(inicio, fim, ct).ConfigureAwait(false);
        var abertas = BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Vencimento >= inicio && p.Vencimento <= fim);
        async Task<TotalComQuantidade> TotalAsync(NaturezaDoTitulo natureza)
        {
            var r = await Dados.PrimeiroAsync(abertas.Where(p => p.Natureza == natureza).GroupBy(_ => 1)
                .Select(g => new { Valor = g.Sum(p => p.Valor - p.ValorBaixado), Qtd = g.Count(), Min = g.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
            return r is null ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(r.Valor, r.Qtd, r.Min);
        }

        var saidas = -await Dados.SomarAsync(
            BaseDeLeitura.Saidas(BaseDeLeitura.SemTransferencias(Dados.Ler<Movimento>().Where(m => m.Data >= inicio && m.Data <= fim))).Select(m => m.Valor), ct).ConfigureAwait(false);
        return new ResumoDoPeriodo(periodo, inicio, fim, serie, await TotalAsync(NaturezaDoTitulo.Receber).ConfigureAwait(false), await TotalAsync(NaturezaDoTitulo.Pagar).ConfigureAwait(false), saidas);
    }

    public async Task<SaldosPorConta> SaldosPorContaAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var lista = await Dados.ListarAsync(
            Dados.Ler<ContaFinanceira>().Where(c => c.Ativa).OrderBy(c => c.Tipo).ThenBy(c => c.Nome).Select(c => new
            {
                c.Id,
                c.Nome,
                c.Tipo,
                Saldo = c.SaldoInicial + (BaseDeLeitura.AteHoje(Dados.Ler<Movimento>(), hoje).Where(m => m.ContaFinanceiraId == c.Id).Sum(m => (decimal?)m.Valor) ?? 0m),
                PrimeiraSemPar = Dados.Ler<LinhaDoExtrato>().Where(l => l.ContaFinanceiraId == c.Id && l.Situacao == SituacaoDaLinhaDoExtrato.SemPar).Min(l => (DateOnly?)l.Data),
                UltimaLinha = Dados.Ler<LinhaDoExtrato>().Where(l => l.ContaFinanceiraId == c.Id).Max(l => (DateOnly?)l.Data),
                UltimoExtrato = Dados.Ler<ExtratoImportado>().Where(e => e.ContaFinanceiraId == c.Id).Max(e => e.Fim),
            }), ct).ConfigureAwait(false);
        var contas = lista.Select(c => new SaldoDaConta(c.Id, c.Nome, c.Tipo, c.Saldo,
            c.UltimaLinha is null ? null : c.PrimeiraSemPar is { } p ? p.AddDays(-1) : c.UltimaLinha,
            c.UltimoExtrato ?? c.UltimaLinha)).ToList();
        return new SaldosPorConta(contas.Sum(c => c.Saldo), contas);
    }

    public async Task<RecebiveisPorOrigem> AReceberPorOrigemAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var grupos = await Dados.ListarAsync(
            BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Natureza == NaturezaDoTitulo.Receber)
                .GroupBy(p => new { Convenio = p.TipoDeContraparte == TipoDeContraparte.Convenio, Id = p.TipoDeContraparte == TipoDeContraparte.Convenio ? p.ContraparteId : Guid.Empty, Nome = p.TipoDeContraparte == TipoDeContraparte.Convenio ? p.Contraparte : string.Empty })
                .Select(g => new { g.Key.Convenio, g.Key.Id, g.Key.Nome, Valor = g.Sum(p => p.Valor - p.ValorBaixado), Qtd = g.Count(), Vencido = g.Any(p => p.Vencimento < hoje && p.TipoDeContraparte != TipoDeContraparte.Paciente), Min = g.Min(p => p.Vencimento),
                    ValorVencido = g.Sum(p => p.Vencimento < hoje && p.TipoDeContraparte != TipoDeContraparte.Paciente ? p.Valor - p.ValorBaixado : 0m), VencidoDesde = g.Min(p => p.Vencimento < hoje && p.TipoDeContraparte != TipoDeContraparte.Paciente ? (DateOnly?)p.Vencimento : null) }),
            ct).ConfigureAwait(false);
        var fatias = grupos
            .Select(g => new FatiaDeRecebiveis(g.Convenio ? OrigemDoRecebivel.Convenio : OrigemDoRecebivel.Particular, g.Convenio ? g.Id : null, g.Convenio ? g.Nome : "Particular", g.Valor, g.Qtd, g.Vencido, g.ValorVencido, g.VencidoDesde))
            .OrderByDescending(f => f.Valor).ToList();
        var total = grupos.Count == 0 ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(grupos.Sum(g => g.Valor), grupos.Sum(g => g.Qtd), grupos.Min(g => g.Min));
        return new RecebiveisPorOrigem(total, fatias);
    }

    public async Task<TotaisDeTitulosPorSituacao> TotaisPorSituacaoAsync(FiltroDeTitulos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirVer();
        var hoje = Hoje;
        var q = BaseDeLeitura.Filtrar(BaseDeLeitura.Parcelas(Dados), filtro);
        var abertas = q.Where(p => !p.Cancelado && p.ValorBaixado < p.Valor);
        async Task<TotalComQuantidade> SaldoAsync(IQueryable<ParcelaComTitulo> c)
        {
            var r = await Dados.PrimeiroAsync(c.GroupBy(_ => 1).Select(g => new { Valor = g.Sum(p => p.Valor - p.ValorBaixado), Qtd = g.Count(), Min = g.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
            return r is null ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(r.Valor, r.Qtd, r.Min);
        }

        var quitados = await Dados.PrimeiroAsync(q.Where(p => !p.Cancelado && p.ValorBaixado >= p.Valor).GroupBy(_ => 1)
            .Select(g => new { Valor = g.Sum(p => p.ValorBaixado), Qtd = g.Count(), Min = g.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
        return new TotaisDeTitulosPorSituacao(
            await SaldoAsync(abertas).ConfigureAwait(false),
            // v115 (dono, 06/12/2026): conta de paciente vencida não existe; vencido é de convênio e de fornecedor.
            await SaldoAsync(abertas.Where(p => p.Vencimento < hoje && !(p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente))).ConfigureAwait(false),
            await SaldoAsync(abertas.Where(p => p.Vencimento == hoje)).ConfigureAwait(false),
            await SaldoAsync(abertas.Where(p => p.ValorBaixado > 0)).ConfigureAwait(false),
            quitados is null ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(quitados.Valor, quitados.Qtd, quitados.Min));
    }

    public async Task<UltimoRecebimentoDoDevedor?> UltimoRecebimentoAsync(Guid contraparteId, CancellationToken ct = default)
    {
        ExigirVer();
        var ultimo = await Dados.PrimeiroAsync(
            Dados.Ler<Movimento>()
                .Where(m => m.ContraparteId == contraparteId && m.Tipo == TipoDeMovimento.Recebimento && m.EstornadoPorId == null)
                .OrderByDescending(m => m.Data).ThenByDescending(m => m.RegistradoEm)
                .Select(m => new
                {
                    m.Data,
                    m.FormaDePagamentoId,
                    Forma = Dados.Ler<FormaDePagamento>().Where(f => f.Id == m.FormaDePagamentoId && f.Ativa).Select(f => f.Nome).FirstOrDefault(),
                    m.ContaFinanceiraId,
                    Conta = Dados.Ler<ContaFinanceira>().Where(c => c.Id == m.ContaFinanceiraId && c.Ativa).Select(c => c.Nome).FirstOrDefault(),
                }),
            ct).ConfigureAwait(false);
        if (ultimo is null)
        {
            return null;
        }

        // Forma ou conta desativada não volta preenchida: a pessoa escolhe (nunca um palpite).
        return new UltimoRecebimentoDoDevedor(contraparteId, ultimo.Data,
            ultimo.Forma is null ? null : ultimo.FormaDePagamentoId, ultimo.Forma,
            ultimo.Conta is null ? null : ultimo.ContaFinanceiraId, ultimo.Conta);
    }

    public async Task<VencimentoSugeridoDoResto?> VencimentoDoRestoAsync(Guid parcelaId, DateOnly? dataDoRecebimento = null, CancellationToken ct = default)
    {
        ExigirVer();
        var p = await Dados.PrimeiroAsync(Dados.Ler<Parcela>().Where(x => x.Id == parcelaId).Select(x => new { x.Vencimento, Saldo = x.Valor - x.ValorBaixado }), ct).ConfigureAwait(false);
        if (p is null || p.Saldo <= 0)
        {
            return null;
        }

        var dia = dataDoRecebimento ?? Hoje;
        var sugerido = VencimentoDoResto.Sugerir(p.Vencimento, dia, calendario.ProximoDiaUtil);
        var regra = sugerido == p.Vencimento && p.Vencimento > dia
            ? "Mantém o vencimento combinado"
            : $"{VencimentoDoResto.DiasDepoisDoRecebimento} dias depois do recebimento, no dia útil";
        return new VencimentoSugeridoDoResto(parcelaId, p.Saldo, p.Vencimento, sugerido, regra);
    }
}
