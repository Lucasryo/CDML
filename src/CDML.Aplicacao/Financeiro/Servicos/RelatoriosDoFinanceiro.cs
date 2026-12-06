using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>Previsão de caixa, fluxo previsto × realizado, resultado do mês e inadimplência.</summary>
public sealed class RelatoriosDoFinanceiro(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio), IRelatoriosDoFinanceiro
{
    /// <summary>
    /// Previsão conservadora (ver docs/decisoes/financeiro-regras-do-nucleo.md, seção 6): conta a pagar
    /// vencida entra hoje; conta a receber vencida NÃO entra (é mostrada à parte), porque dinheiro
    /// atrasado não é dinheiro certo.
    /// </summary>
    public async Task<PrevisaoDeCaixa> PrevisaoDeCaixaAsync(int dias = 90, CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var horizonte = Math.Clamp(Math.Max(dias, 90), 1, 400);
        var fim = hoje.AddDays(horizonte);
        var saldoHoje = await SaldoAteAsync(null, hoje, ct).ConfigureAwait(false);
        var abertas = await Dados.ListarAsync(BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Vencimento <= fim)
            .Select(p => new { p.Natureza, p.TipoDeContraparte, p.Vencimento, Saldo = p.Valor - p.ValorBaixado }), ct).ConfigureAwait(false);
        var vencidoReceber = abertas.Where(p => p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte != TipoDeContraparte.Paciente && p.Vencimento < hoje).Sum(p => p.Saldo);
        var vencidoPagar = abertas.Where(p => p.Natureza == NaturezaDoTitulo.Pagar && p.Vencimento < hoje).Sum(p => p.Saldo);
        var eventos = abertas.Where(p => p.Natureza == NaturezaDoTitulo.Pagar || p.Vencimento >= hoje)
            .Select(p => (Dia: p.Vencimento < hoje ? hoje : p.Vencimento, Valor: p.Natureza == NaturezaDoTitulo.Receber ? p.Saldo : -p.Saldo))
            .Concat(await RecorrenciasNaoGeradasAsync(hoje, fim, ct).ConfigureAwait(false))
            .GroupBy(e => e.Dia).ToDictionary(g => g.Key, g => (Entradas: g.Where(e => e.Valor > 0).Sum(e => e.Valor), Saidas: -g.Where(e => e.Valor < 0).Sum(e => e.Valor)));

        var pontos = new List<PontoDaPrevisao>();
        var saldo = saldoHoje;
        // Teste do gestor (24/11, G17): o menor saldo parte do saldo de agora; antes, contava só o fim de cada dia, e o "menor"
        // podia sair maior que o saldo de hoje (o que entra hoje já somado).
        decimal? menor = saldoHoje;
        DateOnly? diaMenor = hoje;
        for (var d = hoje; d <= fim; d = d.AddDays(1))
        {
            var (entradas, saidas) = eventos.GetValueOrDefault(d);
            saldo += entradas - saidas;
            pontos.Add(new PontoDaPrevisao(d, entradas, saidas, saldo));
            if (menor is null || saldo < menor)
            {
                menor = saldo;
                diaMenor = d;
            }
        }

