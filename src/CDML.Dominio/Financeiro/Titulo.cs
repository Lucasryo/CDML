namespace CDML.Dominio.Financeiro;

public enum NaturezaDoTitulo
{
    Receber = 1,
    Pagar = 2
}

/// <summary>De onde o título nasceu. Só informa e filtra: nenhuma regra decide pelo nome de quem originou.</summary>
public enum OrigemDoTitulo
{
    Manual = 1,
    Recorrencia = 2,
    Atendimento = 3,
    LoteDeConvenio = 4,
    Repasse = 5,
    Conciliacao = 6,
    Importacao = 7,

    /// <summary>A conta a pagar nasceu da nota de entrada do estoque (mesmo salvamento da entrada).</summary>
    Estoque = 8
}

/// <summary>Situação de uma parcela, sempre calculada (nunca gravada): valor, quanto já foi baixado, vencimento e cancelamento.</summary>
public enum SituacaoDaParcela
{
    Aberta = 1,
    Vencida = 2,

    /// <summary>"Recebida em parte" (a receber) ou "paga em parte" (a pagar).</summary>
    EmParte = 3,

    /// <summary>"Recebida" ou "paga".</summary>
    Quitada = 4,
    Cancelada = 5
}

/// <summary>Alçada: a conta a pagar acima do limite do gestor só pode ser paga depois de aprovada.</summary>
public enum SituacaoDaAprovacao
{
    NaoExige = 0,
    Aguardando = 1,
    Aprovada = 2,
    Recusada = 3
}

/// <summary>Parcela planejada antes de virar título: o vencimento já vem ajustado para dia útil por quem chama.</summary>
public sealed record ParcelaPlanejada(decimal Valor, DateOnly VencimentoOriginal, DateOnly Vencimento);

/// <summary>Parte do rateio informada na tela: centro de custo e percentual (a soma dá 100).</summary>
public sealed record ParteDoRateio(Guid CentroDeCustoId, decimal Percentual);

/// <summary>Dados de uma baixa (pagamento ou recebimento de uma parcela).</summary>
/// <param name="Principal">Quanto abate do saldo da parcela.</param>
/// <param name="NovoVencimentoDoSaldo">Baixa parcial: novo vencimento do que sobrou (opcional).</param>
public sealed record DadosDaBaixa(
    Guid ParcelaId,
    Guid ContaFinanceiraId,
    DateOnly Data,
    decimal Principal,
    decimal Juros,
    decimal Multa,
    decimal Desconto,
    Guid? FormaDePagamentoId,
    DateOnly? NovoVencimentoDoSaldo,
    Guid? SessaoDeCaixaId,
    Guid? ChaveDeIdempotencia,
    string? Observacao);

/// <summary>Uma parte do rateio de um título por centro de custo.</summary>
public sealed class RateioDoTitulo
{
    private RateioDoTitulo()
    {
    }

    internal RateioDoTitulo(Guid centroDeCustoId, decimal percentual)
    {
        CentroDeCustoId = centroDeCustoId;
        Percentual = percentual;
    }

    public Guid CentroDeCustoId { get; private set; }

    public decimal Percentual { get; private set; }

    public static IReadOnlyList<RateioDoTitulo> Validar(IReadOnlyList<ParteDoRateio>? partes)
    {
        if (partes is null || partes.Count == 0)
        {
            return [];
        }

        if (partes.Any(p => p.Percentual <= 0 || p.Percentual > 100 || !Dinheiro.TemDuasCasas(p.Percentual)))
        {
            throw new RegraVioladaException("Cada percentual do rateio fica entre 0,01% e 100%, com até duas casas.", "rateio");
        }

        if (partes.Select(p => p.CentroDeCustoId).Distinct().Count() != partes.Count)
        {
            throw new RegraVioladaException("O mesmo centro de custo aparece duas vezes no rateio: junte as linhas.", "rateio");
        }

        var soma = partes.Sum(p => p.Percentual);
        if (soma != 100m)
        {
            throw new RegraVioladaException($"O rateio por centro de custo soma {soma:0.##}%: ajuste para 100%.", "rateio");
        }

        return partes.Select(p => new RateioDoTitulo(p.CentroDeCustoId, p.Percentual)).ToList();
    }
}

