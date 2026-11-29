using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Financeiro;

/// <summary>De onde vem um movimento de estoque. O saldo é a soma dos movimentos (calculado, nunca gravado).</summary>
public enum TipoDeMovimentoDeEstoque
{
    /// <summary>Entrada por nota fiscal do fornecedor (aumenta o saldo e recalcula o custo médio).</summary>
    Entrada = 1,

    /// <summary>Saída do insumo usado num atendimento (baixa pelo kit do procedimento).</summary>
    Consumo = 2,

    /// <summary>Acerto do inventário: a contagem diferente do saldo, com motivo.</summary>
    Ajuste = 3,

    /// <summary>O contrário de um movimento lançado errado, com motivo. O original fica.</summary>
    Estorno = 4,

    /// <summary>Perda: vencido, quebrado, contaminado, com motivo.</summary>
    Perda = 5
}

/// <summary>
/// Um insumo da clínica (luva, seringa, gaze, medicamento de sala): unidade, estoque mínimo e o custo médio ponderado das
/// entradas. O saldo não mora aqui: é a soma dos <see cref="MovimentoDeEstoque"/>.
/// </summary>
public sealed class ItemDeEstoque
{
    public const int NomeMaximo = 120;
    public const int UnidadeMaxima = 20;

    private ItemDeEstoque()
    {
        Nome = string.Empty;
        Unidade = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Como se conta: unidade, caixa, ml, par.</summary>
    public string Unidade { get; private set; }

    /// <summary>Abaixo disso, o item vira aviso de reposição.</summary>
    public decimal EstoqueMinimo { get; private set; }

    /// <summary>Custo médio ponderado por unidade, recalculado a cada entrada (duas casas).</summary>
    public decimal CustoMedio { get; private set; }

    public bool Ativo { get; private set; } = true;

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public static ItemDeEstoque Criar(string nome, string unidade, decimal estoqueMinimo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var n = nome?.Trim() ?? string.Empty;
        if (n.Length == 0 || n.Length > NomeMaximo) throw new RegraVioladaException($"Dê um nome ao item (até {NomeMaximo} letras).", "nome");
        var u = unidade?.Trim() ?? string.Empty;
        if (u.Length == 0 || u.Length > UnidadeMaxima) throw new RegraVioladaException("Informe a unidade (unidade, caixa, ml, par…).", "unidade");
        if (estoqueMinimo < 0) throw new RegraVioladaException("O estoque mínimo não pode ser negativo.", "minimo");
        return new ItemDeEstoque { Id = Guid.NewGuid(), Nome = n, Unidade = u, EstoqueMinimo = estoqueMinimo, CriadoEm = agora, CriadoPorNome = autor.Nome };
    }

    public void DefinirMinimo(decimal minimo)
    {
        if (minimo < 0) throw new RegraVioladaException("O estoque mínimo não pode ser negativo.", "minimo");
        EstoqueMinimo = minimo;
    }

    public void Desativar() => Ativo = false;

    /// <summary>
    /// Custo médio ponderado depois de uma entrada: (saldo × custo atual + quantidade × custo da nota) ÷ (saldo + quantidade).
    /// Com saldo zero ou negativo, o custo passa a ser o da nota. Arredonda em duas casas, metade para cima.
    /// </summary>
    public void RecalcularCusto(decimal saldoAntes, decimal quantidade, decimal custoUnitario)
    {
        if (quantidade <= 0) return;
        CustoMedio = saldoAntes <= 0
            ? custoUnitario
            : Math.Round(((saldoAntes * CustoMedio) + (quantidade * custoUnitario)) / (saldoAntes + quantidade), 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>
/// Um movimento do estoque: entrada (com lote e validade), consumo no atendimento, ajuste do inventário, perda ou estorno.
/// A quantidade tem sinal (entrada positiva, saída negativa). Não se apaga: o erro se corrige com estorno, com motivo.
/// </summary>
public sealed class MovimentoDeEstoque
{
    public const int MotivoMaximo = 300;

    private MovimentoDeEstoque()
    {
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ItemId { get; private set; }

    public TipoDeMovimentoDeEstoque Tipo { get; private set; }

    /// <summary>Com sinal: entrada positiva, saída negativa.</summary>
    public decimal Quantidade { get; private set; }

    /// <summary>Na entrada, o custo por unidade da nota; nas saídas, o custo médio do momento (para o custo do atendimento).</summary>
    public decimal CustoUnitario { get; private set; }

    public string? Lote { get; private set; }

    public DateOnly? Validade { get; private set; }

    /// <summary>Número da nota fiscal (entrada).</summary>
    public string? Documento { get; private set; }

    public Guid? FornecedorId { get; private set; }

    /// <summary>O atendimento que consumiu (consumo): um atendimento baixa o kit uma vez só.</summary>
    public Guid? AgendamentoId { get; private set; }

    /// <summary>O movimento que este estorna.</summary>
    public Guid? EstornaId { get; private set; }

    public string? Motivo { get; private set; }

    public DateOnly Data { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public static MovimentoDeEstoque Entrar(ItemDeEstoque item, decimal quantidade, decimal custoUnitario, string? lote, DateOnly? validade, string? documento, Guid? fornecedorId,
        DateOnly data, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(autor);
        if (quantidade <= 0) throw new RegraVioladaException("A quantidade da entrada tem de ser maior que zero.", "quantidade");
        if (custoUnitario < 0 || !Dinheiro.TemDuasCasas(custoUnitario)) throw new RegraVioladaException("Informe o custo por unidade (duas casas).", "custo");
        if (validade is { } v && v < data) throw new RegraVioladaException($"Este lote venceu em {v:dd/MM/yyyy}: não dá entrada em item vencido.", "validade");
        return Novo(item.Id, TipoDeMovimentoDeEstoque.Entrada, quantidade, custoUnitario, lote, validade, documento, fornecedorId, null, null, null, data, autor, agora);
    }

    public static MovimentoDeEstoque Consumir(ItemDeEstoque item, decimal quantidade, string? lote, DateOnly? validade, Guid agendamentoId, DateOnly data, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(autor);
        if (quantidade <= 0) throw new RegraVioladaException("A quantidade consumida tem de ser maior que zero.", "quantidade");
        return Novo(item.Id, TipoDeMovimentoDeEstoque.Consumo, -quantidade, item.CustoMedio, lote, validade, null, null, agendamentoId, null, null, data, autor, agora);
    }

    /// <summary>Inventário: a diferença entre o contado e o saldo vira ajuste (para mais ou para menos), com motivo.</summary>
    public static MovimentoDeEstoque Ajustar(ItemDeEstoque item, decimal diferenca, string? motivo, DateOnly data, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(autor);
        if (diferenca == 0) throw new RegraVioladaException("O contado é igual ao saldo: não há o que ajustar.", "contado");
        return Novo(item.Id, TipoDeMovimentoDeEstoque.Ajuste, diferenca, item.CustoMedio, null, null, null, null, null, null, MotivoValido(motivo), data, autor, agora);
    }

    public static MovimentoDeEstoque Perder(ItemDeEstoque item, decimal quantidade, string? lote, DateOnly? validade, string? motivo, DateOnly data, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(autor);
        if (quantidade <= 0) throw new RegraVioladaException("A quantidade perdida tem de ser maior que zero.", "quantidade");
        return Novo(item.Id, TipoDeMovimentoDeEstoque.Perda, -quantidade, item.CustoMedio, lote, validade, null, null, null, null, MotivoValido(motivo), data, autor, agora);
    }

    /// <summary>O contrário deste movimento, com motivo. Estorno não se estorna.</summary>
    public MovimentoDeEstoque Estornar(string? motivo, DateOnly data, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Tipo == TipoDeMovimentoDeEstoque.Estorno) throw new RegraVioladaException("Movimento desfeito não se desfaz de novo: lance o movimento certo.", "movimento");
        return Novo(ItemId, TipoDeMovimentoDeEstoque.Estorno, -Quantidade, CustoUnitario, Lote, Validade, Documento, FornecedorId, AgendamentoId, Id, MotivoValido(motivo), data, autor, agora);
    }

    private static string MotivoValido(string? motivo)
    {
        var m = motivo?.Trim() ?? string.Empty;
        if (m.Length < 3 || m.Length > MotivoMaximo) throw new RegraVioladaException($"Escreva o motivo (de 3 a {MotivoMaximo} letras).", "motivo");
        return m;
    }

    private static MovimentoDeEstoque Novo(Guid itemId, TipoDeMovimentoDeEstoque tipo, decimal quantidade, decimal custo, string? lote, DateOnly? validade, string? documento, Guid? fornecedorId,
        Guid? agendamentoId, Guid? estornaId, string? motivo, DateOnly data, Autor autor, DateTimeOffset agora) => new()
    {
        Id = Guid.NewGuid(), ItemId = itemId, Tipo = tipo, Quantidade = quantidade, CustoUnitario = custo, Lote = string.IsNullOrWhiteSpace(lote) ? null : lote.Trim(),
        Validade = validade, Documento = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim(), FornecedorId = fornecedorId, AgendamentoId = agendamentoId,
        EstornaId = estornaId, Motivo = motivo, Data = data, RegistradoEm = agora, RegistradoPorNome = autor.Nome,
    };
}

/// <summary>
/// O kit de um procedimento: quanto de cada insumo um atendimento daquele tipo (e, se informado, daquele código) gasta.
/// Ao finalizar o atendimento, o kit sai do estoque sozinho (lote que vence primeiro).
/// </summary>
public sealed class ItemDoKit
{
    private ItemDoKit()
    {
    }

    public Guid Id { get; private set; }

    public TipoDeAgendamento Tipo { get; private set; }

    public string? CodigoDoProcedimento { get; private set; }

    public Guid ItemId { get; private set; }

    public decimal Quantidade { get; private set; }

    public bool Ativo { get; private set; } = true;

    public static ItemDoKit Criar(TipoDeAgendamento tipo, string? codigo, Guid itemId, decimal quantidade)
    {
        if (quantidade <= 0) throw new RegraVioladaException("A quantidade do kit tem de ser maior que zero.", "quantidade");
        return new ItemDoKit { Id = Guid.NewGuid(), Tipo = tipo, CodigoDoProcedimento = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim(), ItemId = itemId, Quantidade = quantidade };
    }

    public void Desativar() => Ativo = false;

    /// <summary>O kit vale para o atendimento: mesmo tipo e, se o kit tem código, o mesmo código. O kit com código vence o sem código.</summary>
    public bool Cobre(TipoDeAgendamento tipo, string? codigo) =>
        Ativo && Tipo == tipo && (CodigoDoProcedimento is null || string.Equals(CodigoDoProcedimento, codigo?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>O saldo de um lote (calculado): a soma dos movimentos daquele item, lote e validade.</summary>
public sealed record SaldoDoLote(string? Lote, DateOnly? Validade, decimal Quantidade);

/// <summary>As regras de saldo e de lote, puras (sem banco).</summary>
public static class RegrasDoEstoque
{
    /// <summary>Saldo por lote, só os que têm quantidade; os que vencem primeiro na frente (lote sem validade por último).</summary>
    public static IReadOnlyList<SaldoDoLote> Lotes(IEnumerable<MovimentoDeEstoque> movimentos) =>
        movimentos.GroupBy(m => (m.Lote, m.Validade))
            .Select(g => new SaldoDoLote(g.Key.Lote, g.Key.Validade, g.Sum(m => m.Quantidade)))
            .Where(l => l.Quantidade > 0)
            .OrderBy(l => l.Validade ?? DateOnly.MaxValue).ThenBy(l => l.Lote, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// De quais lotes sai uma quantidade (o que vence primeiro sai primeiro, sem os vencidos). O que faltar sai sem lote: o
    /// atendimento não trava por estoque, e o saldo negativo vira aviso.
    /// </summary>
    public static IReadOnlyList<(string? Lote, DateOnly? Validade, decimal Quantidade)> Retirar(IReadOnlyList<SaldoDoLote> lotes, decimal quantidade, DateOnly hoje)
    {
        var saida = new List<(string?, DateOnly?, decimal)>();
        var falta = quantidade;
        foreach (var l in lotes.Where(l => l.Validade is null || l.Validade >= hoje))
        {
            if (falta <= 0) break;
            var tira = Math.Min(falta, l.Quantidade);
            saida.Add((l.Lote, l.Validade, tira));
            falta -= tira;
        }

        if (falta > 0) saida.Add((null, null, falta));
        return saida;
    }
}
