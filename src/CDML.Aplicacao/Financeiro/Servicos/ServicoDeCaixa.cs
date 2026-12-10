using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>Caixa por operador: abertura, suprimento, sangria, fechamento com conferência e reabertura pelo gestor.</summary>
public sealed class ServicoDeCaixa(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ServicoDeMovimentos movimentos)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeCaixa
{
    public Task<Resultado<Guid>> AbrirAsync(Guid contaFinanceiraId, decimal contado, string? justificativa = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.OperarCaixa, async () =>
        {
            var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == contaFinanceiraId), "Caixa não encontrado.", "conta", ct).ConfigureAwait(false);
            if (conta.Tipo != TipoDeContaFinanceira.CaixaFisico)
            {
                throw new RegraVioladaException($"\"{conta.Nome}\" não é um caixa em espécie: escolha um caixa.", "conta");
            }

            conta.ConferirMovimento(Hoje);
            await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
            var aberta = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.FechadaEm == null && (s.ContaFinanceiraId == contaFinanceiraId || s.OperadorId == Usuario.Id)), ct).ConfigureAwait(false);
            if (aberta is not null)
            {
                throw new RegraVioladaException(
                    aberta.OperadorId == Usuario.Id
                        ? "Você já tem um caixa aberto: feche-o antes de abrir outro."
                        : $"Este caixa está aberto por {aberta.OperadorNome}: ele precisa fechar antes.",
                    "conta");
            }

            var esperado = await movimentos.SaldoDaContaAsync(conta, ct).ConfigureAwait(false);
            var sessao = SessaoDeCaixa.Abrir(conta.Id, Autor, esperado, contado, justificativa, Hoje, Agora);
            Dados.Adicionar(sessao);
            if (sessao.DiferencaNaAbertura != 0)
            {
                var categoria = await CategoriaDoPapelAsync(PapelDaCategoria.DiferencaDeCaixa, ct).ConfigureAwait(false);
                Dados.Adicionar(Movimento.DeDiferencaDeCaixa(conta.Id, Hoje, sessao.DiferencaNaAbertura, categoria, sessao.Id, justificativa!.Trim() + " (na abertura)", Autor, Agora));
            }

            Auditar("caixa.aberto", nameof(SessaoDeCaixa), sessao.Id,
                $"Caixa {conta.Nome} aberto com {Moeda(contado)}" + (sessao.DiferencaNaAbertura != 0 ? $" (esperado {Moeda(esperado)}, diferença {Moeda(sessao.DiferencaNaAbertura)})" : string.Empty), justificativa);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return sessao.Id;
        }, ct);

    public Task<Resultado<Guid>> RegistrarSuprimentoAsync(Guid contaDeOrigemId, decimal valor, string? descricao = null, Guid? chaveDeIdempotencia = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.OperarCaixa, async () =>
        {
            var sessao = await MinhaSessaoAsync(ct).ConfigureAwait(false);
            var (saida, _) = await movimentos.PrepararTransferenciaAsync(contaDeOrigemId, sessao.ContaFinanceiraId, Hoje, valor, descricao, EspecieDeTransferencia.Suprimento, chaveDeIdempotencia, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return saida.Id;
        }, ct);

    public Task<Resultado<Guid>> RegistrarSangriaAsync(Guid contaDeDestinoId, decimal valor, string? descricao = null, Guid? chaveDeIdempotencia = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.OperarCaixa, async () =>
        {
            var sessao = await MinhaSessaoAsync(ct).ConfigureAwait(false);
            var (saida, _) = await movimentos.PrepararTransferenciaAsync(sessao.ContaFinanceiraId, contaDeDestinoId, Hoje, valor, descricao, EspecieDeTransferencia.Sangria, chaveDeIdempotencia, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return saida.Id;
        }, ct);

    public Task<Resultado<SituacaoDoCaixa>> FecharAsync(decimal contado, string? justificativa = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.OperarCaixa, async () =>
        {
            var sessao = await MinhaSessaoAsync(ct, rastrear: true).ConfigureAwait(false);
            var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == sessao.ContaFinanceiraId), "Caixa não encontrado.", null, ct).ConfigureAwait(false);
            await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
            var esperado = await movimentos.SaldoDaContaAsync(conta, ct).ConfigureAwait(false);
            var diferenca = sessao.Fechar(esperado, contado, justificativa, Autor, Agora);
            if (diferenca != 0)
            {
                var categoria = await CategoriaDoPapelAsync(PapelDaCategoria.DiferencaDeCaixa, ct).ConfigureAwait(false);
                Dados.Adicionar(Movimento.DeDiferencaDeCaixa(conta.Id, Hoje, diferenca, categoria, sessao.Id, justificativa!.Trim(), Autor, Agora));
            }

            Auditar("caixa.fechado", nameof(SessaoDeCaixa), sessao.Id,
                $"Caixa {conta.Nome} fechado: contado {Moeda(contado)}, esperado {Moeda(esperado)}" + (diferenca != 0 ? $", diferença {Moeda(diferenca)}" : ", sem diferença"), justificativa);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return (await MontarAsync(sessao.Id, ct).ConfigureAwait(false))!;
        }, ct);

    public Task<Resultado> ReabrirAsync(Guid sessaoId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.ReabrirCaixa, async () =>
        {
            var sessao = await ObterAsync(Dados.Consultar<SessaoDeCaixa>().Where(s => s.Id == sessaoId), "Sessão de caixa não encontrada.", null, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.ContaFinanceiraId == sessao.ContaFinanceiraId && s.FechadaEm == null), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Há outro caixa aberto nesta gaveta: ele precisa ser fechado antes.", "caixa");
            }

            await ConferirPeriodoAsync(DiaEmBrasilia.De(sessao.FechadaEm!.Value), "data", ct).ConfigureAwait(false);
            sessao.Reabrir(motivo, Autor, Agora);
            Auditar("caixa.reaberto", nameof(SessaoDeCaixa), sessao.Id, $"Caixa de {sessao.OperadorNome} reaberto", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<SituacaoDoCaixa?> ObterMeuCaixaAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var id = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.OperadorId == Usuario.Id && s.FechadaEm == null).Select(s => (Guid?)s.Id), ct).ConfigureAwait(false);
        return id is null ? null : await MontarAsync(id.Value, ct).ConfigureAwait(false);
    }

    public Task<SituacaoDoCaixa?> ObterSessaoAsync(Guid sessaoId, CancellationToken ct = default)
    {
        ExigirVer();
        return MontarAsync(sessaoId, ct);
    }

    public async Task<IReadOnlyList<ItemDeSessaoDeCaixa>> ListarSessoesAsync(DateOnly inicio, DateOnly fim, Guid? contaFinanceiraId = null, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<SessaoDeCaixa>().Where(s => s.DataDeAbertura >= inicio && s.DataDeAbertura <= fim);
        if (contaFinanceiraId is { } conta)
        {
            q = q.Where(s => s.ContaFinanceiraId == conta);
        }

        var lista = await Dados.ListarAsync(
            q.OrderByDescending(s => s.AbertaEm).Join(Dados.Ler<ContaFinanceira>(), s => s.ContaFinanceiraId, c => c.Id, (s, c) => new { s, c.Nome }), ct).ConfigureAwait(false);
        return lista.Select(x => new ItemDeSessaoDeCaixa(x.s.Id, x.Nome, x.s.OperadorNome, x.s.AbertaEm, x.s.FechadaEm, x.s.DiferencaNoFechamento, x.s.JustificativaNoFechamento, x.s.ReabertaEm is not null)).ToList();
    }

    private async Task<SessaoDeCaixa> MinhaSessaoAsync(CancellationToken ct, bool rastrear = false)
    {
        var q = (rastrear ? Dados.Consultar<SessaoDeCaixa>() : Dados.Ler<SessaoDeCaixa>()).Where(s => s.OperadorId == Usuario.Id && s.FechadaEm == null);
        return await Dados.PrimeiroAsync(q, ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("Você não tem caixa aberto: abra o seu caixa primeiro.", "caixa");
    }

    private async Task<SituacaoDoCaixa?> MontarAsync(Guid sessaoId, CancellationToken ct)
    {
        var s = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(x => x.Id == sessaoId), ct).ConfigureAwait(false);
        if (s is null)
        {
            return null;
        }

        var conta = await Dados.PrimeiroAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == s.ContaFinanceiraId), ct).ConfigureAwait(false);
        var movs = await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.SessaoDeCaixaId == sessaoId).OrderBy(m => m.RegistradoEm), ct).ConfigureAwait(false);
        var operacionais = movs.Where(m => m.Tipo != TipoDeMovimento.DiferencaDeCaixa).ToList();
        var esperado = s.Aberta && conta is not null ? await movimentos.SaldoDaContaAsync(conta, ct).ConfigureAwait(false) : s.SaldoEsperadoNoFechamento ?? 0m;
        return new SituacaoDoCaixa(
            s.Id, s.ContaFinanceiraId, conta?.Nome ?? "—", s.OperadorNome, s.Aberta, s.AbertaEm, s.ContadoNaAbertura,
            operacionais.Where(m => m.Valor > 0).Sum(m => m.Valor), -operacionais.Where(m => m.Valor < 0).Sum(m => m.Valor), esperado,
            s.FechadaEm, s.ContadoNoFechamento, s.DiferencaNoFechamento, s.JustificativaNoFechamento,
            movs.Select(m => new MovimentoDoCaixa(m.Id, m.RegistradoEm, m.Descricao, m.Tipo, m.Valor, m.EstornadoPorId is not null)).ToList());
    }
}