/// <summary>Multa e juros de atraso combinados para o título; a baixa sugere os valores e a pessoa confere.</summary>
public sealed class Encargos
{
    public Encargos(decimal multaPercentual, decimal jurosAoMesPercentual)
    {
        if (multaPercentual is < 0 or > 100 || jurosAoMesPercentual is < 0 or > 100)
        {
            throw new RegraVioladaException("Multa e juros ficam entre 0% e 100%.", "encargos");
        }

        MultaPercentual = multaPercentual;
        JurosAoMesPercentual = jurosAoMesPercentual;
    }

    private Encargos()
    {
    }

    public decimal MultaPercentual { get; private set; }

    /// <summary>Juros simples ao mês, cobrados por dia de atraso (mês comercial de 30 dias).</summary>
    public decimal JurosAoMesPercentual { get; private set; }

    public static Encargos Nenhum() => new(0, 0);

    /// <summary>Multa e juros sugeridos para pagar <paramref name="saldo"/> em <paramref name="data"/>. Cada um é arredondado à parte.</summary>
    public (decimal Multa, decimal Juros) CalcularAtraso(decimal saldo, DateOnly vencimento, DateOnly data)
    {
        var dias = data.DayNumber - vencimento.DayNumber;
        if (dias <= 0 || saldo <= 0)
        {
            return (0m, 0m);
        }

        var multa = Dinheiro.Arredondar(saldo * MultaPercentual / 100m);
        var juros = Dinheiro.Arredondar(saldo * JurosAoMesPercentual / 100m / 30m * dias);
        return (multa, juros);
    }
}

/// <summary>
/// A obrigação: a receber ou a pagar, de quem, de que competência, em quantas parcelas. O dinheiro
/// não mora aqui: mora nos <see cref="Movimento"/>s. A parcela só acompanha quanto já foi baixado,
/// sempre no mesmo salvamento do movimento que a baixou.
/// </summary>
public sealed partial class Titulo
{
    public const int MaximoDeParcelas = 360;

    private readonly List<Parcela> _parcelas = [];
    private readonly List<RateioDoTitulo> _rateio = [];

    private Titulo()
    {
        Descricao = string.Empty;
        CriadoPorNome = string.Empty;
        Encargos = Encargos.Nenhum();
    }

    public Guid Id { get; private set; }

    public NaturezaDoTitulo Natureza { get; private set; }

    public Guid ContraparteId { get; private set; }
    /// <summary>
    /// Só pela mescla de cadastros duplicados de paciente (a MESMA pessoa cadastrada duas vezes, decisão em
    /// docs/decisoes/recepcao.md): o registro passa para o cadastro que fica. Nada mais muda — valor, situação e trilha ficam.
    /// </summary>
    public void TransferirContraparte(Guid contraparteId)
    {
        if (contraparteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o cliente ou fornecedor.", "contraparte");
        }

        ContraparteId = contraparteId;
    }


    public string Descricao { get; private set; }

    /// <summary>Número da nota, do boleto ou do recibo, se houver.</summary>
    public string? Documento { get; private set; }

    public Guid CategoriaId { get; private set; }

    /// <summary>Mês a que o fato pertence (sempre o dia 1). É o que o resultado do mês lê.</summary>
    public DateOnly Competencia { get; private set; }

    public OrigemDoTitulo Origem { get; private set; }

    /// <summary>Chave contra repetição de quem gera títulos sozinho (recorrência, lote). Única no banco.</summary>
    public string? ChaveDeOrigem { get; private set; }

    public Guid? RecorrenciaId { get; private set; }

    public string? LinhaDigitavel { get; private set; }

    public string? Observacao { get; private set; }

    public Encargos Encargos { get; private set; }

    public IReadOnlyList<Parcela> Parcelas => _parcelas;

    public IReadOnlyList<RateioDoTitulo> Rateio => _rateio;

    public DateTimeOffset CriadoEm { get; private set; }