        decimal SaldoEm(int n) => pontos[Math.Min(n, pontos.Count - 1)].Saldo;
        return new PrevisaoDeCaixa(hoje, saldoHoje, vencidoReceber, vencidoPagar, SaldoEm(30), SaldoEm(60), SaldoEm(90), menor, diaMenor, pontos.Take(Math.Clamp(dias, 1, 400) + 1).ToList());
    }

    public async Task<FluxoDeCaixa> FluxoDeCaixaAsync(DateOnly inicio, DateOnly fim, AgrupamentoDoFluxo agrupamento, Guid? contaId = null, CancellationToken ct = default)
    {
        ExigirVer();
        if (fim < inicio)
        {
            (inicio, fim) = (fim, inicio);
        }

        var hoje = Hoje;
        var saldoInicial = await SaldoAteAsync(contaId, inicio.AddDays(-1), ct).ConfigureAwait(false);
        var movs = Dados.Ler<Movimento>().Where(m => m.Data >= inicio && m.Data <= fim);
        movs = contaId is { } c ? movs.Where(m => m.ContaFinanceiraId == c) : BaseDeLeitura.SemTransferencias(movs);
        var realizado = await Dados.ListarAsync(movs.Select(m => new { m.Data, m.Valor, m.Tipo }), ct).ConfigureAwait(false);

        // Previsto: vencimentos (não cancelados) e recorrências ainda não geradas. Sem conta: parcela não tem conta definida.
        var previsto = new List<(DateOnly Dia, decimal Valor)>();
        if (contaId is null)
        {
            var parcelas = await Dados.ListarAsync(BaseDeLeitura.Parcelas(Dados).Where(p => !p.Cancelado && p.Vencimento >= inicio && p.Vencimento <= fim)
                .Select(p => new { p.Vencimento, p.Natureza, p.Valor }), ct).ConfigureAwait(false);
            previsto.AddRange(parcelas.Select(p => (p.Vencimento, p.Natureza == NaturezaDoTitulo.Receber ? p.Valor : -p.Valor)));
            previsto.AddRange(await RecorrenciasNaoGeradasAsync(inicio, fim, ct).ConfigureAwait(false));
        }

        var periodos = new List<PeriodoDoFluxo>();
        var saldoPrevisto = saldoInicial;
        var saldoReal = saldoInicial;
        foreach (var (de, ate, rotulo) in Periodos(inicio, fim, agrupamento))
        {
            var entPrev = previsto.Where(p => p.Dia >= de && p.Dia <= ate && p.Valor > 0).Sum(p => p.Valor);
            var saiPrev = -previsto.Where(p => p.Dia >= de && p.Dia <= ate && p.Valor < 0).Sum(p => p.Valor);
            var doPeriodo = realizado.Where(m => m.Data >= de && m.Data <= ate).ToList();
            var entrou = doPeriodo.Where(m => (m.Tipo != TipoDeMovimento.Estorno && m.Valor > 0) || (m.Tipo == TipoDeMovimento.Estorno && m.Valor < 0)).Sum(m => m.Valor);
            var saiu = -doPeriodo.Where(m => (m.Tipo != TipoDeMovimento.Estorno && m.Valor < 0) || (m.Tipo == TipoDeMovimento.Estorno && m.Valor > 0)).Sum(m => m.Valor);
            saldoPrevisto += entPrev - saiPrev;
            saldoReal += entrou - saiu;
            periodos.Add(new PeriodoDoFluxo(de, ate, rotulo, entPrev, entrou, saiPrev, saiu, saldoPrevisto, de <= hoje ? saldoReal : null));
        }

        return new FluxoDeCaixa(inicio, fim, contaId, saldoInicial, periodos.Sum(p => p.EntradasPrevistas), periodos.Sum(p => p.Entraram), periodos.Sum(p => p.SaidasPrevistas),
            periodos.Sum(p => p.Sairam), saldoPrevisto, periodos);
    }

    public async Task<ResultadoDoMes> ResultadoDoMesAsync(int ano, int mes, int? anoComparado = null, int? mesComparado = null, CancellationToken ct = default)
    {
        ExigirVer();
        var referencia = new DateOnly(ano, mes, 1);
        var comparado = anoComparado is { } ac && mesComparado is { } mc ? new DateOnly(ac, mc, 1) : referencia.AddMonths(-1);
        var plano = await Dados.ListarAsync(Dados.Ler<Categoria>(), ct).ConfigureAwait(false);
        var atual = await ValoresPorCategoriaAsync(referencia, plano, ct).ConfigureAwait(false);
        var anterior = await ValoresPorCategoriaAsync(comparado, plano, ct).ConfigureAwait(false);

        var porId = plano.ToDictionary(c => c.Id);
        var totalAtual = new Dictionary<Guid, decimal>();
        var totalAnterior = new Dictionary<Guid, decimal>();
        void Somar(Dictionary<Guid, decimal> destino, Guid id, decimal valor)
        {
            for (Guid? atualId = id; atualId is { } x && porId.TryGetValue(x, out var cat); atualId = cat.PaiId)
            {
                destino[x] = destino.GetValueOrDefault(x) + valor;
            }
        }

        foreach (var (id, v) in atual)
        {
            Somar(totalAtual, id, v);
        }

        foreach (var (id, v) in anterior)
        {
            Somar(totalAnterior, id, v);
        }

        var linhas = plano.Where(c => totalAtual.GetValueOrDefault(c.Id) != 0 || totalAnterior.GetValueOrDefault(c.Id) != 0)
            .OrderBy(c => string.Join('.', c.Codigo.Split('.').Select(p => p.PadLeft(6, '0'))), StringComparer.Ordinal)
            .Select(c =>
            {
                var v = totalAtual.GetValueOrDefault(c.Id);
                var a = totalAnterior.GetValueOrDefault(c.Id);
                return new LinhaDoResultado(c.Id, c.Codigo, c.Nome, c.Natureza, c.Codigo.Split('.').Length, v, a, a == 0 ? null : Math.Round((v - a) / Math.Abs(a) * 100m, 1, MidpointRounding.AwayFromZero));
            }).ToList();
        decimal Total(Dictionary<Guid, decimal> valores, NaturezaDaCategoria n) => valores.Where(kv => porId[kv.Key].Natureza == n).Sum(kv => kv.Value);
        var receitas = Total(atual, NaturezaDaCategoria.Receita);
        var despesas = Total(atual, NaturezaDaCategoria.Despesa);
        var resultadoAnterior = Total(anterior, NaturezaDaCategoria.Receita) - Total(anterior, NaturezaDaCategoria.Despesa);
        var fechado = await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == ano && f.Mes == mes && f.ReabertoEm == null), ct).ConfigureAwait(false);
        return new ResultadoDoMes(ano, mes, fechado, comparado.Year, comparado.Month, receitas, despesas, receitas - despesas, resultadoAnterior, linhas);
    }

    public async Task<Inadimplencia> InadimplenciaAsync(NaturezaDoTitulo natureza = NaturezaDoTitulo.Receber, DateOnly? data = null, TipoDeContraparte? tipo = null, IReadOnlyList<int>? limitesDasFaixas = null, CancellationToken ct = default)
    {
        ExigirVer();
        var faixas = new FaixasDeAtraso(limitesDasFaixas ?? (await ConfiguracaoAsync(ct).ConfigureAwait(false)).LimitesDasFaixasDeAtraso);
        var dia = data ?? Hoje;
        var q = BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Natureza == natureza && p.Vencimento < dia
            && !(p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente));   // v115: paciente não fica "em atraso"
        if (tipo is { } t)
        {
            q = q.Where(p => p.TipoDeContraparte == t);
        }

        // Vencimento efetivo: dia não útil vai para o próximo dia útil; só então se conta o atraso (≥ 1).
        var lista = (await Dados.ListarAsync(q.Select(p => new { p.ContraparteId, p.Contraparte, p.TipoDeContraparte, p.Vencimento, Saldo = p.Valor - p.ValorBaixado }), ct).ConfigureAwait(false))
            .Select(p => new { p.ContraparteId, p.Contraparte, p.TipoDeContraparte, Efetivo = calendario.ProximoDiaUtil(p.Vencimento), p.Saldo })
            .Select(p => new { p.ContraparteId, p.Contraparte, p.TipoDeContraparte, p.Efetivo, p.Saldo, Dias = dia.DayNumber - p.Efetivo.DayNumber })
            .Where(p => p.Dias >= 1)
            .ToList();
        var resultado = faixas.Faixas.Select(f =>
        {
            var itens = lista.Where(p => f.Contem(p.Dias)).ToList();
            return new FaixaDeAtraso(f.Nome, f.DeDias, f.AteDias, itens.Sum(i => i.Saldo), itens.Count);
        }).ToList();
        var devedores = lista.GroupBy(p => new { p.ContraparteId, p.Contraparte, p.TipoDeContraparte })
            .Select(g =>
            {
                var maior = g.Max(p => p.Dias);
                return new DevedorEmAtraso(g.Key.ContraparteId, g.Key.Contraparte, g.Key.TipoDeContraparte, g.Sum(p => p.Saldo), g.Count(), maior, g.Min(p => p.Efetivo), faixas.FaixaDe(maior).Nome);
            })
            .OrderByDescending(d => d.Valor).ToList();
        return new Inadimplencia(dia, natureza, lista.Sum(p => p.Saldo), resultado, devedores);
    }

    // ───────────── Peças ─────────────

    internal async Task<decimal> SaldoAteAsync(Guid? contaId, DateOnly data, CancellationToken ct)
    {
        var contas = Dados.Ler<ContaFinanceira>().Where(c => c.Ativa || contaId != null);
        var movs = Dados.Ler<Movimento>().Where(m => m.Data <= data);
        if (contaId is { } id)
        {
            contas = contas.Where(c => c.Id == id);
            movs = movs.Where(m => m.ContaFinanceiraId == id);
        }
        else
        {
            var ativas = Dados.Ler<ContaFinanceira>().Where(c => c.Ativa).Select(c => c.Id);
            movs = movs.Where(m => ativas.Contains(m.ContaFinanceiraId));
        }

        var iniciais = await Dados.SomarAsync(contas.Where(c => c.DataDoSaldoInicial <= data).Select(c => c.SaldoInicial), ct).ConfigureAwait(false);
        return iniciais + await Dados.SomarAsync(movs.Select(m => m.Valor), ct).ConfigureAwait(false);
    }

    /// <summary>Ocorrências de recorrências ativas entre as datas que ainda não viraram título (projeção).</summary>
    private async Task<List<(DateOnly Dia, decimal Valor)>> RecorrenciasNaoGeradasAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var recorrencias = await Dados.ListarAsync(Dados.Ler<Recorrencia>().Where(r => r.Ativa), ct).ConfigureAwait(false);
        var resultado = new List<(DateOnly, decimal)>();
        foreach (var r in recorrencias)
        {
            var geradas = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.RecorrenciaId == r.Id).Select(t => t.ChaveDeOrigem!), ct).ConfigureAwait(false)).ToHashSet();
            foreach (var c in r.CompetenciasAte(ate))
            {
                var dia = calendario.ProximoDiaUtil(r.VencimentoDa(c));
                if (dia >= de && dia <= ate && !geradas.Contains(r.ChaveDa(c)))
                {
                    resultado.Add((dia, r.Natureza == NaturezaDoTitulo.Receber ? r.Valor : -r.Valor));
                }
            }
        }

        return resultado;
    }

    private static IEnumerable<(DateOnly De, DateOnly Ate, string Rotulo)> Periodos(DateOnly inicio, DateOnly fim, AgrupamentoDoFluxo agrupamento)
    {
        var de = inicio;
        while (de <= fim)
        {
            var ate = agrupamento switch
            {
                AgrupamentoDoFluxo.Dia => de,
                AgrupamentoDoFluxo.Semana => de.AddDays(6),
                _ => new DateOnly(de.Year, de.Month, 1).AddMonths(1).AddDays(-1),
            };
            if (ate > fim)
            {
                ate = fim;
            }

            var rotulo = agrupamento switch
            {
                AgrupamentoDoFluxo.Dia => $"{de:dd/MM}",
                AgrupamentoDoFluxo.Semana => de == ate ? $"{de:dd/MM}" : ate.DayNumber - de.DayNumber == 1 ? $"{de:dd} e {ate:dd/MM}" : $"{de:dd} a {ate:dd/MM}",
                _ => GuardiaoDoPeriodo.NomeDoMes(de.Year, de.Month),
            };
            yield return (de, ate, rotulo);
            de = ate.AddDays(1);
        }
    }

    /// <summary>
    /// Valores do mês por categoria (positivo = receita na receita, despesa na despesa): títulos pela
    /// competência; juros, multa e desconto dos movimentos pela data; tarifa e diferença de caixa pela data.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> ValoresPorCategoriaAsync(DateOnly mes, List<Categoria> plano, CancellationToken ct)
    {
        var fim = mes.AddMonths(1).AddDays(-1);
        var valores = new Dictionary<Guid, decimal>();
        var titulos = await Dados.ListarAsync(
            Dados.Ler<Titulo>().Where(t => t.CanceladoEm == null && t.Competencia == mes)
                .Select(t => new { t.CategoriaId, Valor = Dados.Ler<Parcela>().Where(p => p.TituloId == t.Id).Sum(p => p.Valor) })
                .GroupBy(x => x.CategoriaId).Select(g => new { Categoria = g.Key, Valor = g.Sum(x => x.Valor) }), ct).ConfigureAwait(false);
        foreach (var t in titulos)
        {
            valores[t.Categoria] = valores.GetValueOrDefault(t.Categoria) + t.Valor;
        }

        // Ajuste de valor (glosa, recurso) feito com a competência do título já fechada conta no mês do ajuste: o valor da
        // parcela já mudou, então sai da competência do título e entra na do ajuste. Mês fechado não muda de resultado.
        var deslocados = await Dados.ListarAsync(
            Dados.Ler<AjusteDeValorDoTitulo>()
                .Join(Dados.Ler<Titulo>(), a => a.TituloId, t => t.Id, (a, t) => new { a.Valor, a.Competencia, Doc = t.Competencia, t.CategoriaId, t.CanceladoEm })
                .Where(x => x.CanceladoEm == null && x.Competencia != x.Doc && (x.Competencia == mes || x.Doc == mes)), ct).ConfigureAwait(false);
        foreach (var d in deslocados)
        {
            var sinal = d.Competencia == mes ? 1m : -1m;
            valores[d.CategoriaId] = valores.GetValueOrDefault(d.CategoriaId) + (sinal * d.Valor);
        }

        Guid? Papel(PapelDaCategoria p) => plano.FirstOrDefault(c => c.Papel == p)?.Id;
        var encargos = await Dados.ListarAsync(
            Dados.Ler<Movimento>().Where(m => m.TituloId != null && m.Data >= mes && m.Data <= fim && (m.Juros != 0 || m.Multa != 0 || m.Desconto != 0))
                .Join(Dados.Ler<Titulo>(), m => m.TituloId, t => t.Id, (m, t) => new { t.Natureza, Encargo = m.Juros + m.Multa, m.Desconto })
                .GroupBy(x => x.Natureza).Select(g => new { Natureza = g.Key, Encargo = g.Sum(x => x.Encargo), Desconto = g.Sum(x => x.Desconto) }), ct).ConfigureAwait(false);
        foreach (var e in encargos)
        {
            var receber = e.Natureza == NaturezaDoTitulo.Receber;
            if (e.Encargo != 0 && Papel(receber ? PapelDaCategoria.JurosEMultasRecebidos : PapelDaCategoria.JurosEMultasPagos) is { } ce)
            {
                valores[ce] = valores.GetValueOrDefault(ce) + e.Encargo;
            }

            if (e.Desconto != 0 && Papel(receber ? PapelDaCategoria.DescontosConcedidos : PapelDaCategoria.DescontosObtidos) is { } cd)
            {
                valores[cd] = valores.GetValueOrDefault(cd) + e.Desconto;
            }
        }

        var avulsos = await Dados.ListarAsync(
            Dados.Ler<Movimento>().Where(m => m.TituloId == null && m.CategoriaId != null && m.Data >= mes && m.Data <= fim)
                .GroupBy(m => m.CategoriaId!.Value).Select(g => new { Categoria = g.Key, Valor = g.Sum(m => m.Valor) }), ct).ConfigureAwait(false);
        var natureza = plano.ToDictionary(c => c.Id, c => c.Natureza);
        foreach (var a in avulsos)
        {
            var v = natureza.GetValueOrDefault(a.Categoria) == NaturezaDaCategoria.Despesa ? -a.Valor : a.Valor;
            valores[a.Categoria] = valores.GetValueOrDefault(a.Categoria) + v;
        }

        return valores.Where(kv => kv.Value != 0 && natureza.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
    }
}
