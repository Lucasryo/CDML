using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using OQueALinhaCriou = CDML.Aplicacao.Financeiro.OQueALinhaCriou;

namespace CDML.Web.Previa;

public sealed class ContasAPagarDaPrevia(BancoDaPrevia b) : IContasAPagar
{
    public async Task<ListaDeContas> ListarAsync(FiltroDeContas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var todas = b.Contas.OrderBy(c => c.Vencimento).ToList();
            IEnumerable<ContaAPagar> q = todas;
            if (filtro.Busca.Length > 0) q = q.Where(c => (c.Credor + " " + c.Descricao).Contains(filtro.Busca, StringComparison.OrdinalIgnoreCase));
            // As contagens dos filtros seguem a mesma busca da lista (como o motor entrega); os indicadores são da clínica.
            var daBusca = q.ToList();
            q = filtro.Situacao switch
            {
                null => q,
                SituacaoDaConta.EmAberto => q.Where(c => c.Situacao is SituacaoDaConta.EmAberto or SituacaoDaConta.VenceHoje or SituacaoDaConta.Vencida),
                var s => q.Where(c => c.Situacao == s)
            };
            var itens = q.ToList();
            var abertas = todas.Where(c => c.Situacao is SituacaoDaConta.EmAberto or SituacaoDaConta.VenceHoje or SituacaoDaConta.Vencida).ToList();
            var vencidas = todas.Where(c => c.Situacao == SituacaoDaConta.Vencida).ToList();
            var hoje = todas.Where(c => c.Situacao == SituacaoDaConta.VenceHoje).ToList();
            return new(itens,
                new(daBusca.Count(c => c.Situacao is SituacaoDaConta.EmAberto or SituacaoDaConta.VenceHoje or SituacaoDaConta.Vencida), daBusca.Count(c => c.Situacao == SituacaoDaConta.Vencida),
                    daBusca.Count(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao), daBusca.Count(c => c.Situacao == SituacaoDaConta.Paga), daBusca.Count),
                new(hoje.Sum(c => c.Valor), hoje.Count, vencidas.Sum(c => c.Valor), vencidas.Count, vencidas.Count == 0 ? null : vencidas.Min(c => c.Vencimento),
                    todas.Where(c => c.Situacao != SituacaoDaConta.Paga && c.Vencimento.Month == b.Hoje.Month).Sum(c => c.Valor),
                    19870.15m + todas.Where(c => c.Situacao == SituacaoDaConta.Paga && c.Vencimento.Month == b.Hoje.Month).Sum(c => c.Valor),
                    todas.Count(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao)),
                itens.Sum(c => c.Valor));
        }
    }

    public IReadOnlyList<ParcelaProposta> DividirEmParcelas(decimal total, int vezes, DateOnly primeiroVencimento)
    {
        if (total <= 0 || vezes < 1) return [];
        var parte = Math.Floor(total / vezes * 100) / 100;
        var diferenca = total - (parte * vezes);
        return Enumerable.Range(1, vezes).Select(n => new ParcelaProposta(n, primeiroVencimento.AddMonths(n - 1), n == 1 ? parte + diferenca : parte)).ToList();
    }

    public BoletoLido LerBoleto(string linhaDigitavel)
    {
        var d = new string((linhaDigitavel ?? string.Empty).Where(char.IsDigit).ToArray());
        if (d.Length != 47) return new(false, "A linha digitável do boleto tem 47 números. Confira o que foi colado.", null, null, null);
        var fator = int.Parse(d.AsSpan(33, 4), System.Globalization.CultureInfo.InvariantCulture);
        var valor = decimal.Parse(d.AsSpan(37, 10), System.Globalization.CultureInfo.InvariantCulture) / 100m;
        var venc = fator == 0 ? (DateOnly?)null : new DateOnly(2025, 2, 22).AddDays(fator - 1000);
        return new(true, null, valor == 0 ? null : valor, venc, "Banco " + d[..3]);
    }

    public async Task<ResultadoDaAcao> LancarAsync(ComandoDeConta comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var erros = new Dictionary<string, string>();
            var credor = b.Contrapartes.FirstOrDefault(x => x.Id == comando.CredorId);
            if (credor is null) erros[nameof(comando.CredorId)] = "Escolha o credor, ou cadastre um novo.";
            if (string.IsNullOrWhiteSpace(comando.Descricao)) erros[nameof(comando.Descricao)] = "Escreva o que está sendo pago.";
            var cat = b.Categorias.FirstOrDefault(x => x.Id == comando.CategoriaId);
            if (cat is null) erros[nameof(comando.CategoriaId)] = "Escolha a categoria do plano de contas.";
            if (comando.ValorTotal is not > 0) erros[nameof(comando.ValorTotal)] = "Informe o valor total.";
            else if (comando.Parcelas.Count == 0) erros[nameof(comando.Parcelas)] = "Informe o primeiro vencimento.";
            else if (comando.Parcelas.Sum(p => p.Valor) != comando.ValorTotal) erros[nameof(comando.Parcelas)] = $"A soma das parcelas ({Formato.Dinheiro(comando.Parcelas.Sum(p => p.Valor))}) é diferente do total ({Formato.Dinheiro(comando.ValorTotal.Value)}).";
            if (comando.JaPaga is { } paga)
            {
                // "Já foi paga?": as mesmas recusas do motor (LancarAVistaAsync), e a conta entra paga.
                if (comando.Parcelas.Count > 1) erros[nameof(comando.Parcelas)] = "Conta já paga é em uma vez só: escolha 1 vez, ou lance sem pagar.";
                if (paga.Data is not { } dp) erros[nameof(paga.Data)] = "Informe a data do pagamento.";
                else if (dp > b.Hoje) erros[nameof(paga.Data)] = "Data futura. Informe a data em que o valor saiu.";
                if (paga.Forma is null) erros[nameof(paga.Forma)] = "Escolha a forma do pagamento.";
                if (paga.ContaFinanceiraId is null) erros[nameof(paga.ContaFinanceiraId)] = "Escolha de qual conta o dinheiro saiu.";
            }
            if (erros.Count > 0) return ResultadoDaAcao.Recusado("Nada foi lançado. Corrija os campos marcados.", erros);
            if (comando.JaPaga is { Data: { } pagaEm })
            {
                b.Contas.Add(new(Guid.NewGuid(), Guid.NewGuid(), pagaEm, credor!.Nome, comando.Descricao!.Trim(), cat!.Nome, "única", comando.ValorTotal!.Value, SituacaoDaConta.Paga, false));
                return ResultadoDaAcao.Feito($"Conta lançada e paga: {Formato.Dinheiro(comando.ValorTotal.Value)} em {Formato.Data(pagaEm)}.");
            }
            foreach (var p in comando.Parcelas)
                b.Contas.Add(new(Guid.NewGuid(), Guid.NewGuid(), p.Vencimento, credor!.Nome, comando.Descricao!.Trim(), cat!.Nome, comando.Parcelas.Count == 1 ? "única" : $"{p.Numero} de {comando.Parcelas.Count}", p.Valor,
                    b.SituacaoDaContaEm(p.Vencimento), false));
            return ResultadoDaAcao.Feito(comando.Parcelas.Count == 1 ? "Conta lançada." : $"{comando.Parcelas.Count} parcelas lançadas. A primeira vence em {Formato.Data(comando.Parcelas[0].Vencimento)}.");
        }
    }

    public async Task<ResultadoDaAcao> PagarAsync(ComandoDePagamento comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var i = b.Contas.FindIndex(x => x.Id == comando.ContaId);
            if (i < 0) return ResultadoDaAcao.Recusado("A conta não foi encontrada. Nada foi registrado.");
            var conta = b.Contas[i];
            var erros = new Dictionary<string, string>();
            if (conta.Situacao == SituacaoDaConta.AguardandoAprovacao) return ResultadoDaAcao.Recusado("Esta conta aguarda aprovação: aprove antes de registrar o pagamento.");
            if (comando.Data is not { } d) erros[nameof(comando.Data)] = "Informe a data do pagamento.";
            else if (d > b.Hoje) erros[nameof(comando.Data)] = "Data futura. Informe a data em que o valor saiu.";
            if (comando.Forma is null) erros[nameof(comando.Forma)] = "Escolha a forma do pagamento.";
            if (comando.ContaFinanceiraId is null) erros[nameof(comando.ContaFinanceiraId)] = "Escolha de qual conta o dinheiro saiu.";
            if (comando.Desconto is > 0 && comando.Desconto >= conta.Valor) erros[nameof(comando.Desconto)] = "O desconto não pode ser maior que a conta.";
            if (erros.Count > 0) return ResultadoDaAcao.Recusado("Nada foi registrado. Corrija os campos marcados.", erros);
            var total = conta.Valor + (comando.Juros ?? 0) - (comando.Desconto ?? 0);
            b.Contas[i] = conta with { Situacao = SituacaoDaConta.Paga };
            return ResultadoDaAcao.Feito($"Pagamento de {Formato.Dinheiro(total)} registrado.");
        }
    }

    public async Task<ResultadoDaAcao> AprovarAsync(Guid contaId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var i = b.Contas.FindIndex(x => x.Id == contaId);
            if (i < 0 || b.Contas[i].Situacao != SituacaoDaConta.AguardandoAprovacao) return ResultadoDaAcao.Recusado("A conta não está aguardando aprovação.");
            b.Contas[i] = b.Contas[i] with { Situacao = b.SituacaoDaContaEm(b.Contas[i].Vencimento) };
            return ResultadoDaAcao.Feito("Conta aprovada. Ela entra na lista de pagamentos.");
        }
    }

    public async Task<ResultadoDaAcao> EstornarPagamentoAsync(Guid contaId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi estornado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do estorno." });
        lock (b.Trava)
        {
            var i = b.Contas.FindIndex(x => x.Id == contaId);
            if (i < 0 || b.Contas[i].Situacao != SituacaoDaConta.Paga) return ResultadoDaAcao.Recusado("Esta conta não tem pagamento para estornar: recarregue a lista.");
            b.Contas[i] = b.Contas[i] with { Situacao = SituacaoDaConta.EmAberto };
            return ResultadoDaAcao.Feito("Pagamento estornado: a conta voltou a ficar em aberto e o estorno ficou na trilha.");
        }
    }

    public async Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do cancelamento." });
        lock (b.Trava)
        {
            var i = b.Contas.FindIndex(x => x.TituloId == tituloId || x.Id == tituloId);
            if (i < 0) return ResultadoDaAcao.Recusado("Conta não encontrada: recarregue a lista.");
            if (b.Contas[i].Situacao == SituacaoDaConta.Paga) return ResultadoDaAcao.Recusado("Esta conta tem pagamento: estorne antes de cancelar.");
            b.Contas[i] = b.Contas[i] with { Situacao = SituacaoDaConta.Estornada };
            return ResultadoDaAcao.Feito("Conta cancelada: ela continua na trilha, com o motivo.");
        }
    }

    public async Task<ResultadoDaAcao> RecusarAsync(Guid contaId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi recusado.", new Dictionary<string, string> { ["Motivo"] = "Escreva o motivo da recusa: ele chega a quem lançou." });
        lock (b.Trava)
        {
            var i = b.Contas.FindIndex(x => x.Id == contaId);
            if (i < 0 || b.Contas[i].Situacao != SituacaoDaConta.AguardandoAprovacao) return ResultadoDaAcao.Recusado("A conta não está aguardando aprovação.");
            b.Contas[i] = b.Contas[i] with { Situacao = SituacaoDaConta.Estornada };
            return ResultadoDaAcao.Feito("Pagamento recusado. Quem lançou vê o motivo.");
        }
    }

    public async Task<IReadOnlyList<ContaRecorrente>> RecorrentesAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava) return b.Recorrentes.ToList();
    }

    public async Task<ResultadoDaAcao> CriarRecorrenteAsync(ComandoDeRecorrente comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var erros = new Dictionary<string, string>();
            var credor = b.Contrapartes.FirstOrDefault(x => x.Id == comando.CredorId);
            var cat = b.Categorias.FirstOrDefault(x => x.Id == comando.CategoriaId);
            if (credor is null) erros[nameof(comando.CredorId)] = "Escolha o credor.";
            if (string.IsNullOrWhiteSpace(comando.Descricao)) erros[nameof(comando.Descricao)] = "Escreva o que é pago todo mês.";
            if (cat is null) erros[nameof(comando.CategoriaId)] = "Escolha a categoria.";
            if (comando.Valor is not > 0) erros[nameof(comando.Valor)] = "Informe o valor.";
            if (comando.DiaDoVencimento is not (>= 1 and <= 31)) erros[nameof(comando.DiaDoVencimento)] = "Dia de 1 a 31. Em mês mais curto, vale o último dia.";
            if (erros.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo. Corrija os campos marcados.", erros);
            var proximo = new DateOnly(b.Hoje.Year, b.Hoje.Month, Math.Min(comando.DiaDoVencimento!.Value, DateTime.DaysInMonth(b.Hoje.Year, b.Hoje.Month)));
            if (proximo <= b.Hoje) proximo = proximo.AddMonths(1);
            b.Recorrentes.Add(new(Guid.NewGuid(), credor!.Nome, comando.Descricao!.Trim(), cat!.Nome, comando.Valor!.Value, comando.DiaDoVencimento.Value, comando.Frequencia ?? FrequenciaDaRecorrencia.Mensal, proximo, true));
            return ResultadoDaAcao.Feito($"Conta recorrente criada. O primeiro lançamento é em {Formato.Data(proximo)}.");
        }
    }

    public async Task<ResultadoDaAcao> PausarRecorrenteAsync(Guid id, bool pausar, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var i = b.Recorrentes.FindIndex(r => r.Id == id);
            if (i < 0) return ResultadoDaAcao.Recusado("Conta recorrente não encontrada.");
            b.Recorrentes[i] = b.Recorrentes[i] with { Ativa = !pausar };
            return ResultadoDaAcao.Feito(pausar ? "Pausada: nenhum lançamento novo até reativar." : "Reativada.");
        }
    }
}