/// <summary>Fechamento de mês: conferência, fechar (trava o período) e reabrir (gestor, com motivo).</summary>
public sealed class ServicoDeFechamentoDeMes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeFechamentoDeMes
{
    public async Task<ConferenciaDoFechamento> ConferirAsync(int ano, int mes, CancellationToken ct = default)
    {
        ExigirVer();
        var impedimentos = new List<string>();
        var avisos = new List<string>();
        if (mes is < 1 or > 12)
        {
            return new ConferenciaDoFechamento(ano, mes, ["Mês inválido."], []);
        }

        var inicio = new DateOnly(ano, mes, 1);
        var fim = inicio.AddMonths(1).AddDays(-1);
        if (fim >= Hoje)
        {
            impedimentos.Add($"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} ainda não terminou.");
        }

        if (await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == ano && f.Mes == mes && f.ReabertoEm == null), ct).ConfigureAwait(false))
        {
            impedimentos.Add($"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} já está fechado.");
        }

        // D061 (dossiê, 20/11): a frase diz desde quando ("desde 19/11"), não "desde o mês". A data de abertura já é o dia da
        // clínica (o Relogio.Hoje de quem abriu), então não há fuso a converter.
        var caixas = await Dados.ListarAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.FechadaEm == null && s.DataDeAbertura <= fim)
            .Select(s => new { s.DataDeAbertura }).Distinct(), ct).ConfigureAwait(false);
        foreach (var c in caixas)
        {
            // v118 (L9, regra do dono de 26/11): o caixa não se fecha à mão; o dia fecha sozinho às 00h05.
            var dia = c.DataDeAbertura.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture);
            // Caixa de dia passado ainda aberto é falha da rodada das 00h05: a frase tem de dizer, é o único sinal para a gestão.
            impedimentos.Add(c.DataDeAbertura < Hoje
                ? $"O caixa de {dia} não fechou sozinho: o fechamento automático tenta de novo à 00h05 ou quando o sistema reinicia; se continuar, avise o suporte."
                : $"O dia {dia} ainda não terminou: ele fecha sozinho às 00h05.");
        }

        var semPar = await Dados.ContarAsync(Dados.Ler<LinhaDoExtrato>().Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar && l.Data >= inicio && l.Data <= fim), ct).ConfigureAwait(false);
        if (semPar > 0)
        {
            avisos.Add($"{Plural.Contagem(semPar, "linha", "linhas")} do extrato do mês sem lançamento correspondente na conciliação.");
        }

        var pagarEmAberto = await Dados.ContarAsync(Dados.Ler<Parcela>().Where(p => p.Vencimento >= inicio && p.Vencimento <= fim && p.ValorBaixado < p.Valor)
            .Join(Dados.Ler<Titulo>().Where(t => t.Natureza == NaturezaDoTitulo.Pagar && t.CanceladoEm == null), p => p.TituloId, t => t.Id, (p, t) => p.Id), ct).ConfigureAwait(false);
        if (pagarEmAberto > 0)
        {
            avisos.Add($"{Plural.Contagem(pagarEmAberto, "conta a pagar do mês ainda está", "contas a pagar do mês ainda estão")} em aberto.");
        }

        var anterior = inicio.AddMonths(-1);
        var temMovimentoAnterior = await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(m => m.Data < inicio), ct).ConfigureAwait(false);
        if (temMovimentoAnterior && !await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == anterior.Year && f.Mes == anterior.Month && f.ReabertoEm == null), ct).ConfigureAwait(false))
        {
            avisos.Add($"{GuardiaoDoPeriodo.NomeDoMes(anterior.Year, anterior.Month)} ainda está aberto.");
        }

        return new ConferenciaDoFechamento(ano, mes, impedimentos, avisos);
    }

    public Task<Resultado> FecharAsync(int ano, int mes, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharMes, async () =>
        {
            var conferencia = await ConferirAsync(ano, mes, ct).ConfigureAwait(false);
            if (!conferencia.PodeFechar)
            {
                throw new RegraVioladaException(string.Join(' ', conferencia.Impedimentos), "mes");
            }

            var f = FechamentoDeMes.Fechar(ano, mes, Hoje, Autor, Agora);
            Dados.Adicionar(f);
            Auditar("mes.fechado", nameof(FechamentoDeMes), f.Id, $"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} fechado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            EsquecerMesesFechados();
        }, ct);

    public Task<Resultado> ReabrirAsync(int ano, int mes, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.ReabrirMes, async () =>
        {
            var f = await ObterAsync(Dados.Consultar<FechamentoDeMes>().Where(x => x.Ano == ano && x.Mes == mes && x.ReabertoEm == null),
                $"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} não está fechado.", "mes", ct).ConfigureAwait(false);
            f.Reabrir(motivo, Autor, Agora);
            Auditar("mes.reaberto", nameof(FechamentoDeMes), f.Id, $"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} reaberto", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            EsquecerMesesFechados();
        }, ct);

    public async Task<IReadOnlyList<SituacaoDoMes>> ListarAsync(int meses = 12, CancellationToken ct = default)
    {
        ExigirVer();
        var todos = await Dados.ListarAsync(Dados.Ler<FechamentoDeMes>().OrderBy(f => f.FechadoEm), ct).ConfigureAwait(false);
        var lista = new List<SituacaoDoMes>();
        var mesAtual = new DateOnly(Hoje.Year, Hoje.Month, 1);
        // D053: meses antes do primeiro movimento não existem para a clínica; a lista começa nele (o mês atual sempre aparece,
        // e um mês com fechamento registrado também, mesmo sem movimento).
        var primeiro = await Dados.PrimeiroAsync(Dados.Ler<Movimento>().OrderBy(x => x.Data).Select(x => (DateOnly?)x.Data), ct).ConfigureAwait(false);
        var inicioDoUso = primeiro is { } p ? new DateOnly(p.Year, p.Month, 1) : mesAtual;
        for (var i = 0; i < Math.Clamp(meses, 1, 120); i++)
        {
            var m = mesAtual.AddMonths(-i);
            var doMes = todos.Where(f => f.Ano == m.Year && f.Mes == m.Month).ToList();
            if (m < inicioDoUso && doMes.Count == 0) continue;
            var vigente = doMes.FirstOrDefault(f => f.Vigente);
            var historico = doMes.SelectMany(f => new[] { $"Fechado em {f.FechadoEm:dd/MM/yyyy HH:mm} por {f.FechadoPorNome}" }
                .Concat(f.ReabertoEm is { } r ? [$"Reaberto em {r:dd/MM/yyyy HH:mm} por {f.ReabertoPorNome}: {f.MotivoDaReabertura}"] : Array.Empty<string>())).ToList();
            // Aberto de novo depois de fechado: a última reabertura vai para a tela (G16), não só para a trilha.
            var reaberto = vigente is null ? doMes.Where(f => f.ReabertoEm is not null).MaxBy(f => f.ReabertoEm) : null;
            lista.Add(new SituacaoDoMes(m.Year, m.Month, GuardiaoDoPeriodo.NomeDoMes(m.Year, m.Month), vigente is not null, vigente?.FechadoEm, vigente?.FechadoPorNome, historico,
                reaberto is { ReabertoEm: { } em } ? new ReaberturaDoMes(reaberto.ReabertoPorNome ?? "–", em, reaberto.MotivoDaReabertura ?? string.Empty) : null));
        }

        return lista;
    }
}
