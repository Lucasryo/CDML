using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Estoque;

public sealed record NovoItemDeEstoque(string Nome, string Unidade, decimal EstoqueMinimo);

/// <summary>Uma linha da nota fiscal de entrada.</summary>
public sealed record LinhaDaNota(Guid ItemId, decimal Quantidade, decimal CustoUnitario, string? Lote, DateOnly? Validade);

/// <summary>
/// A conta a pagar da nota: a quem (o fornecedor), em que categoria de despesa e quando vence. Uma parcela com o total da nota;
/// parcelar ou mudar depois é em Contas a pagar.
/// </summary>
public sealed record ContaDaNota(Guid FornecedorId, Guid CategoriaId, DateOnly Vencimento);

/// <summary>
/// A nota de entrada: número, fornecedor (opcional), data e as linhas (todas ou nenhuma). Com <paramref name="Conta"/>, a conta a
/// pagar nasce no MESMO salvamento: ou entram os itens e a conta, ou nada.
/// </summary>
public sealed record NotaDeEntrada(string? Numero, Guid? FornecedorId, DateOnly Data, IReadOnlyList<LinhaDaNota> Linhas, ContaDaNota? Conta = null);

/// <summary>Uma opção de cadastro para a nota (fornecedor ou categoria de despesa).</summary>
public sealed record OpcaoDaNota(Guid Id, string Nome, string? Apoio);

/// <summary>O que a nota oferece para a conta a pagar: fornecedores ativos e categorias de despesa que aceitam lançamento.</summary>
public sealed record OpcoesDaNota(IReadOnlyList<OpcaoDaNota> Fornecedores, IReadOnlyList<OpcaoDaNota> Categorias);

/// <summary>Por que um item pede atenção.</summary>
public enum AvisoDoEstoque
{
    AbaixoDoMinimo = 1,
    Negativo = 2,
    VenceEm30Dias = 3,
    Vencido = 4
}

/// <summary>Um item com o saldo calculado, o valor em estoque (saldo × custo médio), os lotes e os avisos.</summary>
public sealed record ItemNoEstoque(Guid Id, string Nome, string Unidade, decimal EstoqueMinimo, decimal Saldo, decimal CustoMedio, decimal ValorEmEstoque,
    IReadOnlyList<SaldoDoLote> Lotes, IReadOnlyList<AvisoDoEstoque> Avisos, bool Ativo);

public sealed record MovimentoNaTela(Guid Id, DateOnly Data, TipoDeMovimentoDeEstoque Tipo, decimal Quantidade, decimal CustoUnitario, string? Lote, DateOnly? Validade,
    string? Documento, string? Motivo, string RegistradoPor, bool Estornado);

/// <summary>O que um atendimento tirou do estoque ao finalizar.</summary>
public sealed record InsumoBaixado(Guid ItemId, string Item, decimal Quantidade, string Unidade);

public sealed record ItemDoKitNaTela(Guid Id, TipoDeAgendamento Tipo, string? CodigoDoProcedimento, Guid ItemId, string Item, decimal Quantidade, string Unidade);

public interface IServicoDeEstoque
{
    Task<IReadOnlyList<ItemNoEstoque>> ItensAsync(CancellationToken ct = default);

    Task<IReadOnlyList<MovimentoNaTela>> MovimentosAsync(Guid itemId, CancellationToken ct = default);

    Task<Resultado<Guid>> CadastrarAsync(NovoItemDeEstoque item, CancellationToken ct = default);

    Task<Resultado> DefinirMinimoAsync(Guid itemId, decimal minimo, CancellationToken ct = default);

    /// <summary>Dá entrada numa nota inteira (todas as linhas ou nenhuma), recalculando o custo médio de cada item.</summary>
    Task<Resultado<int>> EntrarNotaAsync(NotaDeEntrada nota, CancellationToken ct = default);