    public Guid? CriadoPorId { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public bool Cancelado => CanceladoEm is not null;

    public decimal ValorTotal => _parcelas.Sum(p => p.Valor);

    /// <summary>+1 para receber (o dinheiro entra), −1 para pagar (o dinheiro sai).</summary>
    public decimal Sinal => Natureza == NaturezaDoTitulo.Receber ? 1m : -1m;

    public static Titulo Criar(
        NaturezaDoTitulo natureza,
        Guid contraparteId,
        string descricao,
        string? documento,
        Guid categoriaId,
        DateOnly competencia,
        IReadOnlyList<ParcelaPlanejada> parcelas,
        IReadOnlyList<ParteDoRateio>? rateio,
        Encargos? encargos,
        OrigemDoTitulo origem,
        Autor autor,
        DateTimeOffset agora,
        string? chaveDeOrigem = null,
        Guid? recorrenciaId = null)
    {
        ArgumentNullException.ThrowIfNull(parcelas);
        ArgumentNullException.ThrowIfNull(autor);
        if (contraparteId == Guid.Empty)
        {
            throw new RegraVioladaException(natureza == NaturezaDoTitulo.Receber ? "Informe de quem receber." : "Informe a quem pagar.", "contraparte");
        }

        if (categoriaId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha a categoria do plano de contas.", "categoria");
        }

        if (parcelas.Count == 0)
        {
            throw new RegraVioladaException("Informe ao menos uma parcela.", "parcelas");
        }

        if (parcelas.Count > MaximoDeParcelas)
        {
            throw new RegraVioladaException($"No máximo {MaximoDeParcelas} parcelas por título.", "parcelas");
        }

        var titulo = new Titulo
        {
            Id = Guid.NewGuid(),
            Natureza = natureza,
            ContraparteId = contraparteId,
            CategoriaId = categoriaId,
            Competencia = PrimeiroDia(competencia),
            Origem = origem,
            ChaveDeOrigem = chaveDeOrigem,
            RecorrenciaId = recorrenciaId,
            Encargos = encargos ?? Encargos.Nenhum(),
            CriadoEm = agora,
            CriadoPorId = autor.Id,
            CriadoPorNome = autor.Nome,
        };
        titulo.DefinirDescricao(descricao, documento);
        titulo._rateio.AddRange(RateioDoTitulo.Validar(rateio));
        for (var i = 0; i < parcelas.Count; i++)
        {
            titulo._parcelas.Add(Parcela.Criar(titulo.Id, i + 1, parcelas[i]));
        }

        return titulo;
    }

    public static DateOnly PrimeiroDia(DateOnly data) => new(data.Year, data.Month, 1);

    public void DefinirDescricao(string descricao, string? documento)
    {
        if (string.IsNullOrWhiteSpace(descricao))
        {
            throw new RegraVioladaException("Descreva a conta (por exemplo, \"Aluguel de novembro\").", "descricao");
        }

        if (descricao.Trim().Length > 300)
        {
            throw new RegraVioladaException("A descrição passa de 300 caracteres: resuma.", "descricao");
        }

        Descricao = descricao.Trim();
        Documento = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim();
    }

    /// <summary>Troca categoria e rateio (o que não é dinheiro). Título cancelado não muda.</summary>
    public void Reclassificar(Guid categoriaId, IReadOnlyList<ParteDoRateio>? rateio)
    {
        if (Cancelado)
        {
            throw new RegraVioladaException("Este título está cancelado: não muda mais.", "titulo");
        }

        if (categoriaId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha a categoria do plano de contas.", "categoria");
        }

        var novo = RateioDoTitulo.Validar(rateio);
        CategoriaId = categoriaId;
        _rateio.Clear();
        _rateio.AddRange(novo);
    }

    public void DefinirObservacao(string? observacao) => Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();

    public void DefinirLinhaDigitavel(string? linha) => LinhaDigitavel = string.IsNullOrWhiteSpace(linha) ? null : new string(linha.Where(char.IsAsciiDigit).ToArray());

    public Parcela ObterParcela(Guid parcelaId) =>
        _parcelas.FirstOrDefault(p => p.Id == parcelaId)
        ?? throw new RegraVioladaException("Parcela não encontrada neste título.", "parcela");

    /// <summary>
    /// Registra a baixa (total ou parcial) de uma parcela e devolve o movimento em conta, que é a
    /// prova do dinheiro. Recusa valor acima do saldo, parcela cancelada e conta a pagar que espera aprovação.
    /// </summary>
    public Movimento Baixar(DadosDaBaixa dados, decimal? limiteDeAprovacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        if (Cancelado)
        {
            throw new RegraVioladaException("Este título está cancelado: não recebe pagamento.", "titulo");
        }

        var parcela = ObterParcela(dados.ParcelaId);
        var aprovacao = parcela.Aprovacao(Natureza, limiteDeAprovacao);
        if (aprovacao == SituacaoDaAprovacao.Aguardando)
        {
            throw new RegraVioladaException(
                $"Esta conta passa do limite de {Dinheiro.Formatar(limiteDeAprovacao!.Value)} e aguarda a aprovação do gestor antes de ser paga.", "aprovacao");
        }

        if (aprovacao == SituacaoDaAprovacao.Recusada)
        {
            throw new RegraVioladaException("O gestor recusou o pagamento desta conta: veja o motivo no histórico.", "aprovacao");
        }

        foreach (var (valor, campo, nome) in new[] { (dados.Principal, "valor", "O valor"), (dados.Juros, "juros", "Os juros"), (dados.Multa, "multa", "A multa"), (dados.Desconto, "desconto", "O desconto") })
        {
            if (valor < 0)
            {
                throw new RegraVioladaException($"{nome} não pode ser negativo.", campo);
            }

            if (!Dinheiro.TemDuasCasas(valor))
            {
                throw new RegraVioladaException($"{nome} tem no máximo duas casas decimais.", campo);
            }
        }

        var total = dados.Principal + dados.Juros + dados.Multa - dados.Desconto;
        if (dados.Principal > 0 && total <= 0)
        {
            throw new RegraVioladaException("O total pago ficou zero ou negativo: confira o desconto.", "desconto");
        }

        parcela.AplicarBaixa(dados.Principal, dados.NovoVencimentoDoSaldo, dados.Data);

        return Movimento.DeBaixa(this, parcela, dados, Sinal * total, autor, agora);
    }

    /// <summary>Estorna uma baixa: novo movimento inverso, ligado ao original, com motivo. O saldo volta para a parcela.</summary>
    public Movimento EstornarBaixa(Movimento original, string motivo, DateOnly data, Guid? sessaoDeCaixaId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.TituloId != Id || original.ParcelaId is null)
        {
            throw new RegraVioladaException("Este movimento não é uma baixa deste título.", "movimento");
        }

        if (original.Tipo == TipoDeMovimento.SaidaDoBalcao) throw new RegraVioladaException("Esta é uma saída do balcão: desfaça em Entradas e saídas.", "movimento");
        var estorno = SemPassarDoBaixado(original).Estornar(motivo, data, sessaoDeCaixaId, autor, agora);
        ObterParcela(original.ParcelaId.Value).DesfazerBaixa(original.ValorPrincipal);
        return estorno;
    }

