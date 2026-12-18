using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

#pragma warning disable CA1304, CA1311, CA1862 // ToUpper dentro de expressão traduzida para SQL (upper do PostgreSQL).

public sealed class ConsultasDoFinanceiro(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IConsultasDoFinanceiro
{
    public async Task<PainelFinanceiro> ObterPainelAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var abertas = BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados));
        async Task<TotalComQuantidade> TotalAsync(IQueryable<ParcelaComTitulo> q)
        {
            var r = await Dados.PrimeiroAsync(q.GroupBy(_ => 1).Select(g => new { Valor = g.Sum(p => p.Valor - p.ValorBaixado), Qtd = g.Count(), Min = g.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
            return r is null ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(r.Valor, r.Qtd, r.Min);
        }

        var receberVencido = await TotalAsync(abertas.Where(p => p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte != TipoDeContraparte.Paciente && p.Vencimento < hoje)).ConfigureAwait(false);
        // v122 (R2-6): o paciente paga no ato e não tem "vencido"; o que ele deixou em aberto há mais de 1 dia vem numa linha à parte.
        var pacientesEmAberto = await TotalAsync(abertas.Where(p => p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente && p.Vencimento < hoje.AddDays(-1))).ConfigureAwait(false);
        var receberHoje = await TotalAsync(abertas.Where(p => p.Natureza == NaturezaDoTitulo.Receber && p.Vencimento == hoje)).ConfigureAwait(false);
        var pagarHoje = await TotalAsync(abertas.Where(p => p.Natureza == NaturezaDoTitulo.Pagar && p.Vencimento == hoje)).ConfigureAwait(false);
        var pagarVencido = await TotalAsync(abertas.Where(p => p.Natureza == NaturezaDoTitulo.Pagar && p.Vencimento < hoje)).ConfigureAwait(false);

        var contas = await SaldosAsync(ct).ConfigureAwait(false);
        var conferidoAte = contas.Where(c => c.ConciliadoAte is not null).Select(c => c.ConciliadoAte).Min();

        var inicioDoMes = new DateOnly(hoje.Year, hoje.Month, 1);
        var fimDoMes = inicioDoMes.AddMonths(1).AddDays(-1);
        var doMes = BaseDeLeitura.SemTransferencias(Dados.Ler<Movimento>().Where(m => m.Data >= inicioDoMes && m.Data <= fimDoMes));
        // v122 (R2-1): o que entrou e saiu no mês para em hoje, como o RDO, as Metas e o Resultado; lançamento com data à frente ainda não aconteceu.
        var entradas = await Dados.SomarAsync(BaseDeLeitura.EntrouNoPeriodo(Dados.Ler<Movimento>(), inicioDoMes, hoje).Select(m => m.Valor), ct).ConfigureAwait(false);
        var saidas = -await Dados.SomarAsync(BaseDeLeitura.Saidas(doMes.Where(m => m.Data <= hoje)).Select(m => m.Valor), ct).ConfigureAwait(false);
        var previstoReceber = BaseDeLeitura.Parcelas(Dados).Where(p => !p.Cancelado && p.Natureza == NaturezaDoTitulo.Receber && p.Vencimento >= inicioDoMes && p.Vencimento <= fimDoMes);
        var previstoNoMes = await Dados.SomarAsync(previstoReceber.Select(p => p.Valor), ct).ConfigureAwait(false);
        var realizadoPorDia = (await Dados.ListarAsync(BaseDeLeitura.Entradas(doMes).GroupBy(m => m.Data).Select(g => new { Dia = g.Key, Valor = g.Sum(m => m.Valor) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Dia, x => x.Valor);
        var previstoPorDia = (await Dados.ListarAsync(previstoReceber.GroupBy(p => p.Vencimento).Select(g => new { Dia = g.Key, Valor = g.Sum(p => p.Valor) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Dia, x => x.Valor);
        var diaADia = Enumerable.Range(0, fimDoMes.Day).Select(i => inicioDoMes.AddDays(i))
            .Select(d => new PontoDiario(d, realizadoPorDia.GetValueOrDefault(d), previstoPorDia.GetValueOrDefault(d))).ToList();

        var convenios = await SaldoPorContraparteAsync(NaturezaDoTitulo.Receber, TipoDeContraparte.Convenio, ct).ConfigureAwait(false);
        var topConvenios = convenios.Take(4).ToList();
        if (convenios.Count > 4)
        {
            var resto = convenios.Skip(4).ToList();
            topConvenios.Add(new AReceberPorContraparte(null, $"Outros {resto.Count} convênios", resto.Sum(c => c.Valor), resto.Any(c => c.TemVencido)));
        }

        var pendencias = await PendenciasAsync(config, pagarVencido, receberVencido, ct).ConfigureAwait(false);
        PassoSeguinte? passo = null;
        if (contas.Count == 0)
        {
            passo = new PassoSeguinte(TiposDePendencia.CadastrarContas, "Cadastre as contas bancárias e o caixa para começar a registrar recebimentos e pagamentos.", "Cadastrar contas");
        }
        else if (!await Dados.ExisteAsync(Dados.Ler<Categoria>(), ct).ConfigureAwait(false))
        {
            passo = new PassoSeguinte(TiposDePendencia.CriarPlanoDeContas, "Crie o plano de contas inicial: é ele que organiza o resultado do mês.", "Criar plano de contas");
        }
        else if (pendencias.Count > 0)
        {
            passo = new PassoSeguinte(pendencias[0].Tipo, pendencias[0].Frase, pendencias[0].Acao, pendencias[0].ReferenciaId);
        }

        return new PainelFinanceiro(hoje, receberVencido, receberHoje, pagarHoje, pagarVencido, contas.Sum(c => c.Saldo), contas, conferidoAte,
            entradas, saidas, entradas - saidas, previstoNoMes, diaADia, topConvenios, pendencias, passo?.Frase, passo, pacientesEmAberto);
    }

    public async Task<ListaDeTitulos> ListarTitulosAsync(FiltroDeTitulos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirVer();
        var hoje = Hoje;
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var teto = config.LimiteDeAprovacao ?? decimal.MaxValue;
        var q = BaseDeLeitura.Filtrar(BaseDeLeitura.Parcelas(Dados), filtro);

        var abertas = q.Where(p => !p.Cancelado && p.ValorBaixado < p.Valor);
        var contadores = new ContadoresDeTitulos(
            await Dados.ContarAsync(abertas, ct).ConfigureAwait(false),
            await Dados.ContarAsync(abertas.Where(p => p.Vencimento < hoje && !(p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente)), ct).ConfigureAwait(false),
            await Dados.ContarAsync(abertas.Where(p => p.ValorBaixado > 0), ct).ConfigureAwait(false),
            await Dados.ContarAsync(q.Where(p => !p.Cancelado && p.ValorBaixado >= p.Valor), ct).ConfigureAwait(false),
            await Dados.ContarAsync(q.Where(p => !p.Cancelado), ct).ConfigureAwait(false),
            filtro.Natureza == NaturezaDoTitulo.Pagar ? await Dados.ContarAsync(abertas.Where(p => p.Valor > teto && p.AprovadaEm == null && p.RecusadaEm == null), ct).ConfigureAwait(false) : 0);

        var filtrada = filtro.Situacao switch
        {
            SituacaoNoFiltro.EmAberto => abertas,
            // v115 (dono, 06/12/2026): o paciente paga no ato; "conta de paciente vencida" não existe. Vencido é de convênio e de fornecedor.
            SituacaoNoFiltro.Vencidos => abertas.Where(p => p.Vencimento < hoje && !(p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente)),
            SituacaoNoFiltro.EmParte => abertas.Where(p => p.ValorBaixado > 0),
            SituacaoNoFiltro.Quitados => q.Where(p => !p.Cancelado && p.ValorBaixado >= p.Valor),
            SituacaoNoFiltro.AguardandoAprovacao => abertas.Where(p => p.Natureza == NaturezaDoTitulo.Pagar && p.Valor > teto && p.AprovadaEm == null && p.RecusadaEm == null),
            SituacaoNoFiltro.Cancelados => q.Where(p => p.Cancelado),
            _ => q.Where(p => !p.Cancelado),
        };
        var total = await Dados.ContarAsync(filtrada, ct).ConfigureAwait(false);
        var saldoDoFiltro = await Dados.SomarAsync(filtrada.Where(p => !p.Cancelado).Select(p => p.Valor - p.ValorBaixado), ct).ConfigureAwait(false);
        var ordenada = filtro.Ordem switch
        {
            OrdemDosTitulos.VencimentoDecrescente => filtrada.OrderByDescending(p => p.Vencimento).ThenBy(p => p.Contraparte),
            OrdemDosTitulos.Valor => filtrada.OrderByDescending(p => p.Valor - p.ValorBaixado).ThenBy(p => p.Vencimento),
            OrdemDosTitulos.Contraparte => filtrada.OrderBy(p => p.Contraparte).ThenBy(p => p.Vencimento),
            _ => filtrada.OrderBy(p => p.Vencimento).ThenBy(p => p.Contraparte),
        };
        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 1, 500);
        var pagina = Math.Max(1, filtro.Pagina);
        var itens = (await Dados.ListarAsync(ordenada.ThenBy(p => p.ParcelaId).Skip((pagina - 1) * tamanho).Take(tamanho), ct).ConfigureAwait(false))
            .Select(p => BaseDeLeitura.ParaLinha(p, hoje, config.LimiteDeAprovacao)).ToList();
        return new ListaDeTitulos(new Pagina<LinhaDeTitulo>(itens, total, pagina, tamanho), contadores, itens.Sum(i => i.Saldo), saldoDoFiltro);
    }

    public async Task<ResumoDeTitulos> ObterResumoAsync(NaturezaDoTitulo natureza, int ano, int mes, CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var teto = config.LimiteDeAprovacao ?? decimal.MaxValue;
        var inicio = new DateOnly(ano, mes, 1);
        var fim = inicio.AddMonths(1).AddDays(-1);
        var abertas = BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Natureza == natureza);
        async Task<TotalComQuantidade> TotalAsync(IQueryable<ParcelaComTitulo> q)
        {
            var r = await Dados.PrimeiroAsync(q.GroupBy(_ => 1).Select(g => new { Valor = g.Sum(p => p.Valor - p.ValorBaixado), Qtd = g.Count(), Min = g.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
            return r is null ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(r.Valor, r.Qtd, r.Min);
        }

        var sinal = natureza == NaturezaDoTitulo.Receber ? 1m : -1m;
        var titulosDaNatureza = Dados.Ler<Titulo>().Where(t => t.Natureza == natureza).Select(t => t.Id);
        var baixado = sinal * await Dados.SomarAsync(
            Dados.Ler<Movimento>().Where(m => m.TituloId != null && titulosDaNatureza.Contains(m.TituloId.Value) && m.Data >= inicio && m.Data <= fim).Select(m => m.Valor), ct).ConfigureAwait(false);
        return new ResumoDeTitulos(
            natureza,
            await TotalAsync(abertas.Where(p => p.Vencimento == hoje)).ConfigureAwait(false),
            await TotalAsync(abertas.Where(p => p.Vencimento < hoje)).ConfigureAwait(false),
            await TotalAsync(abertas.Where(p => p.Vencimento >= inicio && p.Vencimento <= fim)).ConfigureAwait(false),
            baixado,
            natureza == NaturezaDoTitulo.Pagar ? await TotalAsync(abertas.Where(p => p.Valor > teto && p.AprovadaEm == null && p.RecusadaEm == null)).ConfigureAwait(false) : new TotalComQuantidade(0, 0));
    }

    public async Task<IReadOnlyList<AReceberPorContraparte>> SaldoPorContraparteAsync(NaturezaDoTitulo natureza, TipoDeContraparte? tipo = null, CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var q = BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Natureza == natureza);
        if (tipo is { } t)
        {
            q = q.Where(p => p.TipoDeContraparte == t);
        }

        var lista = await Dados.ListarAsync(
            q.GroupBy(p => new { p.ContraparteId, p.Contraparte })
             .Select(g => new { g.Key.ContraparteId, g.Key.Contraparte, Valor = g.Sum(p => p.Valor - p.ValorBaixado), Vencido = g.Any(p => p.Vencimento < hoje) }), ct).ConfigureAwait(false);
        return lista.OrderByDescending(x => x.Valor).Select(x => new AReceberPorContraparte(x.ContraparteId, x.Contraparte, x.Valor, x.Vencido)).ToList();
    }

    public async Task<DetalheDoTitulo?> ObterTituloAsync(Guid tituloId, CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var t = await Dados.PrimeiroAsync(Dados.Ler<Titulo>().Where(x => x.Id == tituloId), ct).ConfigureAwait(false);
        if (t is null)
        {
            return null;
        }

        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var contraparte = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == t.ContraparteId).Select(c => new { c.Nome, c.Tipo }), ct).ConfigureAwait(false);
        var categoria = await Dados.PrimeiroAsync(Dados.Ler<Categoria>().Where(c => c.Id == t.CategoriaId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "—";
        var centrosIds = t.Rateio.Select(r => r.CentroDeCustoId).ToList();
        var centros = (await Dados.ListarAsync(Dados.Ler<CentroDeCusto>().Where(c => centrosIds.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        var valoresRateio = t.Rateio.Count > 0 ? Dinheiro.Ratear(t.ValorTotal, t.Rateio.Select(r => r.Percentual).ToList()) : [];
        var rateio = t.Rateio.Select((r, i) => new RateioNoDetalhe(r.CentroDeCustoId, centros.GetValueOrDefault(r.CentroDeCustoId, "—"), r.Percentual, valoresRateio[i])).ToList();

        var movs = await Dados.ListarAsync(
            Dados.Ler<Movimento>().Where(m => m.TituloId == tituloId).OrderBy(m => m.Data).ThenBy(m => m.RegistradoEm)
                .Select(m => new
                {
                    M = m,
                    Conta = Dados.Ler<ContaFinanceira>().Where(c => c.Id == m.ContaFinanceiraId).Select(c => c.Nome).FirstOrDefault(),
                    Forma = Dados.Ler<FormaDePagamento>().Where(f => f.Id == m.FormaDePagamentoId).Select(f => f.Nome).FirstOrDefault(),
                    Recibo = Dados.Ler<Recibo>().Where(r => r.MovimentoId == m.Id).Select(r => (long?)r.Numero).FirstOrDefault(),
                }), ct).ConfigureAwait(false);
        var movimentos = movs.Select(x => new MovimentoNoDetalhe(x.M.Id, x.M.ParcelaId, x.M.Data, x.M.Tipo, x.Conta ?? "—", x.Forma, x.M.Valor, x.M.ValorPrincipal, x.M.Juros, x.M.Multa, x.M.Desconto,
            x.M.EstornadoPorId is not null, x.M.EstornoDeId is not null, x.M.MotivoDoEstorno, x.M.LinhaDoExtratoId is not null, x.Recibo, x.M.RegistradoPorNome, x.M.RegistradoEm)).ToList();
        var parcelas = t.Parcelas.OrderBy(p => p.Numero).Select(p =>
        {
            var situacao = p.Situacao(t.Cancelado, hoje);
            var aprovacao = p.Aprovacao(t.Natureza, config.LimiteDeAprovacao);
            return new ParcelaNoDetalhe(p.Id, p.Numero, p.VencimentoOriginal, p.Vencimento, p.Valor, p.ValorBaixado, t.Cancelado ? 0 : p.Saldo, situacao,
                BaseDeLeitura.Rotulo(t.Natureza, situacao, p.Vencimento, hoje, aprovacao), aprovacao, p.AprovadaPorNome ?? p.RecusadaPorNome, p.MotivoDaRecusa);
        }).ToList();

        var donos = movimentos.Select(m => m.MovimentoId).Append(tituloId).ToList();
        var anexos = await Dados.ListarAsync(Dados.Ler<Anexo>().Where(a => donos.Contains(a.DonoId) && (a.Dono == DonoDoAnexo.Titulo || a.Dono == DonoDoAnexo.Movimento)).OrderBy(a => a.AnexadoEm)
            .Select(a => new ItemDeAnexo(a.Id, a.NomeOriginal, a.TipoDeConteudo, a.Tamanho, a.AnexadoEm, a.AnexadoPorNome)), ct).ConfigureAwait(false);
        var historico = await Dados.ListarAsync(Dados.Ler<RegistroDeAuditoria>().Where(r => r.EntidadeId == tituloId || (r.EntidadeId != null && donos.Contains(r.EntidadeId.Value))).OrderBy(r => r.Momento)
            .Select(r => new EventoDoHistorico(r.Momento, r.UsuarioNome, r.Resumo, r.Motivo)), ct).ConfigureAwait(false);

        return new DetalheDoTitulo(t.Id, t.Natureza, t.ContraparteId, contraparte?.Nome ?? "—", contraparte?.Tipo ?? TipoDeContraparte.Outro, t.Descricao, t.Documento, t.CategoriaId, categoria,
            t.Competencia, t.Origem, t.RecorrenciaId is not null, t.LinhaDigitavel, t.Observacao, t.Encargos.MultaPercentual, t.Encargos.JurosAoMesPercentual, t.ValorTotal,
            t.Parcelas.Sum(p => p.ValorBaixado), t.Cancelado ? 0 : t.Parcelas.Sum(p => p.Saldo), t.Cancelado, t.MotivoDoCancelamento, rateio, parcelas, movimentos, anexos, historico,
            t.CriadoPorNome, t.CriadoEm);
    }

    public async Task<ExtratoDaConta?> ObterExtratoDaContaAsync(Guid contaId, DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        ExigirVer();
        var conta = await Dados.PrimeiroAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == contaId), ct).ConfigureAwait(false);
        if (conta is null)
        {
            return null;
        }

        var anterior = conta.SaldoInicial + await Dados.SomarAsync(Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == contaId && m.Data < inicio).Select(m => m.Valor), ct).ConfigureAwait(false);
        var movs = await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == contaId && m.Data >= inicio && m.Data <= fim).OrderBy(m => m.Data).ThenBy(m => m.RegistradoEm), ct).ConfigureAwait(false);
        var saldo = anterior;
        var linhas = new List<LinhaDoExtratoDaConta>(movs.Count);
        foreach (var m in movs)
        {
            saldo += m.Valor;
            linhas.Add(new LinhaDoExtratoDaConta(m.Id, m.Data, m.Descricao, m.Tipo, m.Valor, saldo, m.LinhaDoExtratoId is not null, m.EstornadoPorId is not null, m.EstornoDeId is not null));
        }

        return new ExtratoDaConta(contaId, conta.Nome, inicio, fim, anterior, movs.Where(m => m.Valor > 0).Sum(m => m.Valor), -movs.Where(m => m.Valor < 0).Sum(m => m.Valor), saldo, linhas);
    }

    public async Task<Pagina<LinhaDaTrilha>> ListarTrilhaAsync(string? entidade = null, Guid? entidadeId = null, int pagina = 1, int tamanhoDaPagina = 50, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<RegistroDeAuditoria>();
        if (!string.IsNullOrWhiteSpace(entidade))
        {
            q = q.Where(r => r.Entidade == entidade);
        }

        if (entidadeId is { } id)
        {
            q = q.Where(r => r.EntidadeId == id);
        }

        var total = await Dados.ContarAsync(q, ct).ConfigureAwait(false);
        var tamanho = Math.Clamp(tamanhoDaPagina, 1, 500);
        var numero = Math.Max(1, pagina);
        var itens = await Dados.ListarAsync(q.OrderByDescending(r => r.Id).Skip((numero - 1) * tamanho).Take(tamanho)
            .Select(r => new LinhaDaTrilha(r.Momento, r.UsuarioNome, r.Acao, r.Entidade, r.EntidadeId, r.Resumo, r.Motivo)), ct).ConfigureAwait(false);
        return new Pagina<LinhaDaTrilha>(itens, total, numero, tamanho);
    }

    private async Task<List<SaldoDeConta>> SaldosAsync(CancellationToken ct)
    {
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
            }), ct).ConfigureAwait(false);
        return lista.Select(c => new SaldoDeConta(c.Id, c.Nome, c.Tipo, c.Saldo,
            c.UltimaLinha is null ? null : c.PrimeiraSemPar is { } p ? p.AddDays(-1) : c.UltimaLinha)).ToList();
    }

    private async Task<List<Pendencia>> PendenciasAsync(ConfiguracaoDoFinanceiro config, TotalComQuantidade pagarVencido, TotalComQuantidade receberVencido, CancellationToken ct)
    {
        var hoje = Hoje;
        var lista = new List<Pendencia>();
        if (pagarVencido.Quantidade > 0)
        {
            lista.Add(new Pendencia(TiposDePendencia.PagarVencidas, "Vencidas", $"{Plural.Contagem(pagarVencido.Quantidade, "conta a pagar vencida", "contas a pagar vencidas")}{Plural.Palavra(pagarVencido.Quantidade, " em", ", a mais antiga em")} {pagarVencido.MaisAntigo:dd/MM}.", pagarVencido.Valor, pagarVencido.MaisAntigo, "Pagar", null,
                pagarVencido.Quantidade, Plural.Palavra(pagarVencido.Quantidade, "Conta a pagar vencida", "Contas a pagar vencidas"), $"{Plural.Palavra(pagarVencido.Quantidade, "Venceu em", "A mais antiga venceu em")} {pagarVencido.MaisAntigo:dd/MM}"));
        }

        if (config.LimiteDeAprovacao is { } teto)
        {
            var aguardando = await Dados.PrimeiroAsync(BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados))
                .Where(p => p.Natureza == NaturezaDoTitulo.Pagar && p.Valor > teto && p.AprovadaEm == null && p.RecusadaEm == null)
                .GroupBy(_ => 1).Select(g => new { Qtd = g.Count(), Valor = g.Sum(p => p.Valor), Min = g.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
            if (aguardando is not null)
            {
                lista.Add(new Pendencia(TiposDePendencia.Aprovar, "Aprovação", $"{Plural.Contagem(aguardando.Qtd, "pagamento", "pagamentos")} acima de {Moeda(teto)} {Plural.Palavra(aguardando.Qtd, "aguarda", "aguardam")} a aprovação do gestor.", aguardando.Valor, aguardando.Min, "Aprovar", null,
                    aguardando.Qtd, Plural.Palavra(aguardando.Qtd, "Pagamento aguardando aprovação", "Pagamentos aguardando aprovação"), $"Acima de {Moeda(teto)}, com o gestor"));
            }
        }

        var semPar = await Dados.PrimeiroAsync(Dados.Ler<LinhaDoExtrato>().Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar)
            .GroupBy(_ => 1).Select(g => new { Qtd = g.Count(), Max = g.Max(l => l.Data) }), ct).ConfigureAwait(false);
        if (semPar is not null)
        {
            lista.Add(new Pendencia(TiposDePendencia.Conciliar, "Extrato", $"{Plural.Contagem(semPar.Qtd, "linha", "linhas")} do extrato sem lançamento correspondente.", null, semPar.Max, "Conferir o extrato", null,
                semPar.Qtd, Plural.Palavra(semPar.Qtd, "Linha do extrato sem par", "Linhas do extrato sem par"), $"{Plural.Palavra(semPar.Qtd, "De", "A mais recente de")} {semPar.Max:dd/MM}"));
        }

        if (receberVencido.Quantidade > 0)
        {
            lista.Add(new Pendencia(TiposDePendencia.ReceberVencidas, "Atrasado", $"{Plural.Contagem(receberVencido.Quantidade, "conta a receber vencida", "contas a receber vencidas")}{Plural.Palavra(receberVencido.Quantidade, " em", ", a mais antiga em")} {receberVencido.MaisAntigo:dd/MM}.", receberVencido.Valor, receberVencido.MaisAntigo, "Ver contas", null,
                receberVencido.Quantidade, Plural.Palavra(receberVencido.Quantidade, "Conta a receber vencida", "Contas a receber vencidas"), $"{Plural.Palavra(receberVencido.Quantidade, "Venceu em", "A mais antiga venceu em")} {receberVencido.MaisAntigo:dd/MM}"));
        }

        var mesPassado = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1);
        var fimMesPassado = mesPassado.AddMonths(1).AddDays(-1);
        if (hoje.Day > 5
            && await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(m => m.Data >= mesPassado && m.Data <= fimMesPassado), ct).ConfigureAwait(false)
            && !await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == mesPassado.Year && f.Mes == mesPassado.Month && f.ReabertoEm == null), ct).ConfigureAwait(false))
        {
            lista.Add(new Pendencia(TiposDePendencia.FecharMes, "Fechamento", $"{GuardiaoDoPeriodo.NomeDoMes(mesPassado.Year, mesPassado.Month)} ainda está aberto: confira e feche o mês.", null, fimMesPassado, "Fechar o mês", null,
                1, "Mês anterior sem fechamento", $"{GuardiaoDoPeriodo.NomeDoMes(mesPassado.Year, mesPassado.Month)} ainda está aberto"));
        }

        if (!config.PixConfigurado)
        {
            lista.Add(new Pendencia(TiposDePendencia.ConfigurarPix, "Configuração", "A chave PIX da clínica não está configurada: o recibo sai sem PIX copia e cola.", null, null, "Configurar", null,
                1, "Chave PIX não configurada", "O recibo sai sem PIX copia e cola"));
        }

        return lista;
    }
}
