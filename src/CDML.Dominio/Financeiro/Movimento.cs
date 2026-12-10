namespace CDML.Dominio.Financeiro;

public enum TipoDeMovimento
{
    Recebimento = 1,
    Pagamento = 2,
    Transferencia = 3,
    Tarifa = 4,

    /// <summary>Diferença entre o contado e o esperado na abertura ou no fechamento do caixa.</summary>
    DiferencaDeCaixa = 5,
    Estorno = 6,

    /// <summary>Caixa simples (26/11/2026): a saída lançada no balcão (troco, compra pequena, devolução), com motivo e categoria.</summary>
    SaidaDoBalcao = 7
}

/// <summary>Para que serve uma transferência: comum entre contas, sangria (sai do caixa) ou suprimento (entra no caixa).</summary>
public enum EspecieDeTransferencia
{
    Comum = 1,
    Sangria = 2,
    Suprimento = 3
}

/// <summary>
/// O dinheiro mudando de lugar: a fonte da verdade do saldo. Valor positivo entra na conta,
/// negativo sai. Nunca se apaga nem se altera o valor: corrige-se com um estorno, que é outro
/// movimento, inverso, ligado a este.
/// </summary>
public sealed class Movimento
{
    private Movimento()
    {
        Descricao = string.Empty;
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ContaFinanceiraId { get; private set; }

    public DateOnly Data { get; private set; }

    /// <summary>Positivo: entrou na conta. Negativo: saiu.</summary>
    public decimal Valor { get; private set; }

    public TipoDeMovimento Tipo { get; private set; }

    public string Descricao { get; private set; }

    public Guid? FormaDePagamentoId { get; private set; }

    public Guid? TituloId { get; private set; }

    public Guid? ParcelaId { get; private set; }

    public Guid? ContraparteId { get; private set; }
    /// <summary>
    /// Só pela mescla de cadastros duplicados de paciente (a MESMA pessoa cadastrada duas vezes, decisão em
    /// docs/decisoes/recepcao.md): o registro passa para o cadastro que fica. Nada mais muda — valor, situação e trilha ficam.
    /// </summary>
    public void TransferirContraparte(Guid contraparteId) => ContraparteId = contraparteId;


    /// <summary>Quanto abateu do saldo da parcela (negativo no estorno).</summary>
    public decimal ValorPrincipal { get; private set; }

    public decimal Juros { get; private set; }

    public decimal Multa { get; private set; }

    public decimal Desconto { get; private set; }

    /// <summary>Tarifa e diferença de caixa: categoria do resultado (o título não existe).</summary>
    public Guid? CategoriaId { get; private set; }

    /// <summary>As duas pernas de uma transferência têm o mesmo identificador.</summary>
    public Guid? TransferenciaId { get; private set; }

    public EspecieDeTransferencia? EspecieDaTransferencia { get; private set; }

    public Guid? SessaoDeCaixaId { get; private set; }

    public Guid? EstornoDeId { get; private set; }

    public Guid? EstornadoPorId { get; private set; }

    public string? MotivoDoEstorno { get; private set; }

    public Guid? LinhaDoExtratoId { get; private set; }

    public DateTimeOffset? ConciliadoEm { get; private set; }

    public string? ConciliadoPorNome { get; private set; }

    /// <summary>Gerada pela tela ao abrir o formulário: o duplo clique manda a mesma chave e o banco recusa a segunda.</summary>
    public Guid? ChaveDeIdempotencia { get; private set; }

    public string? Observacao { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public Guid? RegistradoPorId { get; private set; }

    public string RegistradoPorNome { get; private set; }

    /// <summary>Vivo: nem foi estornado nem é um estorno. Só o vivo pode ser estornado ou conciliado.</summary>
    public bool Vivo => EstornadoPorId is null && EstornoDeId is null;

    public bool Conciliado => LinhaDoExtratoId is not null;

    /// <summary>
    /// v112 (dono: trocar a forma de pagamento sem estornar): o lançamento passa para a conta e a forma certas. Só o vivo e não
    /// conciliado; valor, data e título não mudam. Quem chama grava a trilha (quem, quando, de qual forma para qual, motivo).
    /// </summary>
    public void CorrigirFormaEConta(Guid contaFinanceiraId, Guid? formaDePagamentoId, Guid? sessaoDeCaixaId)
    {
        ConferirCorrecaoDeForma();
        ContaFinanceiraId = contaFinanceiraId;
        FormaDePagamentoId = formaDePagamentoId;
        SessaoDeCaixaId = sessaoDeCaixaId;
        const string Marca = "Forma trocada depois de lançada";
        if (Observacao is null) Observacao = Marca;
        else if (!Observacao.Contains(Marca, StringComparison.Ordinal) && Observacao.Length + Marca.Length + 2 <= 500) Observacao = $"{Observacao}. {Marca}";
    }

    /// <summary>Marca as três pernas da troca de forma com o caixa do dia fechado (o original, a anulação e o novo): o RDO e a NFS-e as reconhecem.</summary>
    public const string ObservacaoDoAjusteDeForma = "Ajuste de forma com o caixa do dia fechado";

    /// <summary>v118: a correção da divisão que anula e refaz um lançamento com o dia ainda aberto.</summary>
    public const string ObservacaoDaCorrecaoDaDivisao = "Ajuste de forma pela correção da divisão";

    /// <summary>O começo comum das duas marcas: é por ele que o RDO, a DMED e a NFS-e reconhecem o lançamento anulado e refeito.</summary>
    public const string PrefixoDoAjusteDeForma = "Ajuste de forma";

    public void MarcarComoAjusteDeForma(string marca = ObservacaoDoAjusteDeForma)
    {
        // A marca vai na frente (quem lê usa o começo); a observação que havia continua.
        if (Observacao is { } antes && antes.StartsWith(PrefixoDoAjusteDeForma, StringComparison.Ordinal)) return;
        var texto = Observacao is null ? marca : $"{marca}. {Observacao}";
        Observacao = texto.Length > 500 ? texto[..500] : texto;
    }

    /// <summary>v114: a saída ligada ao atendimento passa a ser desta parcela (não conta como despesa).</summary>
    internal void LigarAParcela(Titulo titulo, Parcela parcela, decimal principal)
    {
        TituloId = titulo.Id;
        ParcelaId = parcela.Id;
        ContraparteId = titulo.ContraparteId;
        ValorPrincipal = principal;
    }

    /// <summary>A conferência da correção de forma, sem mudar nada: recusa o devolvido e o conciliado com o extrato.</summary>
    public void ConferirCorrecaoDeForma()
    {
        if (!Vivo) throw new RegraVioladaException("Este lançamento foi devolvido: a forma não pode mais ser trocada.", "forma");
        if (Conciliado) throw new RegraVioladaException("Este recebimento já foi conciliado com o extrato: desfaça a conciliação antes de trocar a forma.", "forma");
    }

    internal static Movimento DeBaixa(Titulo titulo, Parcela parcela, DadosDaBaixa dados, decimal valor, Autor autor, DateTimeOffset agora)
    {
        var m = Novo(dados.ContaFinanceiraId, dados.Data, valor, titulo.Natureza == NaturezaDoTitulo.Receber ? TipoDeMovimento.Recebimento : TipoDeMovimento.Pagamento,
            titulo.Parcelas.Count > 1 ? $"{titulo.Descricao} · parcela {parcela.Numero} de {titulo.Parcelas.Count}" : titulo.Descricao, autor, agora);
        m.TituloId = titulo.Id;
        m.ParcelaId = parcela.Id;
        m.ContraparteId = titulo.ContraparteId;
        m.ValorPrincipal = dados.Principal;
        m.Juros = dados.Juros;
        m.Multa = dados.Multa;
        m.Desconto = dados.Desconto;
        m.FormaDePagamentoId = dados.FormaDePagamentoId;
        m.SessaoDeCaixaId = dados.SessaoDeCaixaId;
        m.ChaveDeIdempotencia = dados.ChaveDeIdempotencia;
        m.Observacao = string.IsNullOrWhiteSpace(dados.Observacao) ? null : dados.Observacao.Trim();
        return m;
    }

    /// <summary>O texto que marca a devolução de parte de um recebimento (v106): a leitura do dia a reconhece por ele.</summary>
    public const string ObservacaoDaDevolucaoParcial = "Devolução parcial do recebimento";

    /// <summary>
    /// v106: a devolução de PARTE de uma baixa (o estorno parcial do comprovante). Sai da conta da forma escolhida (pode não ser a
    /// da baixa: PIX recebido, devolução em dinheiro), com o sinal de estorno, ligada ao título e à parcela, sem marcar o original.
    /// </summary>
    internal static Movimento DevolucaoDeParte(Titulo titulo, Parcela parcela, Guid contaId, DateOnly data, decimal valor, Guid? formaDePagamentoId,
        Guid? sessaoDeCaixaId, string motivo, Autor autor, DateTimeOffset agora)
    {
        var m = Novo(contaId, data, -valor, TipoDeMovimento.Estorno, "Devolução parcial: " + titulo.Descricao, autor, agora);
        m.TituloId = titulo.Id;
        m.ParcelaId = parcela.Id;
        m.ContraparteId = titulo.ContraparteId;
        m.ValorPrincipal = -valor;
        m.FormaDePagamentoId = formaDePagamentoId;
        m.SessaoDeCaixaId = sessaoDeCaixaId;
        m.MotivoDoEstorno = motivo.Trim();
        m.Observacao = ObservacaoDaDevolucaoParcial;
        return m;
    }

    /// <summary>v118 (A9): a observação do lançamento que desfaz uma devolução de parte.</summary>
    public const string ObservacaoDaDevolucaoDesfeita = "Devolução desfeita";

    /// <summary>
    /// v118 (A9): a devolução de parte feita errada se desfaz com o lançamento contrário (mesma conta, forma e parcela), ligado a
    /// ela. <see cref="Estornar"/> continua recusando estorno de estorno: só a devolução de parte tem volta, e uma vez.
    /// </summary>
    public Movimento DesfazerDevolucaoDeParte(string? motivo, DateOnly data, Guid? sessaoDeCaixaId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(motivo)) throw new RegraVioladaException("Diga por que desfazer a devolução: o motivo fica na trilha.", "motivo");
        if (EstornoDeId is not null || Observacao?.Contains(ObservacaoDaDevolucaoParcial, StringComparison.Ordinal) != true)
        {
            throw new RegraVioladaException("Este lançamento não é uma devolução de parte.", "motivo");
        }

        if (EstornadoPorId is not null) throw new RegraVioladaException("Esta devolução já foi desfeita.", "motivo");
        if (Conciliado) throw new RegraVioladaException("Esta devolução já foi conferida com o extrato: desfaça a conferência antes.", "motivo");

        var volta = Novo(ContaFinanceiraId, data, -Valor, TipoDeMovimento.Estorno, "Devolução desfeita: " + Descricao.Replace("Devolução parcial: ", string.Empty, StringComparison.Ordinal), autor, agora);
        volta.TituloId = TituloId;
        volta.ParcelaId = ParcelaId;
        volta.ContraparteId = ContraparteId;
        volta.ValorPrincipal = -ValorPrincipal;
        volta.FormaDePagamentoId = FormaDePagamentoId;
        volta.SessaoDeCaixaId = sessaoDeCaixaId;
        volta.EstornoDeId = Id;
        volta.MotivoDoEstorno = motivo.Trim();
        volta.Observacao = ObservacaoDaDevolucaoDesfeita;
        EstornadoPorId = volta.Id;
        return volta;
    }

    /// <summary>Tarifa de banco: sai da conta, com a categoria de tarifa (entra no resultado pela data).</summary>
    public static Movimento DeTarifa(Guid contaId, DateOnly data, decimal valor, string descricao, Guid categoriaId, Autor autor, DateTimeOffset agora, Guid? chave)
    {
        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor da tarifa (maior que zero, duas casas).", "valor");
        }

        var m = Novo(contaId, data, -valor, TipoDeMovimento.Tarifa, string.IsNullOrWhiteSpace(descricao) ? "Tarifa bancária" : descricao, autor, agora);
        m.CategoriaId = categoriaId;
        m.ChaveDeIdempotencia = chave;
        return m;
    }