    /// <summary>Cancela o título inteiro. Só sem baixa viva: o que foi pago se estorna antes.</summary>
    public void Cancelar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Cancelado)
        {
            throw new RegraVioladaException("Este título já está cancelado.", "titulo");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo do cancelamento.", "motivo");
        }

        if (_parcelas.Any(p => p.ValorBaixado != 0))
        {
            throw new RegraVioladaException("Esta conta tem pagamento registrado: devolva os pagamentos antes de cancelar.", "titulo");
        }

        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
        MotivoDoCancelamento = motivo.Trim();
    }

    /// <summary>
    /// Título cancelado devolve a chave de origem (fica com um sufixo único), para quem o gerou poder
    /// gerar a mesma competência de novo. Só para título já cancelado.
    /// </summary>
    public void LiberarChaveDeOrigem()
    {
        if (!Cancelado)
        {
            throw new RegraVioladaException("Só título cancelado libera a chave de origem.", "titulo");
        }

        if (ChaveDeOrigem is { } chave && !chave.Contains(":cancelado:", StringComparison.Ordinal))
        {
            ChaveDeOrigem = $"{chave}:cancelado:{Id:N}";
        }
    }

    /// <summary>
    /// Soma um valor ao título de uma parcela só (o recebível do convênio por competência, que cresce a
    /// cada guia baixada). Título cancelado não soma: quem chama abre outro.
    /// </summary>
    public void AcrescentarAoValor(decimal valor)
    {
        if (Cancelado)
        {
            throw new RegraVioladaException("Este título está cancelado: não recebe valor novo.", "titulo");
        }

        if (_parcelas.Count != 1)
        {
            throw new RegraVioladaException("Só título de uma parcela recebe valor somado.", "titulo");
        }

        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("O valor somado é maior que zero, com duas casas.", "valor");
        }

        var p = _parcelas[0];
        p.Replanejar(p.Valor + valor, p.VencimentoOriginal, p.Vencimento);
    }

    /// <summary>
    /// Quanto o valor deste título ainda pode ser abatido: o saldo em aberto da parcela única. O que já foi recebido não se
    /// abate (o valor nunca fica abaixo do já baixado). Zero para título cancelado ou de mais de uma parcela.
    /// </summary>
    public decimal AbativelDoValor => Cancelado || _parcelas.Count != 1 ? 0m : Math.Max(0m, _parcelas[0].Saldo);

    /// <summary>
    /// Abate <paramref name="valor"/> do título de uma parcela (a glosa do convênio). O valor da parcela desce; o ajuste fica
    /// gravado com origem, motivo, autor e o mês em que conta. Recusa título cancelado e valor acima do saldo em aberto: o
    /// que já foi recebido não se abate.
    /// </summary>
    public AjusteDeValorDoTitulo AbaterDoValor(decimal valor, DateOnly data, DateOnly competencia, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var p = ParcelaUnicaParaAjuste(valor);
        if (valor > p.Saldo)
        {
            throw new RegraVioladaException(
                $"O abatimento ({Dinheiro.Formatar(valor)}) passa do saldo em aberto do título ({Dinheiro.Formatar(Math.Max(0m, p.Saldo))}): o que já foi recebido não se abate.", "valor");
        }

        p.AjustarValor(p.Valor - valor);
        return AjusteDeValorDoTitulo.Novo(this, p, -valor, data, competencia, origem, referenciaId, motivo, autor, agora);
    }

    /// <summary>
    /// Baixa o valor do título (de qualquer número de parcelas) até <paramref name="novoTotal"/>, da última parcela para a primeira,
    /// nunca abaixo do que cada uma já recebeu (o cancelamento do pacote: o que não foi usado nem pago deixa de ser devido). Um
    /// ajuste gravado por parcela que mudou. Recusa título cancelado e total abaixo do já recebido.
    /// </summary>
    public IReadOnlyList<AjusteDeValorDoTitulo> ReduzirParaOValor(decimal novoTotal, DateOnly data, DateOnly competencia, string origem, Guid? referenciaId, string motivo,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Cancelado)
        {
            throw new RegraVioladaException("Este título está cancelado: o valor dele não muda mais.", "titulo");
        }

        var baixado = _parcelas.Sum(p => p.ValorBaixado);
        if (novoTotal < baixado || !Dinheiro.TemDuasCasas(novoTotal))
        {
            throw new RegraVioladaException($"O valor do título não fica abaixo do que já foi recebido ({Dinheiro.Formatar(baixado)}).", "valor");
        }

        var excesso = _parcelas.Sum(p => p.Valor) - novoTotal;
        var ajustes = new List<AjusteDeValorDoTitulo>();
        foreach (var p in _parcelas.OrderByDescending(p => p.Numero))
        {
            if (excesso <= 0) break;
            var corte = Math.Min(excesso, p.Valor - p.ValorBaixado);
            if (corte <= 0) continue;
            p.AjustarValor(p.Valor - corte);
            ajustes.Add(AjusteDeValorDoTitulo.Novo(this, p, -corte, data, competencia, origem, referenciaId, motivo, autor, agora));
            excesso -= corte;
        }

        return ajustes;
    }

    /// <summary>Devolve <paramref name="valor"/> ao título de uma parcela (o recurso acatado), com o ajuste gravado. Título cancelado não recebe.</summary>
    public AjusteDeValorDoTitulo DevolverAoValor(decimal valor, DateOnly data, DateOnly competencia, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var p = ParcelaUnicaParaAjuste(valor);
        p.AjustarValor(p.Valor + valor);
        return AjusteDeValorDoTitulo.Novo(this, p, valor, data, competencia, origem, referenciaId, motivo, autor, agora);
    }

    /// <summary>v114: soma ao título de várias parcelas, na última ainda em aberto (ou na última), com o ajuste gravado.</summary>
    public AjusteDeValorDoTitulo SomarNaUltimaParcela(decimal valor, DateOnly data, DateOnly competencia, string origem, Guid? referenciaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Cancelado || valor <= 0 || !Dinheiro.TemDuasCasas(valor)) throw new RegraVioladaException("O valor somado é maior que zero, com duas casas, em título que não foi cancelado.", "valor");
        var p = _parcelas.OrderByDescending(x => x.Numero).FirstOrDefault(x => x.Saldo > 0) ?? _parcelas.OrderByDescending(x => x.Numero).First();
        p.AjustarValor(p.Valor + valor);
        return AjusteDeValorDoTitulo.Novo(this, p, valor, data, competencia, origem, referenciaId, motivo, autor, agora);
    }

    private Parcela ParcelaUnicaParaAjuste(decimal valor)
    {
        if (Cancelado)
        {
            throw new RegraVioladaException("Este título está cancelado: o valor dele não muda mais.", "titulo");
        }

        if (_parcelas.Count != 1)
        {
            throw new RegraVioladaException("Só título de uma parcela tem o valor ajustado.", "titulo");
        }

        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("O valor do ajuste é maior que zero, com duas casas.", "valor");
        }

        return _parcelas[0];
    }

    /// <summary>Recorrência alterada: o título gerado e ainda intocado (sem baixa) acompanha o novo valor.</summary>
    public bool AplicarAlteracaoDaRecorrencia(string descricao, Guid categoriaId, decimal valor, DateOnly vencimentoOriginal, DateOnly vencimento, IReadOnlyList<ParteDoRateio>? rateio)
    {
        if (Cancelado || _parcelas.Count != 1 || _parcelas[0].ValorBaixado != 0)
        {
            return false;
        }

        DefinirDescricao(descricao, Documento);
        CategoriaId = categoriaId;
        _rateio.Clear();
        _rateio.AddRange(RateioDoTitulo.Validar(rateio));
        _parcelas[0].Replanejar(valor, vencimentoOriginal, vencimento);
        return true;
    }
}

