using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using M = CDML.Aplicacao.Financeiro;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Contas a receber sobre o motor: uma linha por parcela, baixa por IServicoDeMovimentos, recibo e PIX por IServicoDeRecibos.</summary>
public sealed class ContasAReceberSobreOMotor(IConsultasDoFinanceiro consultas, IServicoDeMovimentos movimentos, IServicoDeTitulos titulos,
    IServicoDeRecibos recibos, IServicoDeCadastrosFinanceiros cadastros, IRelogio relogio, ILeiturasDoPainel leituras) : IContasAReceber, IReciboDaConta
{
    public async Task<UltimaVezDoDevedor?> UltimaVezAsync(Guid contraparteId, CancellationToken ct = default)
    {
        var u = await leituras.UltimoRecebimentoAsync(contraparteId, ct);
        if (u is null) return null;
        var forma = u.FormaDePagamentoId is { } id ? await Traducao.FormaDaTelaAsync(cadastros, id, ct) : null;
        return new(u.Em, forma, u.ContaFinanceiraId, u.ContaFinanceira);
    }

    public async Task<RestoSugerido?> VencimentoDoRestoAsync(Guid parcelaId, DateOnly? data, CancellationToken ct = default)
        => await leituras.VencimentoDoRestoAsync(parcelaId, data, ct) is { } v ? new RestoSugerido(v.Sugerido, v.Regra) : null;

    public async Task<IReadOnlyList<SaldoDoConvenio>> PorConvenioAsync(CancellationToken ct = default)
        => (await consultas.SaldoPorContraparteAsync(NaturezaDoTitulo.Receber, CDML.Dominio.Cadastros.TipoDeContraparte.Convenio, ct))
            .Where(c => c.Valor != 0).OrderByDescending(c => c.Valor).Select(c => new SaldoDoConvenio(c.ContraparteId, c.Nome, c.Valor, c.TemVencido)).ToList();

    /// <summary>Lista inteira numa página (a tela pagina); o motor já soma o saldo do filtro.</summary>
    private const int Tudo = 500;

    public async Task<T.ListaDeTitulos> ListarAsync(T.FiltroDeTitulos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var situacao = filtro.Situacao switch
        {
            null => SituacaoNoFiltro.Todos,
            SituacaoDoTitulo.Vencido => SituacaoNoFiltro.Vencidos,
            SituacaoDoTitulo.RecebidoEmParte => SituacaoNoFiltro.EmParte,
            SituacaoDoTitulo.Recebido => SituacaoNoFiltro.Quitados,
            SituacaoDoTitulo.Estornado => SituacaoNoFiltro.Cancelados,
            _ => SituacaoNoFiltro.EmAberto
        };
        TipoDeContraparte? tipo = filtro.Origem switch
        {
            T.OrigemDoTitulo.Particular => TipoDeContraparte.Paciente,
            T.OrigemDoTitulo.Convenio => TipoDeContraparte.Convenio,
            T.OrigemDoTitulo.OutrasReceitas => TipoDeContraparte.Outro,
            _ => null
        };
        var filtroDoMotor = new M.FiltroDeTitulos(NaturezaDoTitulo.Receber, situacao, filtro.Busca.Length == 0 ? null : filtro.Busca,
            filtro.De, filtro.Ate, tipo, TamanhoDaPagina: Tudo);
        var l = await consultas.ListarTitulosAsync(filtroDoMotor, ct);
        // Os chips mostram o total em R$ de cada situação, com o MESMO filtro da lista (o motor ignora a situação do filtro).
        var t = await leituras.TotaisPorSituacaoAsync(filtroDoMotor, ct);
        var hoje = relogio.Hoje;
        var c = l.Contadores;
        return new(l.Pagina.Itens.Select(i => Titulo(i, hoje)).ToList(), new(c.EmAberto, c.Vencidos, c.EmParte, c.Quitados, c.Todos), l.SaldoDoFiltro, c.Todos,
            new T.TotaisDosChips(t.EmAberto.Valor, t.Vencidos.Valor, t.VenceHoje.Valor, t.EmParte.Valor, t.Quitados.Valor));
    }

    internal static TituloAReceber Titulo(LinhaDeTitulo i, DateOnly hoje) => new(i.ParcelaId, i.TituloId, i.Vencimento, i.Contraparte,
        i.TotalDeParcelas > 1 ? $"{i.Descricao} · parcela {i.NumeroDaParcela} de {i.TotalDeParcelas}" : i.Descricao,
        i.TipoDeContraparte switch { TipoDeContraparte.Convenio => T.OrigemDoTitulo.Convenio, TipoDeContraparte.Paciente => T.OrigemDoTitulo.Particular, _ => T.OrigemDoTitulo.OutrasReceitas },
        i.Valor, i.ValorBaixado, i.Saldo, i.Situacao switch
        {
            SituacaoDaParcela.Vencida => SituacaoDoTitulo.Vencido,
            SituacaoDaParcela.EmParte => SituacaoDoTitulo.RecebidoEmParte,
            SituacaoDaParcela.Quitada => SituacaoDoTitulo.Recebido,
            SituacaoDaParcela.Cancelada => SituacaoDoTitulo.Estornado,
            _ => i.Vencimento == hoje ? SituacaoDoTitulo.VenceHoje : SituacaoDoTitulo.EmAberto
        });

    public async Task<T.DetalheDoTitulo?> DetalheAsync(Guid id, CancellationToken ct = default)
    {
        var lista = await consultas.ListarTitulosAsync(new M.FiltroDeTitulos(NaturezaDoTitulo.Receber, SituacaoNoFiltro.Todos, TamanhoDaPagina: Tudo), ct);
        var linha = lista.Pagina.Itens.FirstOrDefault(i => i.ParcelaId == id);
        if (linha is null) return null;
        var d = await consultas.ObterTituloAsync(linha.TituloId, ct);
        if (d is null) return null;
        var historico = d.Historico.OrderBy(h => h.Momento).Select(h => new EventoDoTitulo(h.Momento, h.Frase + (h.Motivo is null ? "" : $" ({h.Motivo})"), h.Quem, true)).ToList();
        var ultimo = d.Movimentos.Where(m => !m.Estornado && !m.EhEstorno && m.ParcelaId == id).OrderByDescending(m => m.Data).FirstOrDefault();
        return new(Titulo(linha, relogio.Hoje), historico, d.ContraparteId)
        {
            UltimoRecebimentoId = ultimo?.MovimentoId,
            UltimoRecebimento = ultimo is null ? null : $"{Formato.Dinheiro(ultimo.Valor)} de {Formato.Data(ultimo.Data)}",
            PodeCancelar = !d.Cancelado && !d.Movimentos.Any(m => !m.Estornado && !m.EhEstorno),
        };
    }

    public async Task<ResultadoDaAcao> EstornarRecebimentoAsync(Guid movimentoId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi estornado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do estorno." });
        return Traducao.Acao(await movimentos.EstornarAsync(movimentoId, motivo.Trim(), null, ct), "Recebimento estornado: a conta voltou a ficar em aberto e o estorno ficou na trilha.");
    }

    public async Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do cancelamento." });
        return Traducao.Acao(await titulos.CancelarAsync(tituloId, motivo.Trim(), ct), "Conta cancelada: ela continua na trilha, com o motivo.");
    }

    /// <summary>Só compara o valor com o saldo da parcela, para a tela avisar antes; quem decide é o motor ao registrar.</summary>
    public EfeitoDoRecebimento Simular(TituloAReceber titulo, decimal? valor)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        if (valor is not { } v) return new(titulo.Saldo, null, false, null);
        if (v <= 0) return new(titulo.Saldo, null, false, "Informe um valor maior que zero.");
        if (v > titulo.Saldo) return new(titulo.Saldo, null, false, $"Valor acima do saldo ({Formato.Dinheiro(titulo.Saldo)}).");
        return v < titulo.Saldo ? new(titulo.Saldo, titulo.Saldo - v, true, null) : new(titulo.Saldo, 0, false, null);
    }

    public async Task<ResultadoDaAcao> RegistrarRecebimentoAsync(ComandoDeRecebimento comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (Traducao.Faltando((comando.Valor is null, nameof(comando.Valor), "Informe quanto entrou."),
                (comando.Valor is <= 0, nameof(comando.Valor), "O valor tem de ser maior que zero."),
                (comando.Data is null, nameof(comando.Data), "Informe a data do recebimento."),
                (comando.ContaFinanceiraId is null, nameof(comando.ContaFinanceiraId), "Escolha em qual conta o dinheiro entrou.")) is { } falta)
            return falta;
        var forma = await Traducao.FormaAsync(cadastros, comando.Forma, ct);
        var r = await movimentos.RegistrarBaixaAsync(new BaixaInformada(comando.TituloId, comando.ContaFinanceiraId!.Value, comando.Data!.Value, comando.Valor!.Value,
            FormaDePagamentoId: forma, NovoVencimentoDoSaldo: comando.NovoVencimentoDoSaldo, Observacao: comando.Observacao, ChaveDeIdempotencia: comando.ChaveDeIdempotencia), ct);
        var acao = Traducao.Acao(r, $"Recebimento de {Formato.Dinheiro(comando.Valor.Value)} registrado.", Traducao.CamposDaBaixa);
        return r.Sucesso ? acao with { Id = r.Valor, Valor = comando.Valor.Value } : acao;
    }

    public const string MotivoDoDesfazer = "desfeito logo após o registro";

    public async Task<ResultadoDaAcao> DesfazerRecebimentoAsync(Guid movimentoId, CancellationToken ct = default)
        => Traducao.Acao(await movimentos.EstornarAsync(movimentoId, MotivoDoDesfazer, null, ct), "Recebimento desfeito: o estorno ficou na trilha do título.");

    public async Task<ResultadoDaAcao> CriarAsync(ComandoDeNovoTitulo comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (Traducao.Faltando((comando.ContraparteId is null, nameof(comando.ContraparteId), "Escolha quem deve."),
                (string.IsNullOrWhiteSpace(comando.Descricao), nameof(comando.Descricao), "Escreva a que se refere."),
                (comando.CategoriaId is null, nameof(comando.CategoriaId), "Escolha a categoria de receita."),
                (comando.Valor is null, nameof(comando.Valor), "Informe o valor."),
                (comando.Valor is <= 0, nameof(comando.Valor), "O valor tem de ser maior que zero."),
                (comando.Vencimento is null, nameof(comando.Vencimento), "Informe o vencimento.")) is { } falta)
            return falta;
        var venc = comando.Vencimento!.Value;
        var r = await titulos.LancarAsync(new NovoTitulo(NaturezaDoTitulo.Receber, comando.ContraparteId!.Value, comando.Descricao!.Trim(), null, comando.CategoriaId!.Value,
            new DateOnly(venc.Year, venc.Month, 1), [new ParcelaInformada(comando.Valor!.Value, venc)], ChaveDeIdempotencia: comando.ChaveDeIdempotencia), ct);
        return Traducao.Acao(r, $"Conta a receber de {Formato.Dinheiro(comando.Valor.Value)} lançada.", new Dictionary<string, string> { ["Parcelas"] = nameof(comando.Valor) });
    }

    /// <summary>Com recebimento: o recibo do último recebimento (com o PIX do saldo, se houver). Sem: a cobrança PIX da parcela.</summary>
    public async Task<ReciboDoTitulo?> ReciboAsync(Guid id, CancellationToken ct = default)
    {
        var detalhe = await DetalheAsync(id, ct);
        if (detalhe is null) return null;
        var d = await consultas.ObterTituloAsync(detalhe.Titulo.TituloId, ct);
        var ultimo = d?.Movimentos.Where(m => m.ParcelaId == id && m.Tipo == TipoDeMovimento.Recebimento && !m.Estornado && !m.EhEstorno).OrderByDescending(m => m.RegistradoEm).FirstOrDefault();
        if (ultimo is not null) return await ReciboDoRecebimentoAsync(ultimo.MovimentoId, ct);
        var pix = await recibos.GerarPixAsync(id, ct);
        var t = detalhe.Titulo;
        return new("cobrança", "Clínica", null, t.Devedor, t.Descricao, t.Saldo, relogio.Hoje, pix.Valor?.Pix.CopiaECola, pix.Valor?.Pix.QrCodeSvg,
            pix.Sucesso ? null : pix.Mensagem ?? "O PIX não pôde ser gerado.");
    }

    /// <summary>O recibo formal de um recebimento (emitido uma vez; depois, o mesmo número).</summary>
    public async Task<ReciboDoTitulo?> ReciboDoRecebimentoAsync(Guid movimentoId, CancellationToken ct = default)
    {
        var r = await recibos.EmitirAsync(movimentoId, ct);
        if (!r.Sucesso || r.Valor is not { } rec) return null;
        return new(rec.Identificacao ?? rec.Numero.ToString(Formato.PtBr), rec.Recebedor ?? "Clínica", rec.DocumentoDoRecebedor, rec.Pagador, rec.Referente, rec.Valor, rec.DataDoPagamento,
                rec.PixDoSaldo?.CopiaECola, rec.PixDoSaldo?.QrCodeSvg, rec.PixDoSaldo is null ? (rec.SaldoRestanteDoTitulo > 0 ? "PIX do saldo indisponível: configure a chave PIX em Integrações." : null) : null,
                rec.DocumentoDoPagador, rec.ValorPorExtenso, rec.Beneficiario, rec.DocumentoDoBeneficiario, rec.CodigoDeConferencia, rec.Cancelado || rec.SemEfeito,
                rec.MotivoDoCancelamento ?? (rec.SemEfeito ? "Recebimento estornado" : null), rec.FormaDePagamento);
    }
}