    /// <summary>Financeiro.Ver. Fornecedores e categorias de despesa para a conta a pagar da nota.</summary>
    Task<OpcoesDaNota> OpcoesDaNotaAsync(CancellationToken ct = default);

    /// <summary>
    /// Cadastro na hora do fornecedor da nota (v13: sem sair da tela). Nome e CPF/CNPJ (opcional). Se o documento já está
    /// cadastrado, devolve esse cadastro (não cria o segundo). Financeiro.EditarCadastros.
    /// </summary>
    Task<Resultado<Guid>> CadastrarFornecedorAsync(string? nome, string? documento, CancellationToken ct = default);

    /// <summary>Inventário: o contado de um item; a diferença para o saldo vira ajuste com motivo.</summary>
    Task<Resultado> AjustarPelaContagemAsync(Guid itemId, decimal contado, string? motivo, CancellationToken ct = default);

    Task<Resultado> RegistrarPerdaAsync(Guid itemId, decimal quantidade, string? lote, string? motivo, CancellationToken ct = default);

    Task<Resultado> EstornarAsync(Guid movimentoId, string? motivo, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDoKitNaTela>> KitsAsync(CancellationToken ct = default);

    Task<Resultado<Guid>> IncluirNoKitAsync(TipoDeAgendamento tipo, string? codigo, Guid itemId, decimal quantidade, CancellationToken ct = default);

    Task<Resultado> TirarDoKitAsync(Guid kitId, CancellationToken ct = default);
}

/// <summary>
/// A porta que o "finalizar como ato único" chama (Clínica CDML): baixa o kit do procedimento do atendimento, uma vez só, sem
/// salvar (quem finaliza salva). Sem kit para o procedimento: lista vazia. Falta de saldo não trava o atendimento: sai mesmo
/// assim e o item fica com aviso de saldo negativo.
/// </summary>
public interface ISaidaDeEstoque
{
    Task<IReadOnlyList<InsumoBaixado>> BaixarKitSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default);
}