public sealed class CaixaDaPrevia(BancoDaPrevia b) : ICaixaDoDia
{
    public async Task<CaixaDoDia> LerAsync(DateOnly dia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var movs = b.MovimentosDoCaixa.ToList();
            var dinheiro = b.SaldoInicialDoCaixa + movs.Where(m => m.Forma == FormaDePagamento.Dinheiro || m.Tipo is TipoDeMovimentoDeCaixa.Suprimento or TipoDeMovimentoDeCaixa.Sangria)
                .Sum(m => m.Valor);
            var porForma = movs.Where(m => m.Tipo == TipoDeMovimentoDeCaixa.Recebimento && m.Forma is not null)
                .GroupBy(m => m.Forma!.Value).Select(g => new TotalPorForma(g.Key, g.Sum(m => m.Valor))).ToList();
            var abertura = movs.FirstOrDefault(m => m.Tipo == TipoDeMovimentoDeCaixa.Abertura);
            return new(dia, b.EstadoDoCaixa, abertura?.Quando, abertura?.Quem, b.SaldoInicialDoCaixa, movs, porForma,
                movs.Where(m => m.Valor > 0).Sum(m => m.Valor), -movs.Where(m => m.Valor < 0).Sum(m => m.Valor), dinheiro,
                b.ContadoNoFechamento, b.ContadoNoFechamento is { } c ? c - dinheiro : null, b.JustificativaDoCaixa);
        }
    }

    public async Task<ResultadoDaAcao> AbrirAsync(decimal? saldoInicial, string? justificativa, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            if (b.EstadoDoCaixa != EstadoDoCaixa.NaoAberto) return ResultadoDaAcao.Recusado("O caixa de hoje já foi aberto.");
            if (saldoInicial is not >= 0) return ResultadoDaAcao.Recusado("Nada foi aberto.", new Dictionary<string, string> { ["SaldoInicial"] = "Conte o dinheiro da gaveta e informe o valor (pode ser 0,00)." });
            b.SaldoInicialDoCaixa = saldoInicial.Value;
            b.EstadoDoCaixa = EstadoDoCaixa.Aberto;
            b.MovimentosDoCaixa.Add(new(b.Agora.AddHours(-3), TipoDeMovimentoDeCaixa.Abertura, "Abertura do caixa", FormaDePagamento.Dinheiro, 0, BancoDaPrevia.Usuaria));
            b.MovimentosDoCaixa.Add(new(b.Agora.AddHours(-2), TipoDeMovimentoDeCaixa.Recebimento, "Ana Paula Ferreira · consulta", FormaDePagamento.Dinheiro, 250.00m, BancoDaPrevia.Usuaria));
            b.MovimentosDoCaixa.Add(new(b.Agora.AddHours(-1), TipoDeMovimentoDeCaixa.Recebimento, "José Roberto Alves · retorno", FormaDePagamento.CartaoDeDebito, 180.00m, BancoDaPrevia.Usuaria));
            b.MovimentosDoCaixa.Add(new(b.Agora.AddMinutes(-40), TipoDeMovimentoDeCaixa.Recebimento, "Maria José Santos · exame", FormaDePagamento.Pix, 320.00m, BancoDaPrevia.Usuaria));
            return ResultadoDaAcao.Feito($"Caixa aberto com {Formato.Dinheiro(saldoInicial.Value)}.");
        }
    }

    private ResultadoDaAcao Movimento(TipoDeMovimentoDeCaixa tipo, decimal? valor, string? motivo, string verbo)
    {
        lock (b.Trava)
        {
            if (b.EstadoDoCaixa != EstadoDoCaixa.Aberto) return ResultadoDaAcao.Recusado("O caixa não está aberto.");
            var erros = new Dictionary<string, string>();
            if (valor is not > 0) erros["Valor"] = "Informe o valor.";
            if (string.IsNullOrWhiteSpace(motivo)) erros["Motivo"] = tipo == TipoDeMovimentoDeCaixa.Sangria ? "Escreva para onde o dinheiro foi (ex.: depósito no banco)." : "Escreva de onde veio o dinheiro.";
            var naGaveta = b.SaldoInicialDoCaixa + b.MovimentosDoCaixa.Where(m => m.Forma == FormaDePagamento.Dinheiro || m.Tipo is TipoDeMovimentoDeCaixa.Suprimento or TipoDeMovimentoDeCaixa.Sangria).Sum(m => m.Valor);
            if (tipo == TipoDeMovimentoDeCaixa.Sangria && valor > naGaveta) erros["Valor"] = $"Maior que o dinheiro na gaveta ({Formato.Dinheiro(naGaveta)}).";
            if (erros.Count > 0) return ResultadoDaAcao.Recusado("Nada foi registrado.", erros);
            var v = tipo == TipoDeMovimentoDeCaixa.Sangria ? -valor!.Value : valor!.Value;
            b.MovimentosDoCaixa.Add(new(b.Agora, tipo, motivo!.Trim(), null, v, BancoDaPrevia.Usuaria));
            return ResultadoDaAcao.Feito($"{verbo} de {Formato.Dinheiro(valor.Value)} registrado.", valor: v);
        }
    }

    public async Task<IReadOnlyList<OpcaoDeCadastro>> ContasParaTransferirAsync(CancellationToken ct = default)
    {
        await Task.Yield();
        lock (b.Trava) return b.ContasFinanceiras.Where(c => c.Id != b.ContaCaixa).Select(c => new OpcaoDeCadastro(c.Id, c.Nome)).ToList();
    }

    public async Task<ResultadoDaAcao> SuprimentoAsync(decimal? valor, string? motivo, Guid? contaDeOrigemId, Guid chaveDeIdempotencia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (contaDeOrigemId is null) return ResultadoDaAcao.Recusado("Nada foi registrado.", new Dictionary<string, string> { ["Conta"] = "Escolha de onde veio o dinheiro." });
        return Movimento(TipoDeMovimentoDeCaixa.Suprimento, valor, motivo, "Suprimento");
    }

    public async Task<ResultadoDaAcao> SangriaAsync(decimal? valor, string? motivo, Guid? contaDeDestinoId, Guid chaveDeIdempotencia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (contaDeDestinoId is null) return ResultadoDaAcao.Recusado("Nada foi registrado.", new Dictionary<string, string> { ["Conta"] = "Escolha para onde o dinheiro foi." });
        return Movimento(TipoDeMovimentoDeCaixa.Sangria, valor, motivo, "Sangria");
    }

    public async Task<ResultadoDaAcao> FecharAsync(decimal? contado, string? justificativa, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            if (b.EstadoDoCaixa != EstadoDoCaixa.Aberto) return ResultadoDaAcao.Recusado("O caixa não está aberto.");
            if (contado is not >= 0) return ResultadoDaAcao.Recusado("Nada foi fechado.", new Dictionary<string, string> { ["Contado"] = "Conte o dinheiro da gaveta e informe o valor." });
            var esperado = b.SaldoInicialDoCaixa + b.MovimentosDoCaixa.Where(m => m.Forma == FormaDePagamento.Dinheiro || m.Tipo is TipoDeMovimentoDeCaixa.Suprimento or TipoDeMovimentoDeCaixa.Sangria).Sum(m => m.Valor);
            if (contado != esperado && string.IsNullOrWhiteSpace(justificativa))
                return ResultadoDaAcao.Recusado("Nada foi fechado.", new Dictionary<string, string> { ["Justificativa"] = $"O contado difere do esperado em {Formato.Dinheiro(contado.Value - esperado)}. Escreva o motivo." });
            b.ContadoNoFechamento = contado;
            b.JustificativaDoCaixa = justificativa;
            b.EstadoDoCaixa = EstadoDoCaixa.Fechado;
            b.MovimentosDoCaixa.Add(new(b.Agora, TipoDeMovimentoDeCaixa.Fechamento, "Fechamento do caixa", null, 0, BancoDaPrevia.Usuaria));
            return ResultadoDaAcao.Feito(contado == esperado ? "Caixa fechado. O contado bateu com o esperado." : $"Caixa fechado com diferença de {Formato.Dinheiro(contado.Value - esperado)}, justificada.");
        }
    }
}