/// <summary>Contas a pagar sobre o motor: títulos de natureza Pagar, aprovações e recorrências.</summary>
public sealed class ContasAPagarSobreOMotor(IConsultasDoFinanceiro consultas, IServicoDeTitulos titulos, IServicoDeMovimentos movimentos, IServicoDeAprovacoes aprovacoes,
    IServicoDeRecorrencias recorrencias, IServicoDeCadastrosFinanceiros cadastros, IRelogio relogio) : IContasAPagar
{
    public async Task<ResultadoDaAcao> EstornarPagamentoAsync(Guid contaId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi estornado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do estorno." });
        var lista = await consultas.ListarTitulosAsync(new M.FiltroDeTitulos(NaturezaDoTitulo.Pagar, SituacaoNoFiltro.Todos, TamanhoDaPagina: 500), ct);
        var linha = lista.Pagina.Itens.FirstOrDefault(i => i.ParcelaId == contaId);
        var d = linha is null ? null : await consultas.ObterTituloAsync(linha.TituloId, ct);
        var ultimo = d?.Movimentos.Where(m => !m.Estornado && !m.EhEstorno && m.ParcelaId == contaId).OrderByDescending(m => m.Data).FirstOrDefault();
        if (ultimo is null) return ResultadoDaAcao.Recusado("Esta conta não tem pagamento para estornar: recarregue a lista.");
        return Traducao.Acao(await movimentos.EstornarAsync(ultimo.MovimentoId, motivo.Trim(), null, ct), "Pagamento estornado: a conta voltou a ficar em aberto e o estorno ficou na trilha.");
    }

    public async Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do cancelamento." });
        return Traducao.Acao(await titulos.CancelarAsync(tituloId, motivo.Trim(), ct), "Conta cancelada: ela continua na trilha, com o motivo.");
    }

    public async Task<ListaDeContas> ListarAsync(FiltroDeContas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var situacao = filtro.Situacao switch
        {
            null => SituacaoNoFiltro.Todos,
            SituacaoDaConta.Vencida => SituacaoNoFiltro.Vencidos,
            SituacaoDaConta.AguardandoAprovacao => SituacaoNoFiltro.AguardandoAprovacao,
            SituacaoDaConta.Paga => SituacaoNoFiltro.Quitados,
            SituacaoDaConta.Estornada => SituacaoNoFiltro.Cancelados,
            _ => SituacaoNoFiltro.EmAberto
        };
        var hoje = relogio.Hoje;
        var l = await consultas.ListarTitulosAsync(new M.FiltroDeTitulos(NaturezaDoTitulo.Pagar, situacao, filtro.Busca.Length == 0 ? null : filtro.Busca, filtro.De, filtro.Ate, TamanhoDaPagina: 500), ct);
        var r = await consultas.ObterResumoAsync(NaturezaDoTitulo.Pagar, hoje.Year, hoje.Month, ct);
        var c = l.Contadores;
        var itens = l.Pagina.Itens.Select(i => new ContaAPagar(i.ParcelaId, i.TituloId, i.Vencimento, i.Contraparte, i.Descricao, i.Categoria,
            i.Recorrente ? "recorrente" : i.TotalDeParcelas == 1 ? "única" : $"{i.NumeroDaParcela} de {i.TotalDeParcelas}", i.Saldo > 0 ? i.Saldo : i.Valor,
            i.Aprovacao == SituacaoDaAprovacao.Aguardando ? SituacaoDaConta.AguardandoAprovacao : i.Situacao switch
            {
                SituacaoDaParcela.Vencida => SituacaoDaConta.Vencida,
                SituacaoDaParcela.Quitada => SituacaoDaConta.Paga,
                SituacaoDaParcela.Cancelada => SituacaoDaConta.Estornada,
                _ => i.Vencimento == hoje ? SituacaoDaConta.VenceHoje : SituacaoDaConta.EmAberto
            }, i.Recorrente)).ToList();
        return new(itens, new(c.EmAberto, c.Vencidos, c.AguardandoAprovacao, c.Quitados, c.Todos),
            new(r.VenceHoje.Valor, r.VenceHoje.Quantidade, r.Vencido.Valor, r.Vencido.Quantidade, r.Vencido.MaisAntigo, r.EmAbertoNoMes.Valor, r.BaixadoNoMes, r.AguardandoAprovacao.Quantidade),
            l.SaldoDoFiltro);
    }

    public IReadOnlyList<ParcelaProposta> DividirEmParcelas(decimal total, int vezes, DateOnly primeiroVencimento)
        => total <= 0 || vezes < 1 ? [] : titulos.SimularParcelas(total, vezes, primeiroVencimento).Parcelas.Select(p => new ParcelaProposta(p.Numero, p.Vencimento, p.Valor)).ToList();

    public T.BoletoLido LerBoleto(string linhaDigitavel)
    {
        var r = titulos.LerBoleto(linhaDigitavel);
        return r.Sucesso && r.Valor is { } b ? new(true, null, b.Valor, b.Vencimento, b.NomeDoBanco ?? b.CodigoDoBanco) : new(false, r.Mensagem ?? "Boleto não reconhecido.", null, null, null);
    }

    private static readonly IReadOnlyDictionary<string, string> CamposDoLancamento = new Dictionary<string, string>
    {
        ["competencia"] = nameof(ComandoDeConta.Parcelas),
        ["vencimento"] = nameof(ComandoDeConta.Parcelas),
        ["parcelas"] = nameof(ComandoDeConta.Parcelas),
        ["categoria"] = nameof(ComandoDeConta.CategoriaId),
        ["contraparte"] = nameof(ComandoDeConta.CredorId),
    };

    public async Task<ResultadoDaAcao> LancarAsync(ComandoDeConta comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (Traducao.Faltando((comando.CredorId is null, nameof(comando.CredorId), "Escolha o credor, ou cadastre um novo."),
                (string.IsNullOrWhiteSpace(comando.Descricao), nameof(comando.Descricao), "Escreva o que está sendo pago."),
                (comando.CategoriaId is null, nameof(comando.CategoriaId), "Escolha a categoria do plano de contas."),
                (comando.ValorTotal is not > 0, nameof(comando.ValorTotal), "Informe o valor total."),
                (comando.Parcelas.Count == 0, nameof(comando.Parcelas), "Informe o primeiro vencimento.")) is { } falta)
            return falta;
        if (comando.JaPaga is { } paga) return await LancarJaPagaAsync(comando, paga, ct);
        var primeiro = comando.Parcelas[0].Vencimento;
        var r = await titulos.LancarAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, comando.CredorId!.Value, comando.Descricao!.Trim(), comando.Documento, comando.CategoriaId!.Value,
            new DateOnly(primeiro.Year, primeiro.Month, 1), comando.Parcelas.Select(p => new ParcelaInformada(p.Valor, p.Vencimento)).ToList(),
            comando.CentroDeCustoId is { } cc ? [new ParteDoRateio(cc, 100)] : null, LinhaDigitavel: comando.LinhaDigitavel, ChaveDeIdempotencia: comando.ChaveDeIdempotencia), ct);
        // A competência é o mês do primeiro vencimento: o mês fechado aparece no campo Primeiro vencimento (B59).
        return Traducao.Acao(r, comando.Parcelas.Count == 1 ? "Conta lançada." : $"{comando.Parcelas.Count} parcelas lançadas. A primeira vence em {Formato.Data(primeiro)}.",
            CamposDoLancamento);
    }

    /// <summary>Lançar e pagar no mesmo ato: o motor grava a conta e o pagamento num salvamento só (LancarAVistaAsync).</summary>
    private async Task<ResultadoDaAcao> LancarJaPagaAsync(ComandoDeConta comando, PagamentoNoLancamento paga, CancellationToken ct)
    {
        if (Traducao.Faltando((comando.Parcelas.Count > 1, nameof(comando.Parcelas), "Conta já paga é em uma vez só: escolha 1 vez, ou lance sem pagar."),
                (paga.Data is null, nameof(paga.Data), "Informe a data do pagamento."),
                (paga.Forma is null, nameof(paga.Forma), "Escolha a forma do pagamento."),
                (paga.ContaFinanceiraId is null, nameof(paga.ContaFinanceiraId), "Escolha de qual conta o dinheiro saiu.")) is { } falta)
            return falta;
        var forma = await Traducao.FormaAsync(cadastros, paga.Forma, ct);
        var r = await movimentos.LancarAVistaAsync(new LancamentoAVista(NaturezaDoTitulo.Pagar, comando.CredorId!.Value, comando.Descricao!.Trim(), comando.CategoriaId!.Value,
            paga.ContaFinanceiraId!.Value, paga.Data!.Value, comando.ValorTotal!.Value, forma, comando.Documento,
            comando.CentroDeCustoId is { } cc ? [new ParteDoRateio(cc, 100)] : null, comando.ChaveDeIdempotencia), ct);
        return Traducao.Acao(r, $"Conta lançada e paga: {Formato.Dinheiro(comando.ValorTotal.Value)} em {Formato.Data(paga.Data.Value)}.", Traducao.CamposDaBaixa);
    }

    public async Task<ResultadoDaAcao> PagarAsync(ComandoDePagamento comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (Traducao.Faltando((comando.Data is null, nameof(comando.Data), "Informe a data do pagamento."),
                (comando.ContaFinanceiraId is null, nameof(comando.ContaFinanceiraId), "Escolha de qual conta o dinheiro saiu.")) is { } falta)
            return falta;
        var sugestao = await movimentos.SugerirBaixaAsync(comando.ContaId, comando.Data, ct);
        if (!sugestao.Sucesso || sugestao.Valor is not { } s) return Traducao.Acao(sugestao, string.Empty);
        var forma = await Traducao.FormaAsync(cadastros, comando.Forma, ct);
        var r = await movimentos.RegistrarBaixaAsync(new BaixaInformada(comando.ContaId, comando.ContaFinanceiraId!.Value, comando.Data!.Value, s.Saldo,
            comando.Juros ?? 0, 0, comando.Desconto ?? 0, forma, ChaveDeIdempotencia: comando.ChaveDeIdempotencia), ct);
        return Traducao.Acao(r, $"Pagamento de {Formato.Dinheiro(s.Saldo + (comando.Juros ?? 0) - (comando.Desconto ?? 0))} registrado.", Traducao.CamposDaBaixa);
    }

    public async Task<ResultadoDaAcao> AprovarAsync(Guid contaId, CancellationToken ct = default)
        => Traducao.Acao(await aprovacoes.AprovarAsync(contaId, ct), "Conta aprovada. Ela entra na lista de pagamentos.");

    public async Task<ResultadoDaAcao> RecusarAsync(Guid contaId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi recusado.", new Dictionary<string, string> { ["Motivo"] = "Escreva o motivo da recusa: ele chega a quem lançou." });
        return Traducao.Acao(await aprovacoes.RecusarAsync(contaId, motivo.Trim(), ct), "Pagamento recusado. Quem lançou vê o motivo.");
    }

    public async Task<IReadOnlyList<ContaRecorrente>> RecorrentesAsync(CancellationToken ct = default)
        => (await recorrencias.ListarAsync(NaturezaDoTitulo.Pagar, ct)).Select(r => new ContaRecorrente(r.Id, r.Contraparte, r.Descricao, r.Categoria, r.Valor, r.DiaDoVencimento,
            r.IntervaloEmMeses switch { 3 => FrequenciaDaRecorrencia.Trimestral, 12 => FrequenciaDaRecorrencia.Anual, _ => FrequenciaDaRecorrencia.Mensal },
            r.ProximoVencimento ?? r.Inicio, r.Ativa && !r.Pausada)).ToList();

    public async Task<ResultadoDaAcao> CriarRecorrenteAsync(ComandoDeRecorrente comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (Traducao.Faltando((comando.CredorId is null, nameof(comando.CredorId), "Escolha o credor."),
                (string.IsNullOrWhiteSpace(comando.Descricao), nameof(comando.Descricao), "Escreva o que é pago todo mês."),
                (comando.CategoriaId is null, nameof(comando.CategoriaId), "Escolha a categoria."),
                (comando.Valor is null, nameof(comando.Valor), "Informe o valor."),
                (comando.Valor is <= 0, nameof(comando.Valor), "O valor tem de ser maior que zero."),
                (comando.DiaDoVencimento is not (>= 1 and <= 31), nameof(comando.DiaDoVencimento), "Dia de 1 a 31.")) is { } falta)
            return falta;
        var hoje = relogio.Hoje;
        var intervalo = comando.Frequencia switch { FrequenciaDaRecorrencia.Trimestral => 3, FrequenciaDaRecorrencia.Anual => 12, _ => 1 };
        var r = await recorrencias.CriarAsync(new NovaRecorrencia(NaturezaDoTitulo.Pagar, comando.CredorId!.Value, comando.Descricao!.Trim(), comando.CategoriaId!.Value,
            comando.Valor!.Value, comando.DiaDoVencimento!.Value, intervalo, new DateOnly(hoje.Year, hoje.Month, 1)), ct);
        return Traducao.Acao(r, "Conta recorrente criada.");
    }

    /// <summary>Pausar cancela as contas futuras ainda sem pagamento; reativar volta a gerar a partir de agora (os meses da pausa não voltam).</summary>
    public async Task<ResultadoDaAcao> PausarRecorrenteAsync(Guid id, bool pausar, CancellationToken ct = default)
    {
        var r = pausar ? await recorrencias.PausarAsync(id, null, ct) : await recorrencias.ReativarAsync(id, null, ct);
        return Traducao.Acao(r, pausar
            ? $"Pausada. {Contas(r.Valor)} futura{(r.Valor == 1 ? "" : "s")} sem pagamento cancelada{(r.Valor == 1 ? "" : "s")}; as já pagas ficam."
            : $"Reativada. {Contas(r.Valor)} lançada{(r.Valor == 1 ? "" : "s")} a partir de agora; os meses da pausa não voltam.");
    }

    private static string Contas(int n) => n == 1 ? "1 conta" : $"{n} contas";
}
