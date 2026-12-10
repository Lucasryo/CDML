using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Baixa, estorno, transferência, tarifa e lançamento à vista. Os métodos "Preparar…" montam o
/// movimento sem salvar: a conciliação usa os mesmos, no mesmo salvamento em que marca a linha.
/// </summary>
public sealed class ServicoDeMovimentos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeMovimentos
{
    public Task<Resultado<Guid>> RegistrarBaixaAsync(BaixaInformada baixa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Ver, async () =>
        {
            ArgumentNullException.ThrowIfNull(baixa);
            if (await MovimentoPelaChaveAsync(baixa.ChaveDeIdempotencia, ct).ConfigureAwait(false) is { } existente)
            {
                return existente;
            }

            var movimento = await PrepararBaixaAsync(baixa, ct).ConfigureAwait(false);
            return await SalvarComIdempotenciaAsync(movimento.Id, baixa.ChaveDeIdempotencia, ct).ConfigureAwait(false);
        }, ct);

    public async Task<Resultado<SugestaoDeBaixa>> SugerirBaixaAsync(Guid parcelaId, DateOnly? data = null, CancellationToken ct = default)
    {
        ExigirVer();
        var dia = data ?? Hoje;
        var t = await Dados.PrimeiroAsync(Dados.Ler<Titulo>().Where(x => x.Parcelas.Any(p => p.Id == parcelaId)), ct).ConfigureAwait(false);
        if (t is null)
        {
            return Resultado.Falha<SugestaoDeBaixa>("Parcela não encontrada.", null, MotivoDaFalha.NaoEncontrado);
        }

        var p = t.ObterParcela(parcelaId);
        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == t.ContraparteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "—";
        var (multa, juros) = t.Encargos.CalcularAtraso(p.Saldo, p.Vencimento, dia);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var contas = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Ativa).OrderBy(c => c.Tipo).ThenBy(c => c.Nome).Select(c => new { c.Id, c.Nome, c.Tipo }), ct).ConfigureAwait(false);
        var formas = await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Ativa).OrderBy(f => f.Nome).Select(f => new OpcaoDeLista(f.Id, f.Nome, null)), ct).ConfigureAwait(false);

        // Conta sugerida: a última usada com esta contraparte; senão, a primeira conta de banco.
        var ultima = await Dados.PrimeiroAsync(
            Dados.Ler<Movimento>().Where(m => m.ContraparteId == t.ContraparteId && m.EstornoDeId == null && m.TituloId != null).OrderByDescending(m => m.RegistradoEm).Select(m => (Guid?)m.ContaFinanceiraId), ct).ConfigureAwait(false);
        var sugerida = ultima is { } u && contas.Any(c => c.Id == u) ? u : contas.FirstOrDefault(c => c.Tipo == TipoDeContaFinanceira.Banco)?.Id;
        return Resultado.Ok(new SugestaoDeBaixa(
            p.Id, t.Id, t.Natureza, nome, t.Descricao, p.Numero, t.Parcelas.Count, p.Vencimento, p.Valor, p.Saldo, dia, multa, juros,
            Math.Max(0, dia.DayNumber - p.Vencimento.DayNumber), p.Aprovacao(t.Natureza, config.LimiteDeAprovacao), sugerida,
            contas.Select(c => new OpcaoDeLista(c.Id, c.Nome, c.Tipo.ToString())).ToList(), formas));
    }

    public Task<Resultado<Guid>> EstornarAsync(Guid movimentoId, string motivo, DateOnly? data = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Estornar, async () =>
        {
            var original = await ObterAsync(Dados.Consultar<Movimento>().Where(m => m.Id == movimentoId), "Movimento não encontrado.", null, ct).ConfigureAwait(false);
            var estorno = await PrepararEstornoAsync(original, motivo, data ?? Hoje, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return estorno.Id;
        }, ct);

    /// <summary>O estorno sem salvar: quem chama grava junto com o resto do ato (e já conferiu a permissão).</summary>
    internal async Task<Movimento> PrepararEstornoAsync(Movimento original, string motivo, DateOnly dia, CancellationToken ct)
    {
        var pernas = new List<Movimento> { original };
        if (original.TransferenciaId is { } transferencia)
        {
            pernas = await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => m.TransferenciaId == transferencia && m.EstornoDeId == null), ct).ConfigureAwait(false);
        }

        Movimento? principal = null;
        foreach (var perna in pernas)
        {
            var (_, sessao) = await PrepararMovimentoAsync(perna.ContaFinanceiraId, dia, ct).ConfigureAwait(false);
            Movimento estorno;
            if (perna.TituloId is { } tituloId)
            {
                // v106: a forma de um comprovante do balcão que já teve parte devolvida não se estorna inteira (devolveria mais que entrou).
                if (await Dados.ExisteAsync(Dados.Ler<CDML.Dominio.Recepcao.RecebimentoNoBalcao>().Where(r => r.Partes.Any(x => x.MovimentoId == perna.Id)
                        && Dados.Ler<CDML.Dominio.Recepcao.DevolucaoNoBalcao>().Where(d => d.RecebimentoId == r.Id).Sum(d => (decimal?)d.Valor) > 0), ct).ConfigureAwait(false))
                {
                    throw new RegraVioladaException(CDML.Aplicacao.Recepcao.ServicoDoBalcao.JaTeveParteDevolvida, "movimento");
                }

                var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == tituloId), "Conta do movimento não encontrada.", null, ct).ConfigureAwait(false);
                estorno = titulo.EstornarBaixa(perna, motivo, dia, sessao, Autor, Agora);
            }
            else
            {
                estorno = perna.Estornar(motivo, dia, sessao, Autor, Agora);
            }

            Dados.Adicionar(estorno);
            if (perna.Id == original.Id)
            {
                principal = estorno;
            }
        }

        Auditar("movimento.estornado", nameof(Movimento), original.Id, $"Estorno de {Moeda(Math.Abs(original.Valor))} em {dia:dd/MM/yyyy}: {original.Descricao}", motivo);
        return principal!;
    }

    public Task<Resultado<Guid>> TransferirAsync(TransferenciaInformada transferencia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Pagar, async () =>
        {
            ArgumentNullException.ThrowIfNull(transferencia);
            if (await MovimentoPelaChaveAsync(transferencia.ChaveDeIdempotencia, ct).ConfigureAwait(false) is { } existente)
            {
                return existente;
            }

            var (saida, _) = await PrepararTransferenciaAsync(transferencia.OrigemId, transferencia.DestinoId, transferencia.Data, transferencia.Valor, transferencia.Descricao,
                EspecieDeTransferencia.Comum, transferencia.ChaveDeIdempotencia, ct).ConfigureAwait(false);
            return await SalvarComIdempotenciaAsync(saida.Id, transferencia.ChaveDeIdempotencia, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> LancarTarifaAsync(TarifaInformada tarifa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Pagar, async () =>
        {
            ArgumentNullException.ThrowIfNull(tarifa);
            if (await MovimentoPelaChaveAsync(tarifa.ChaveDeIdempotencia, ct).ConfigureAwait(false) is { } existente)
            {
                return existente;
            }

            var m = await PrepararTarifaAsync(tarifa.ContaFinanceiraId, tarifa.Data, tarifa.Valor, tarifa.Descricao, tarifa.ChaveDeIdempotencia, ct).ConfigureAwait(false);
            return await SalvarComIdempotenciaAsync(m.Id, tarifa.ChaveDeIdempotencia, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> LancarAVistaAsync(LancamentoAVista lancamento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(lancamento);
            if (await MovimentoPelaChaveAsync(lancamento.ChaveDeIdempotencia, ct).ConfigureAwait(false) is { } existente)
            {
                return existente;
            }

            var m = await PrepararAVistaAsync(lancamento, OrigemDoTitulo.Manual, ct).ConfigureAwait(false);
            return await SalvarComIdempotenciaAsync(m.Id, lancamento.ChaveDeIdempotencia, ct).ConfigureAwait(false);
        }, ct);

    // ───────────── Peças reaproveitadas (não salvam) ─────────────

    internal async Task<Movimento> PrepararBaixaAsync(BaixaInformada baixa, CancellationToken ct)
    {
        var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Parcelas.Any(p => p.Id == baixa.ParcelaId)), "Parcela não encontrada: recarregue a lista.", "parcela", ct).ConfigureAwait(false);
        return await PrepararBaixaAsync(titulo, baixa, ct).ConfigureAwait(false);
    }

    internal async Task<Movimento> PrepararBaixaAsync(Titulo titulo, BaixaInformada baixa, CancellationToken ct)
    {
        Exigir(titulo.Natureza == NaturezaDoTitulo.Receber ? PermissoesDoFinanceiro.Receber : PermissoesDoFinanceiro.Pagar);
        var (_, sessao) = await PrepararMovimentoAsync(baixa.ContaFinanceiraId, baixa.Data, ct).ConfigureAwait(false);
        await ConferirFormaAsync(baixa.FormaDePagamentoId, ct).ConfigureAwait(false);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var parcela = titulo.ObterParcela(baixa.ParcelaId);

        // Quem pode aprovar e registra o pagamento aprova ao pagar (fica na trilha).
        if (parcela.Aprovacao(titulo.Natureza, config.LimiteDeAprovacao) == SituacaoDaAprovacao.Aguardando && Usuario.Pode(PermissoesDoFinanceiro.Aprovar))
        {
            parcela.Aprovar(Autor, Agora);
            Auditar("parcela.aprovada", nameof(Titulo), titulo.Id, $"Pagamento aprovado ao pagar: parcela {parcela.Numero} de {titulo.Parcelas.Count}, {Moeda(parcela.Valor)} · {titulo.Descricao}");
        }

        var novoVencimento = baixa.NovoVencimentoDoSaldo is { } nv ? calendario.ProximoDiaUtil(nv) : (DateOnly?)null;
        var movimento = titulo.Baixar(
            new DadosDaBaixa(baixa.ParcelaId, baixa.ContaFinanceiraId, baixa.Data, baixa.Valor, baixa.Juros, baixa.Multa, baixa.Desconto, baixa.FormaDePagamentoId, novoVencimento, sessao, baixa.ChaveDeIdempotencia, baixa.Observacao),
            config.LimiteDeAprovacao, Autor, Agora);
        Dados.Adicionar(movimento);
        var verbo = titulo.Natureza == NaturezaDoTitulo.Receber ? "Recebimento" : "Pagamento";
        var parcial = parcela.Saldo > 0 ? $" (parcial; saldo de {Moeda(parcela.Saldo)}{(novoVencimento is { } d ? $" para {d:dd/MM/yyyy}" : string.Empty)})" : string.Empty;
        Auditar("movimento.baixa", nameof(Titulo), titulo.Id, $"{verbo} de {Moeda(Math.Abs(movimento.Valor))} em {baixa.Data:dd/MM/yyyy}, parcela {parcela.Numero} de {titulo.Parcelas.Count}{parcial} · {titulo.Descricao}");
        return movimento;
    }

    internal async Task<(Movimento Saida, Movimento Entrada)> PrepararTransferenciaAsync(Guid origemId, Guid destinoId, DateOnly data, decimal valor, string? descricao, EspecieDeTransferencia especie, Guid? chave, CancellationToken ct)
    {
        var (origem, sessaoOrigem) = await PrepararMovimentoAsync(origemId, data, ct, "origem").ConfigureAwait(false);
        var (_, sessaoDestino) = await PrepararMovimentoAsync(destinoId, data, ct, "destino").ConfigureAwait(false);
        if (origem.Tipo == TipoDeContaFinanceira.CaixaFisico)
        {
            var saldo = await SaldoDaContaAsync(origem, ct).ConfigureAwait(false);
            if (saldo < valor)
            {
                throw new RegraVioladaException($"O caixa tem {Moeda(saldo)}: não dá para tirar {Moeda(valor)}.", "valor");
            }
        }

        var (saida, entrada) = Movimento.Transferencia(origemId, destinoId, data, valor, descricao, especie, sessaoOrigem, sessaoDestino, Autor, Agora, chave);
        Dados.Adicionar(saida);
        Dados.Adicionar(entrada);
        Auditar(especie switch { EspecieDeTransferencia.Sangria => "caixa.sangria", EspecieDeTransferencia.Suprimento => "caixa.suprimento", _ => "movimento.transferencia" },
            nameof(Movimento), saida.Id, $"{saida.Descricao}: {Moeda(valor)} em {data:dd/MM/yyyy}");
        return (saida, entrada);
    }

    internal async Task<Movimento> PrepararTarifaAsync(Guid contaId, DateOnly data, decimal valor, string? descricao, Guid? chave, CancellationToken ct)
    {
        await PrepararMovimentoAsync(contaId, data, ct).ConfigureAwait(false);
        var categoria = await CategoriaDoPapelAsync(PapelDaCategoria.TarifasBancarias, ct).ConfigureAwait(false);
        var m = Movimento.DeTarifa(contaId, data, valor, descricao ?? string.Empty, categoria, Autor, Agora, chave);
        Dados.Adicionar(m);
        Auditar("movimento.tarifa", nameof(Movimento), m.Id, $"Tarifa de {Moeda(valor)} em {data:dd/MM/yyyy}: {m.Descricao}");
        return m;
    }

    internal async Task<Movimento> PrepararAVistaAsync(LancamentoAVista l, OrigemDoTitulo origem, CancellationToken ct)
    {
        Exigir(l.Natureza == NaturezaDoTitulo.Receber ? PermissoesDoFinanceiro.Receber : PermissoesDoFinanceiro.Pagar);
        await ValidacaoDeCadastros.ConferirAsync(Dados, l.Natureza, l.ContraparteId, l.CategoriaId, l.Rateio, ct).ConfigureAwait(false);
        await ConferirPeriodoAsync(l.Data, "data", ct).ConfigureAwait(false);
        var titulo = Titulo.Criar(l.Natureza, l.ContraparteId, l.Descricao, l.Documento, l.CategoriaId, l.Data, [new ParcelaPlanejada(l.Valor, l.Data, l.Data)], l.Rateio, null, origem, Autor, Agora,
            l.ChaveDeIdempotencia is { } g ? $"avista:{g:N}" : null);
        Dados.Adicionar(titulo);
        Auditar("titulo.lancado", nameof(Titulo), titulo.Id, $"{(l.Natureza == NaturezaDoTitulo.Receber ? "Receita" : "Despesa")} à vista lançada: {titulo.Descricao}, {Moeda(l.Valor)}");
        return await PrepararBaixaAsync(titulo, new BaixaInformada(titulo.Parcelas[0].Id, l.ContaFinanceiraId, l.Data, l.Valor, FormaDePagamentoId: l.FormaDePagamentoId, ChaveDeIdempotencia: l.ChaveDeIdempotencia), ct).ConfigureAwait(false);
    }

    internal async Task<decimal> SaldoDaContaAsync(ContaFinanceira conta, CancellationToken ct) =>
        conta.SaldoInicial + await Dados.SomarAsync(Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == conta.Id).Select(m => m.Valor), ct).ConfigureAwait(false);

    private async Task ConferirFormaAsync(Guid? formaId, CancellationToken ct)
    {
        if (formaId is { } id && !await Dados.ExisteAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Id == id && f.Ativa), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException("Forma de pagamento não encontrada ou desativada: escolha outra.", "forma");
        }
    }

    private Task<Guid?> MovimentoPelaChaveAsync(Guid? chave, CancellationToken ct) =>
        chave is { } c
            ? Dados.PrimeiroAsync(Dados.Ler<Movimento>().Where(m => m.ChaveDeIdempotencia == c).Select(m => (Guid?)m.Id), ct)
            : Task.FromResult<Guid?>(null);

    /// <summary>Salva; se o duplo clique chegou junto e o banco recusou a segunda, devolve o movimento da primeira.</summary>
    private async Task<Guid> SalvarComIdempotenciaAsync(Guid id, Guid? chave, CancellationToken ct)
    {
        try
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return id;
        }
        catch (RegistroRepetidoException) when (chave is not null)
        {
            Dados.Descartar();
            return await MovimentoPelaChaveAsync(chave, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Não consegui confirmar o lançamento: recarregue a tela e confira.");
        }
    }
}