public sealed class ConciliacaoDaPrevia(BancoDaPrevia b) : IConciliacao
{
    private PreviaDaImportacao? _ultima;

    public async Task<IReadOnlyList<OpcaoDeCadastro>> ContasAsync(CancellationToken ct = default)
    {
        await Task.Yield();
        lock (b.Trava) return b.ContasFinanceiras.Where(c => c.Tipo != TipoDeContaFinanceira.Caixa).Select(c => new OpcaoDeCadastro(c.Id, c.Nome)).ToList();
    }

    public async Task<PainelDaConciliacao?> LerAsync(Guid contaFinanceiraId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var conta = b.ContasFinanceiras.FirstOrDefault(c => c.Id == contaFinanceiraId);
            if (conta is null) return null;
            var pares = contaFinanceiraId == b.ContaMovimento ? b.Pares.OrderBy(p => p.Estado == EstadoDoPar.Conciliado).ThenBy(p => p.Extrato.Data).ToList() : [];
            var semPar = pares.Where(p => p.Estado == EstadoDoPar.SemPar).Sum(p => p.Extrato.Valor);
            return new(conta.Id, conta.Nome, pares.Count, pares.Count(p => p.Estado == EstadoDoPar.Conciliado), pares.Count(p => p.Estado == EstadoDoPar.Sugerido),
                pares.Count(p => p.Estado == EstadoDoPar.SemPar), 57914.18m, b.Hoje.AddDays(-1), 57914.18m - semPar, semPar, pares);
        }
    }

    public async Task<ColunasDaPlanilha> LerColunasAsync(Stream arquivo, string nome, CancellationToken ct = default)
    {
        await Task.Yield();
        return new(["Data", "Histórico", "Documento", "Crédito", "Débito", "Saldo"],
            [["03/11", "PIX RECEBIDO C E SILVA", "", "960,00", "", "42.240,00"], ["04/11", "PAG BOLETO DISTRIB MEDILAR", "8841", "", "315,40", "41.924,60"], ["05/11", "TARIFA PACOTE", "", "", "64,90", "41.859,70"]],
            null);
    }

    public async Task<PreviaDaImportacao> PreverAsync(Guid contaFinanceiraId, Stream arquivo, string nome, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var h = b.Hoje;
        var linhas = new List<LinhaDaPrevia>
        {
            new(1, h.AddDays(-9), "PIX RECEBIDO C E SILVA", 960.00m, "Já importada", null),
            new(2, h.AddDays(-2), "PIX RECEBIDO L PEREIRA", 210.00m, "Entra", null),
            new(3, h.AddDays(-2), "PAG BOLETO LAVANDERIA HIGITEX", -312.80m, "Entra", null),
            new(4, h.AddDays(-1), "TED OPERADORA EXEMPLO", 2440.17m, "Entra", null),
            new(5, null, "LINHA SEM DATA", null, "Recusada", "sem data na coluna Data"),
            new(6, h.AddDays(-1), "ESTORNO TARIFA", null, "Recusada", "valor \"1,2,3\" não é número"),
        };
        _ultima = new(Guid.NewGuid(), nome, formato == FormatoDeExtrato.Ofx ? "Banco Pioneiro" : null, h.AddDays(-9), h.AddDays(-1),
            linhas.Count(l => l.Destino == "Entra"), linhas.Count(l => l.Destino == "Já importada"), linhas.Count(l => l.Destino == "Recusada"), linhas);
        return _ultima;
    }

    public async Task<ResultadoDaAcao> ImportarAsync(Guid previaId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (_ultima is null || _ultima.Id != previaId) return ResultadoDaAcao.Recusado("A prévia expirou. Escolha o arquivo de novo.");
        lock (b.Trava)
        {
            foreach (var l in _ultima.Linhas.Where(l => l.Destino == "Entra"))
                b.Pares.Add(new(Guid.NewGuid(), new(Guid.NewGuid(), l.Data!.Value, l.Descricao, l.Valor!.Value), null, EstadoDoPar.SemPar, null));
        }
        var n = _ultima.Novas;
        _ultima = null;
        return ResultadoDaAcao.Feito($"{n} linhas importadas. As sem par aparecem na conciliação.");
    }

    private ResultadoDaAcao Trocar(Guid parId, Func<ParDaConciliacao, ParDaConciliacao?> troca, string feito)
    {
        lock (b.Trava)
        {
            var i = b.Pares.FindIndex(p => p.Id == parId);
            if (i < 0) return ResultadoDaAcao.Recusado("Linha não encontrada.");
            var novo = troca(b.Pares[i]);
            if (novo is null) return ResultadoDaAcao.Recusado("Esta linha não pode mudar assim.");
            b.Pares[i] = novo;
            return ResultadoDaAcao.Feito(feito);
        }
    }

    public async Task<ResultadoDaAcao> ConfirmarAsync(Guid parId, bool aprenderRegra, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return Trocar(parId, p => p.Estado == EstadoDoPar.Sugerido ? p with { Estado = EstadoDoPar.Conciliado } : null,
            aprenderRegra ? "Conciliado. A regra foi aprendida e vale para as próximas linhas iguais." : "Conciliado.");
    }

    public async Task<ResultadoDaAcao> ConfirmarSugeridasAsync(Guid contaFinanceiraId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            if (contaFinanceiraId != b.ContaMovimento) return ResultadoDaAcao.Recusado("Nenhuma sugestão nesta conta.");
            var n = 0;
            for (var i = 0; i < b.Pares.Count; i++)
            {
                if (b.Pares[i].Estado != EstadoDoPar.Sugerido) continue;
                b.Pares[i] = b.Pares[i] with { Estado = EstadoDoPar.Conciliado };
                n++;
            }
            var faltam = b.Pares.Count(p => p.Estado == EstadoDoPar.SemPar);
            return n == 0 ? ResultadoDaAcao.Recusado("Não há sugestões para confirmar.") : ResultadoDaAcao.Feito($"{n} pares confirmados." + (faltam > 0 ? $" Faltam {faltam} linhas sem par." : ""));
        }
    }

    public async Task<ResultadoDaAcao> DesfazerAsync(Guid parId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return Trocar(parId, p => p.Estado == EstadoDoPar.Conciliado ? p with { Estado = p.Lancamento is null ? EstadoDoPar.SemPar : EstadoDoPar.Sugerido, AoDesfazer = null } : null, "Conciliação desfeita.");
    }

    public async Task<ResultadoDaAcao> PagarContaComALinhaAsync(Guid parId, Guid parcelaId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return Trocar(parId, p => p.Estado == EstadoDoPar.SemPar && p.ContasAbertas?.FirstOrDefault(c => c.ParcelaId == parcelaId) is { } conta
            ? p with { Estado = EstadoDoPar.Conciliado, Lancamento = new(Guid.NewGuid(), conta.Nome, p.Extrato.Valor, "Conta em aberto baixada pela linha"),
                AoDesfazer = FraseDoDesfazer.Para(OQueALinhaCriou.BaixaDeConta, conta.Nome, p.Extrato.Valor > 0) }
            : null, "Conta baixada com a linha do extrato. Nenhuma conta nova foi criada.");
    }

    public async Task<ResultadoDaAcao> DesfazerOLancamentoAsync(Guid parId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi desfeito.", new Dictionary<string, string> { ["Motivo"] = "Escreva o motivo: ele fica na trilha." });
        return Trocar(parId, p => p.Estado == EstadoDoPar.Conciliado && p.AoDesfazer is not null ? p with { Estado = EstadoDoPar.SemPar, Lancamento = null, AoDesfazer = null } : null,
            "Desfeito. A linha voltou para Sem par.");
    }

    public async Task<ResultadoDaAcao> LancarDaLinhaAsync(Guid parId, Guid? categoriaId, string? descricao, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        Categoria? cat;
        lock (b.Trava) cat = b.Categorias.FirstOrDefault(c => c.Id == categoriaId);
        if (cat is null) return ResultadoDaAcao.Recusado("Nada foi lançado.", new Dictionary<string, string> { ["CategoriaId"] = "Escolha a categoria." });
        return Trocar(parId, p => p.Estado == EstadoDoPar.SemPar
            ? p with { Estado = EstadoDoPar.Conciliado, Lancamento = new(Guid.NewGuid(), string.IsNullOrWhiteSpace(descricao) ? p.Extrato.Descricao : descricao.Trim(), p.Extrato.Valor, $"Lançado da linha · {cat.Nome}"),
                AoDesfazer = FraseDoDesfazer.Para(OQueALinhaCriou.Lancamento, string.IsNullOrWhiteSpace(descricao) ? p.Extrato.Descricao : descricao.Trim(), p.Extrato.Valor > 0) }
            : null, "Lançamento criado e conciliado.");
    }
}