    /// <summary>Tamanho máximo do motivo da saída do balcão.</summary>
    public const int MotivoDaSaidaMaximo = 200;

    /// <summary>
    /// A saída do balcão (caixa simples, 26/11/2026): sai da conta da forma (gaveta, PIX ou cartões), com o motivo como descrição, a
    /// categoria de despesa (entra no resultado pela data) e quem lançou. No dinheiro, na sessão interna do dia.
    /// </summary>
    public static Movimento DeSaidaDoBalcao(Guid contaId, DateOnly data, decimal valor, string motivo, Guid categoriaId, Guid? formaDePagamentoId, Guid? sessaoId,
        Autor autor, DateTimeOffset agora, Guid? chave)
    {
        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor da saída (maior que zero, duas casas).", "valor");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo da saída (ex.: troco, compra de material, devolução): ele fica na lista e na trilha.", "motivo");
        }

        if (motivo.Trim().Length > MotivoDaSaidaMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoDaSaidaMaximo} letras: resuma.", "motivo");
        }

        var m = Novo(contaId, data, -valor, TipoDeMovimento.SaidaDoBalcao, motivo.Trim(), autor, agora);
        m.CategoriaId = categoriaId;
        m.FormaDePagamentoId = formaDePagamentoId;
        m.SessaoDeCaixaId = sessaoId;
        m.ChaveDeIdempotencia = chave;
        return m;
    }

    /// <summary>Diferença de caixa (sobra positiva, falta negativa), registrada na sessão do operador.</summary>
    public static Movimento DeDiferencaDeCaixa(Guid contaId, DateOnly data, decimal diferenca, Guid categoriaId, Guid sessaoId, string justificativa, Autor autor, DateTimeOffset agora)
    {
        var m = Novo(contaId, data, diferenca, TipoDeMovimento.DiferencaDeCaixa,
            (diferenca > 0 ? "Sobra de caixa: " : "Falta de caixa: ") + justificativa, autor, agora);
        m.CategoriaId = categoriaId;
        m.SessaoDeCaixaId = sessaoId;
        return m;
    }

    /// <summary>As duas pernas de uma transferência (sai da origem, entra no destino), com o mesmo identificador.</summary>
    public static (Movimento Saida, Movimento Entrada) Transferencia(
        Guid origemId, Guid destinoId, DateOnly data, decimal valor, string? descricao, EspecieDeTransferencia especie,
        Guid? sessaoNaOrigem, Guid? sessaoNoDestino, Autor autor, DateTimeOffset agora, Guid? chave)
    {
        if (origemId == destinoId)
        {
            throw new RegraVioladaException("A conta de origem e a de destino são a mesma: escolha outra.", "destino");
        }

        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor da transferência (maior que zero, duas casas).", "valor");
        }

        var texto = string.IsNullOrWhiteSpace(descricao)
            ? especie switch { EspecieDeTransferencia.Sangria => "Sangria do caixa", EspecieDeTransferencia.Suprimento => "Suprimento do caixa", _ => "Transferência entre contas" }
            : descricao.Trim();
        var id = Guid.NewGuid();
        var saida = Novo(origemId, data, -valor, TipoDeMovimento.Transferencia, texto, autor, agora);
        var entrada = Novo(destinoId, data, valor, TipoDeMovimento.Transferencia, texto, autor, agora);
        foreach (var m in new[] { saida, entrada })
        {
            m.TransferenciaId = id;
            m.EspecieDaTransferencia = especie;
        }

        saida.SessaoDeCaixaId = sessaoNaOrigem;
        entrada.SessaoDeCaixaId = sessaoNoDestino;
        saida.ChaveDeIdempotencia = chave;
        return (saida, entrada);
    }

    /// <summary>
    /// O estorno: movimento inverso (mesma conta, valores com sinal trocado), ligado ao original,
    /// com motivo e data própria (que precisa estar num mês aberto; o original pode estar num fechado).
    /// </summary>
    public Movimento Estornar(string motivo, DateOnly data, Guid? sessaoDeCaixaId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo da devolução: ele fica na trilha.", "motivo");
        }

        if (EstornoDeId is not null || Tipo == TipoDeMovimento.Estorno)
        {
            throw new RegraVioladaException("Este movimento já é uma devolução: não se devolve uma devolução. Lance de novo o pagamento, se for o caso.", "movimento");
        }

        if (EstornadoPorId is not null)
        {
            throw new RegraVioladaException("Este movimento já foi devolvido.", "movimento");
        }

        if (Conciliado)
        {
            throw new RegraVioladaException("Este movimento já foi conferido com o extrato: desfaça a conferência antes de devolver.", "movimento");
        }

        if (data < Data)
        {
            throw new RegraVioladaException("A devolução não pode ter data anterior à do movimento original.", "data");
        }

        var e = Novo(ContaFinanceiraId, data, -Valor, TipoDeMovimento.Estorno, "Estorno: " + Descricao, autor, agora);
        e.TituloId = TituloId;
        e.ParcelaId = ParcelaId;
        e.ContraparteId = ContraparteId;
        e.ValorPrincipal = -ValorPrincipal;
        e.Juros = -Juros;
        e.Multa = -Multa;
        e.Desconto = -Desconto;
        e.CategoriaId = CategoriaId;
        e.FormaDePagamentoId = FormaDePagamentoId;
        e.TransferenciaId = TransferenciaId;
        e.EspecieDaTransferencia = EspecieDaTransferencia;
        e.SessaoDeCaixaId = sessaoDeCaixaId;
        e.EstornoDeId = Id;
        e.MotivoDoEstorno = motivo.Trim();
        EstornadoPorId = e.Id;
        MotivoDoEstorno = motivo.Trim();
        return e;
    }

    public void Conciliar(Guid linhaDoExtratoId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Vivo)
        {
            throw new RegraVioladaException("Movimento devolvido não entra na conferência do extrato.", "movimento");
        }

        if (Conciliado && LinhaDoExtratoId != linhaDoExtratoId)
        {
            throw new RegraVioladaException("Este lançamento já foi conferido com outra linha do extrato.", "movimento");
        }

        LinhaDoExtratoId = linhaDoExtratoId;
        ConciliadoEm = agora;
        ConciliadoPorNome = autor.Nome;
    }

    public void DesfazerConciliacao()
    {
        LinhaDoExtratoId = null;
        ConciliadoEm = null;
        ConciliadoPorNome = null;
    }

    private static Movimento Novo(Guid contaId, DateOnly data, decimal valor, TipoDeMovimento tipo, string descricao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (contaId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha a conta.", "conta");
        }

        return new Movimento
        {
            Id = Guid.NewGuid(),
            ContaFinanceiraId = contaId,
            Data = data,
            Valor = valor,
            Tipo = tipo,
            Descricao = descricao.Length > 300 ? descricao[..300] : descricao,
            RegistradoEm = agora,
            RegistradoPorId = autor.Id,
            RegistradoPorNome = autor.Nome,
        };
    }
}