/// <summary>Estoque e insumos. A regra de saldo, lote e custo mora no domínio (Estoque.cs); aqui: permissão, leitura, trilha.</summary>
public sealed class ServicoDeEstoque(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis? calendario = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeEstoque, ISaidaDeEstoque
{
    public const int DiasParaVencer = 30;

    public async Task<IReadOnlyList<ItemNoEstoque>> ItensAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var itens = await Dados.ListarAsync(Dados.Ler<ItemDeEstoque>().OrderBy(i => i.Nome), ct).ConfigureAwait(false);
        var movimentos = (await Dados.ListarAsync(Dados.Ler<MovimentoDeEstoque>(), ct).ConfigureAwait(false)).ToLookup(m => m.ItemId);
        return itens.Select(i => Montar(i, movimentos[i.Id].ToList())).ToList();
    }

    private ItemNoEstoque Montar(ItemDeEstoque i, List<MovimentoDeEstoque> movimentos)
    {
        var saldo = movimentos.Sum(m => m.Quantidade);
        var lotes = RegrasDoEstoque.Lotes(movimentos);
        var avisos = new List<AvisoDoEstoque>();
        if (saldo < 0) avisos.Add(AvisoDoEstoque.Negativo);
        else if (i.Ativo && saldo < i.EstoqueMinimo) avisos.Add(AvisoDoEstoque.AbaixoDoMinimo);
        if (lotes.Any(l => l.Validade < Hoje)) avisos.Add(AvisoDoEstoque.Vencido);
        else if (lotes.Any(l => l.Validade <= Hoje.AddDays(DiasParaVencer))) avisos.Add(AvisoDoEstoque.VenceEm30Dias);
        return new ItemNoEstoque(i.Id, i.Nome, i.Unidade, i.EstoqueMinimo, saldo, i.CustoMedio, Math.Round(Math.Max(0, saldo) * i.CustoMedio, 2, MidpointRounding.AwayFromZero),
            lotes, avisos, i.Ativo);
    }

    public async Task<IReadOnlyList<MovimentoNaTela>> MovimentosAsync(Guid itemId, CancellationToken ct = default)
    {
        ExigirVer();
        var lista = await Dados.ListarAsync(Dados.Ler<MovimentoDeEstoque>().Where(m => m.ItemId == itemId).OrderByDescending(m => m.RegistradoEm), ct).ConfigureAwait(false);
        var estornados = lista.Where(m => m.EstornaId != null).Select(m => m.EstornaId!.Value).ToHashSet();
        return lista.Select(m => new MovimentoNaTela(m.Id, m.Data, m.Tipo, m.Quantidade, m.CustoUnitario, m.Lote, m.Validade, m.Documento, m.Motivo, m.RegistradoPorNome,
            estornados.Contains(m.Id))).ToList();
    }

    public Task<Resultado<Guid>> CadastrarAsync(NovoItemDeEstoque item, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(item);
            var nome = item.Nome?.Trim() ?? string.Empty;
            if (await Dados.ExisteAsync(Dados.Ler<ItemDeEstoque>().Where(i => i.Nome == nome), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Já existe um item com este nome.", "nome");
            }

            var novo = ItemDeEstoque.Criar(nome, item.Unidade, item.EstoqueMinimo, Autor, Agora);
            Dados.Adicionar(novo);
            Auditar("estoque.item.cadastrado", nameof(ItemDeEstoque), novo.Id, $"Item de estoque cadastrado: {novo.Nome} ({novo.Unidade}), mínimo {novo.EstoqueMinimo:0.##}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> DefinirMinimoAsync(Guid itemId, decimal minimo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var item = await ItemAsync(itemId, ct).ConfigureAwait(false);
            item.DefinirMinimo(minimo);
            Auditar("estoque.item.minimo", nameof(ItemDeEstoque), item.Id, $"Estoque mínimo de {item.Nome}: {minimo:0.##}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<int>> EntrarNotaAsync(NotaDeEntrada nota, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(nota);
            if (nota.Linhas is null || nota.Linhas.Count == 0) throw new RegraVioladaException("Inclua ao menos um item da nota.", "linhas");
            if (nota.Data > Hoje) throw new RegraVioladaException("A data da entrada não pode ser depois de hoje.", "data");
            var ids = nota.Linhas.Select(l => l.ItemId).Distinct().ToList();
            var itens = (await Dados.ListarAsync(Dados.Consultar<ItemDeEstoque>().Where(i => ids.Contains(i.Id)), ct).ConfigureAwait(false)).ToDictionary(i => i.Id);
            var saldos = (await Dados.ListarAsync(Dados.Ler<MovimentoDeEstoque>().Where(m => ids.Contains(m.ItemId)).Select(m => new { m.ItemId, m.Quantidade }), ct).ConfigureAwait(false))
                .GroupBy(m => m.ItemId).ToDictionary(g => g.Key, g => g.Sum(m => m.Quantidade));
            foreach (var l in nota.Linhas)
            {
                if (!itens.TryGetValue(l.ItemId, out var item)) throw new NaoEncontradoException("Item de estoque não encontrado: recarregue a lista.", "item");
                var antes = saldos.GetValueOrDefault(item.Id);
                var m = MovimentoDeEstoque.Entrar(item, l.Quantidade, l.CustoUnitario, l.Lote, l.Validade, nota.Numero, nota.FornecedorId, nota.Data, Autor, Agora);
                item.RecalcularCusto(antes, l.Quantidade, l.CustoUnitario);
                saldos[item.Id] = antes + l.Quantidade;
                Dados.Adicionar(m);
            }

            var total = Math.Round(nota.Linhas.Sum(l => l.Quantidade * l.CustoUnitario), 2, MidpointRounding.AwayFromZero);
            Auditar("estoque.entrada", nameof(MovimentoDeEstoque), null,
                $"Entrada da nota {nota.Numero ?? "sem número"}: {Plural.Contagem(nota.Linhas.Count, "item", "itens")}, {Moeda(total)}");
            if (nota.Conta is { } conta) await LancarContaDaNotaAsync(nota, conta, total, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return nota.Linhas.Count;
        }, ct);

    /// <summary>A conta a pagar da nota, no mesmo salvamento da entrada. As conferências são as do lançamento manual.</summary>
    private async Task LancarContaDaNotaAsync(NotaDeEntrada nota, ContaDaNota conta, decimal total, CancellationToken ct)
    {
        if (total <= 0) throw new RegraVioladaException("Nota sem valor não gera conta a pagar: informe o custo dos itens ou desmarque a conta.", "custo");
        if (nota.FornecedorId is { } f && f != conta.FornecedorId) throw new RegraVioladaException("O fornecedor da conta é o da nota.", "fornecedor");
        if (conta.Vencimento < nota.Data) throw new RegraVioladaException("O vencimento não pode ser antes da data da nota.", "vencimento");
        try
        {
            await ValidacaoDeCadastros.ConferirAsync(Dados, NaturezaDoTitulo.Pagar, conta.FornecedorId, conta.CategoriaId, null, ct).ConfigureAwait(false);
        }
        catch (RegraVioladaException e) when (e.Campo == "contraparte")
        {
            throw new RegraVioladaException(e.Message, "fornecedor");
        }

        var competencia = new DateOnly(nota.Data.Year, nota.Data.Month, 1);
        await ConferirPeriodoAsync(competencia, "data", ct).ConfigureAwait(false);
        var util = calendario?.ProximoDiaUtil(conta.Vencimento) ?? conta.Vencimento;
        var numero = string.IsNullOrWhiteSpace(nota.Numero) ? null : nota.Numero.Trim();
        var titulo = Titulo.Criar(NaturezaDoTitulo.Pagar, conta.FornecedorId, numero is null ? "Nota de entrada do estoque" : $"Nota {numero} (estoque)", numero,
            conta.CategoriaId, competencia, [new ParcelaPlanejada(total, conta.Vencimento, util)], null, null, OrigemDoTitulo.Estoque, Autor, Agora);
        Dados.Adicionar(titulo);
        Auditar("titulo.lancado", nameof(Titulo), titulo.Id, $"Conta a pagar lançada pela nota de entrada: {titulo.Descricao}, {Moeda(total)} em 1 parcela");
    }

    public Task<Resultado<Guid>> CadastrarFornecedorAsync(string? nome, string? documento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.EditarCadastros, async () =>
        {
            if (string.IsNullOrWhiteSpace(nome)) throw new RegraVioladaException("Informe o nome ou a razão social do fornecedor.", "nome");
            string? numero = null;
            if (!string.IsNullOrWhiteSpace(documento))
            {
                if (!DocumentoFiscal.TentarLer(documento, out var doc, out var erro)) throw new RegraVioladaException(erro ?? "CPF ou CNPJ inválido.", "documento");
                numero = doc!.Numero;
                var existente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Documento == numero).Select(c => (Guid?)c.Id), ct).ConfigureAwait(false);
                if (existente is { } id) return id;   // o mesmo CPF/CNPJ: usa o cadastro que já existe
            }

            var c = Contraparte.Criar(TipoDeContraparte.Fornecedor, nome.Trim(), numero, Agora);
            Dados.Adicionar(c);
            Auditar("contraparte.criada", nameof(Contraparte), c.Id, $"Cadastro de {c.Nome} (fornecedor, na entrada de nota)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public async Task<OpcoesDaNota> OpcoesDaNotaAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var fornecedores = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => c.Ativa && c.Tipo == TipoDeContraparte.Fornecedor).OrderBy(c => c.Nome), ct).ConfigureAwait(false);
        var categorias = await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => c.Ativa && c.AceitaLancamento && c.Natureza == NaturezaDaCategoria.Despesa).OrderBy(c => c.Codigo), ct).ConfigureAwait(false);
        return new OpcoesDaNota(
            fornecedores.Select(c => new OpcaoDaNota(c.Id, c.Nome, c.DocumentoFormatado)).ToList(),
            categorias.Select(c => new OpcaoDaNota(c.Id, c.Nome, c.Codigo)).ToList());
    }

    public Task<Resultado> AjustarPelaContagemAsync(Guid itemId, decimal contado, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            if (contado < 0) throw new RegraVioladaException("O contado não pode ser negativo.", "contado");
            var item = await ItemAsync(itemId, ct).ConfigureAwait(false);
            var saldo = await Dados.SomarAsync(Dados.Ler<MovimentoDeEstoque>().Where(m => m.ItemId == itemId).Select(m => m.Quantidade), ct).ConfigureAwait(false);
            var m = MovimentoDeEstoque.Ajustar(item, contado - saldo, motivo, Hoje, Autor, Agora);
            Dados.Adicionar(m);
            Auditar("estoque.inventario", nameof(MovimentoDeEstoque), m.Id, $"Inventário de {item.Nome}: saldo {saldo:0.##}, contado {contado:0.##}", m.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarPerdaAsync(Guid itemId, decimal quantidade, string? lote, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var item = await ItemAsync(itemId, ct).ConfigureAwait(false);
            var validade = lote is null ? null : await Dados.PrimeiroAsync(Dados.Ler<MovimentoDeEstoque>().Where(m => m.ItemId == itemId && m.Lote == lote).Select(m => m.Validade), ct).ConfigureAwait(false);
            var m = MovimentoDeEstoque.Perder(item, quantidade, lote, validade, motivo, Hoje, Autor, Agora);
            Dados.Adicionar(m);
            Auditar("estoque.perda", nameof(MovimentoDeEstoque), m.Id, $"Perda de {quantidade:0.##} {item.Unidade} de {item.Nome}", m.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> EstornarAsync(Guid movimentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Estornar, async () =>
        {
            var m = await ObterAsync(Dados.Ler<MovimentoDeEstoque>().Where(x => x.Id == movimentoId), "Movimento não encontrado.", null, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<MovimentoDeEstoque>().Where(x => x.EstornaId == movimentoId), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este movimento já foi estornado.", "movimento");
            }

            var e = m.Estornar(motivo, Hoje, Autor, Agora);
            Dados.Adicionar(e);
            Auditar("estoque.estorno", nameof(MovimentoDeEstoque), e.Id, $"Estorno de um movimento de {m.Quantidade:0.##} ({m.Tipo})", e.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDoKitNaTela>> KitsAsync(CancellationToken ct = default)
    {
        ExigirVer();
        return await Dados.ListarAsync(
            from k in Dados.Ler<ItemDoKit>()
            join i in Dados.Ler<ItemDeEstoque>() on k.ItemId equals i.Id
            where k.Ativo
            orderby k.Tipo, k.CodigoDoProcedimento, i.Nome
            select new ItemDoKitNaTela(k.Id, k.Tipo, k.CodigoDoProcedimento, i.Id, i.Nome, k.Quantidade, i.Unidade), ct).ConfigureAwait(false);
    }

    public Task<Resultado<Guid>> IncluirNoKitAsync(TipoDeAgendamento tipo, string? codigo, Guid itemId, decimal quantidade, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var item = await ItemAsync(itemId, ct).ConfigureAwait(false);
            var k = ItemDoKit.Criar(tipo, codigo, item.Id, quantidade);
            Dados.Adicionar(k);
            Auditar("estoque.kit", nameof(ItemDoKit), k.Id, $"Kit de {Agendamento.Rotulo(tipo)}{(k.CodigoDoProcedimento is { } c ? $" {c}" : "")}: {quantidade:0.##} {item.Unidade} de {item.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return k.Id;
        }, ct);

    public Task<Resultado> TirarDoKitAsync(Guid kitId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var k = await ObterAsync(Dados.Consultar<ItemDoKit>().Where(x => x.Id == kitId), "Item do kit não encontrado.", null, ct).ConfigureAwait(false);
            k.Desativar();
            Auditar("estoque.kit.saiu", nameof(ItemDoKit), k.Id, "Item saiu do kit");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<InsumoBaixado>> BaixarKitSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        // Uma vez só por atendimento (o consumo vivo, sem estorno, já existe: devolve o que saiu).
        var ja = await Dados.ListarAsync(
            from m in Dados.Ler<MovimentoDeEstoque>()
            join i in Dados.Ler<ItemDeEstoque>() on m.ItemId equals i.Id
            where m.AgendamentoId == agendamentoId && m.Tipo == TipoDeMovimentoDeEstoque.Consumo && !Dados.Ler<MovimentoDeEstoque>().Any(e => e.EstornaId == m.Id)
            select new { i.Id, i.Nome, i.Unidade, m.Quantidade }, ct).ConfigureAwait(false);
        if (ja.Count > 0)
        {
            return ja.GroupBy(x => (x.Id, x.Nome, x.Unidade)).Select(g => new InsumoBaixado(g.Key.Id, g.Key.Nome, -g.Sum(x => x.Quantidade), g.Key.Unidade)).ToList();
        }

        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Atendimento não encontrado.");
        var kits = (await Dados.ListarAsync(Dados.Ler<ItemDoKit>().Where(k => k.Ativo && k.Tipo == a.Tipo), ct).ConfigureAwait(false))
            .Where(k => k.Cobre(a.Tipo, a.CodigoDoProcedimento)).ToList();
        // O kit com o código do procedimento vence o kit só do tipo, item a item.
        var porItem = kits.GroupBy(k => k.ItemId).Select(g => g.OrderByDescending(k => k.CodigoDoProcedimento is not null).First()).ToList();
        if (porItem.Count == 0) return [];

        var ids = porItem.Select(k => k.ItemId).ToList();
        var itens = (await Dados.ListarAsync(Dados.Ler<ItemDeEstoque>().Where(i => ids.Contains(i.Id)), ct).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var movimentos = (await Dados.ListarAsync(Dados.Ler<MovimentoDeEstoque>().Where(m => ids.Contains(m.ItemId)), ct).ConfigureAwait(false)).ToLookup(m => m.ItemId);
        // Nada pela metade: monta TODOS os movimentos antes de entregar o primeiro ao salvamento. Se um item falhar (regra ou item
        // sumido), a exceção sai daqui sem nada na fila, e quem chama (o Finalizar) fecha o atendimento sem kit nenhum.
        var baixados = new List<InsumoBaixado>();
        var novos = new List<MovimentoDeEstoque>();
        foreach (var k in porItem)
        {
            var item = itens.TryGetValue(k.ItemId, out var achado) ? achado : throw new NaoEncontradoException("Um item do kit não está mais no estoque.");
            foreach (var (lote, validade, qtd) in RegrasDoEstoque.Retirar(RegrasDoEstoque.Lotes(movimentos[item.Id]), k.Quantidade, Hoje))
            {
                novos.Add(MovimentoDeEstoque.Consumir(item, qtd, lote, validade, a.Id, a.Data, Autor, Agora));
            }

            baixados.Add(new InsumoBaixado(item.Id, item.Nome, k.Quantidade, item.Unidade));
        }

        foreach (var m in novos) Dados.Adicionar(m);

        Auditar("estoque.consumo", nameof(Agendamento), a.Id, $"Insumos do atendimento de {a.Data:dd/MM/yyyy}: {string.Join(", ", baixados.Select(b => $"{b.Quantidade:0.##} {b.Unidade} de {b.Item}"))}");
        return baixados;
    }

    private async Task<ItemDeEstoque> ItemAsync(Guid id, CancellationToken ct) =>
        await ObterAsync(Dados.Consultar<ItemDeEstoque>().Where(i => i.Id == id), "Item de estoque não encontrado: recarregue a lista.", "item", ct).ConfigureAwait(false);
}