/// <summary>PIX de exemplo para a prévia: o texto segue o padrão BR Code com CRC; a imagem é só um quadro marcado "prévia".</summary>
public sealed class PixDaPrevia : IGeradorDePix
{
    public PixGerado Gerar(CobrancaPix cobranca)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        static string Campo(string id, string valor) => id + valor.Length.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + valor;
        var conta = Campo("00", "br.gov.bcb.pix") + Campo("01", cobranca.Chave);
        var sb = new StringBuilder();
        sb.Append(Campo("00", "01")).Append(Campo("26", conta)).Append(Campo("52", "0000")).Append(Campo("53", "986"));
        if (cobranca.Valor is { } v) sb.Append(Campo("54", v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        sb.Append(Campo("58", "BR")).Append(Campo("59", cobranca.NomeDoRecebedor)).Append(Campo("60", cobranca.Cidade));
        sb.Append(Campo("62", Campo("05", cobranca.Identificador))).Append("6304");
        var corpo = sb.ToString();
        ushort crc = 0xFFFF;
        foreach (var c in Encoding.UTF8.GetBytes(corpo))
        {
            crc ^= (ushort)(c << 8);
            for (var i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        const string svg = "<svg viewBox=\"0 0 160 160\" role=\"img\" aria-label=\"QR Code de exemplo da prévia\"><rect x=\"4\" y=\"4\" width=\"152\" height=\"152\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-dasharray=\"6 6\"/><text x=\"80\" y=\"84\" text-anchor=\"middle\" font-size=\"14\" fill=\"currentColor\">QR (prévia)</text></svg>";
        return new PixGerado(corpo + crc.ToString("X4", System.Globalization.CultureInfo.InvariantCulture), svg);
    }
}