/// <summary>Uma parcela do título: valor, vencimento e quanto já foi baixado.</summary>
public sealed class Parcela
{
    private Parcela()
    {
    }

    public Guid Id { get; private set; }

    public Guid TituloId { get; private set; }

    public int Numero { get; private set; }

    public decimal Valor { get; private set; }

    /// <summary>A data combinada, antes do ajuste de dia útil.</summary>
    public DateOnly VencimentoOriginal { get; private set; }

    /// <summary>A data em que vence de fato: dia útil, ou o novo vencimento dado numa baixa parcial.</summary>
    public DateOnly Vencimento { get; private set; }

    /// <summary>Soma do principal dos movimentos vivos desta parcela (baixas menos estornos). Atualizado no mesmo salvamento do movimento.</summary>
    public decimal ValorBaixado { get; private set; }

    public DateOnly? UltimaBaixaEm { get; private set; }

    public DateTimeOffset? AprovadaEm { get; private set; }

    public string? AprovadaPorNome { get; private set; }

    public DateTimeOffset? RecusadaEm { get; private set; }

    public string? RecusadaPorNome { get; private set; }

    public string? MotivoDaRecusa { get; private set; }

    public decimal Saldo => Valor - ValorBaixado;

    internal static Parcela Criar(Guid tituloId, int numero, ParcelaPlanejada planejada)
    {
        var p = new Parcela { Id = Guid.NewGuid(), TituloId = tituloId, Numero = numero };
        p.Replanejar(planejada.Valor, planejada.VencimentoOriginal, planejada.Vencimento);
        return p;
    }

    public static SituacaoDaParcela CalcularSituacao(decimal valor, decimal valorBaixado, DateOnly vencimento, bool cancelada, DateOnly hoje)
    {
        if (cancelada)
        {
            return SituacaoDaParcela.Cancelada;
        }

        if (valorBaixado >= valor)
        {
            return SituacaoDaParcela.Quitada;
        }

        if (valorBaixado > 0)
        {
            return SituacaoDaParcela.EmParte;
        }

        return vencimento < hoje ? SituacaoDaParcela.Vencida : SituacaoDaParcela.Aberta;
    }

    public SituacaoDaParcela Situacao(bool tituloCancelado, DateOnly hoje) => CalcularSituacao(Valor, ValorBaixado, Vencimento, tituloCancelado, hoje);

    /// <summary>Atrasada: tem saldo e o vencimento já passou (vale também para quem pagou só uma parte).</summary>
    public bool EstaVencida(bool tituloCancelado, DateOnly hoje) => !tituloCancelado && Saldo > 0 && Vencimento < hoje;

    public SituacaoDaAprovacao Aprovacao(NaturezaDoTitulo natureza, decimal? limite)
    {
        if (RecusadaEm is not null)
        {
            return SituacaoDaAprovacao.Recusada;
        }

        if (natureza != NaturezaDoTitulo.Pagar || limite is null || Valor <= limite.Value)
        {
            return SituacaoDaAprovacao.NaoExige;
        }

        return AprovadaEm is null ? SituacaoDaAprovacao.Aguardando : SituacaoDaAprovacao.Aprovada;
    }

    public void Aprovar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        AprovadaEm = agora;
        AprovadaPorNome = autor.Nome;
        RecusadaEm = null;
        RecusadaPorNome = null;
        MotivoDaRecusa = null;
    }

    public void Recusar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo da recusa: quem lançou vai ler.", "motivo");
        }

        if (ValorBaixado != 0)
        {
            throw new RegraVioladaException("Esta conta já tem pagamento registrado: devolva o pagamento antes de recusar.", "aprovacao");
        }

        RecusadaEm = agora;
        RecusadaPorNome = autor.Nome;
        MotivoDaRecusa = motivo.Trim();
        AprovadaEm = null;
        AprovadaPorNome = null;
    }

    public void AlterarVencimento(DateOnly vencimentoOriginal, DateOnly vencimento)
    {
        if (Saldo <= 0)
        {
            throw new RegraVioladaException("Esta parcela já está quitada: o vencimento não muda mais.", "vencimento");
        }

        VencimentoOriginal = vencimentoOriginal;
        Vencimento = vencimento;
    }

    internal void Replanejar(decimal valor, DateOnly vencimentoOriginal, DateOnly vencimento)
    {
        if (valor <= 0)
        {
            throw new RegraVioladaException($"O valor da parcela {Numero} deve ser maior que zero.", "valor");
        }

        if (!Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException($"O valor da parcela {Numero} tem no máximo duas casas decimais.", "valor");
        }

        if (vencimento < vencimentoOriginal)
        {
            throw new RegraVioladaException("O vencimento ajustado não pode ser antes da data combinada.", "vencimento");
        }

        Valor = valor;
        VencimentoOriginal = vencimentoOriginal;
        Vencimento = vencimento;
    }

    internal void AplicarBaixa(decimal principal, DateOnly? novoVencimentoDoSaldo, DateOnly data)
    {
        if (principal <= 0)
        {
            throw new RegraVioladaException("Informe quanto do valor da conta foi pago (maior que zero).", "valor");
        }

        if (Saldo <= 0)
        {
            throw new RegraVioladaException("Esta parcela já está quitada.", "parcela");
        }

        if (principal > Saldo)
        {
            throw new RegraVioladaException(
                $"O valor ({Dinheiro.Formatar(principal)}) passa do saldo da parcela ({Dinheiro.Formatar(Saldo)}). A diferença, se for juros ou multa, vai no campo próprio.", "valor");
        }

        ValorBaixado += principal;
        UltimaBaixaEm = data;
        if (novoVencimentoDoSaldo is { } novo)
        {
            if (Saldo <= 0)
            {
                throw new RegraVioladaException("O novo vencimento só vale para baixa parcial: esta baixa quita a parcela.", "novoVencimento");
            }

            if (novo < data)
            {
                throw new RegraVioladaException("O novo vencimento do saldo não pode ser antes da data do pagamento.", "novoVencimento");
            }

            Vencimento = novo;
        }
    }

    internal void DesfazerBaixa(decimal principal) => ValorBaixado -= principal;

    /// <summary>
    /// Novo valor por ajuste (glosa, recurso): pode chegar a zero (a glosa total de tudo o que o título somava), nunca abaixo
    /// do que já foi baixado. Vencimento não muda.
    /// </summary>
    internal void AjustarValor(decimal novo)
    {
        if (novo < 0 || !Dinheiro.TemDuasCasas(novo))
        {
            throw new RegraVioladaException("O valor da parcela fica em zero ou mais, com duas casas.", "valor");
        }

        if (novo < ValorBaixado)
        {
            throw new RegraVioladaException($"O valor da parcela não fica abaixo do que já foi recebido ({Dinheiro.Formatar(ValorBaixado)}).", "valor");
        }

        Valor = novo;
    }
}
