using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Contas;

// Rodada v84 (dono, 27/11/2026): "melhore e simplifique o contas a pagar/receber". Contratos em Shared/CDML/rodada-v84/CONTRATOS.md.

public enum AbaDasContas
{
    AVencer = 1,
    Vencidas = 2,

    /// <summary>"Recebidas" na tela de receber.</summary>
    Pagas = 3,
}

public sealed record TotalDaAba(AbaDasContas Aba, int Quantidade, decimal Soma);

/// <summary>Uma linha = uma parcela. O "1 clique" usa a forma e a conta sugeridas.</summary>
public sealed record ContaNaLista(
    Guid ParcelaId,
    Guid TituloId,
    NaturezaDoTitulo Natureza,
    string Quem,
    string Descricao,
    string? Documento,
    string Categoria,
    int Parcela,
    int Parcelas,
    DateOnly Vencimento,
    int DiasParaVencer,
    decimal Valor,
    decimal Saldo,
    DateOnly? PagaEm,
    Guid? MovimentoId,
    bool TemNota,
    Guid? FormaSugeridaId,
    string? FormaSugerida,
    Guid? ContaSugeridaId,
    string? ContaSugerida,
    bool PodeDesfazer);

public sealed record FiltroDasContas(
    NaturezaDoTitulo Natureza,
    AbaDasContas Aba = AbaDasContas.AVencer,
    string? Busca = null,
    DateOnly? De = null,
    DateOnly? Ate = null,
    Guid? CategoriaId = null,
    int Pagina = 1,
    int TamanhoDaPagina = 50);

public sealed record ListaDasContas(IReadOnlyList<TotalDaAba> Abas, IReadOnlyList<ContaNaLista> Linhas, int TotalDeLinhas);

/// <summary>O formulário enxuto. Os detalhes (descrição, documento, competência) são opcionais.</summary>
public sealed record ContaNova(
    NaturezaDoTitulo Natureza,
    Guid QuemId,
    decimal Valor,
    DateOnly Vencimento,
    Guid? CategoriaId = null,
    int Parcelas = 1,
    string? Descricao = null,
    string? Documento = null,
    DateOnly? Competencia = null,
    Guid? ChaveDeIdempotencia = null);

public sealed record SugestaoDaConta(Guid? CategoriaId, string? Categoria, Guid? FormaId, string? Forma, Guid? ContaId, string? Conta);

public interface IServicoDasContasSimples
{
    /// <summary>Financeiro.Ver.</summary>
    Task<ListaDasContas> ListarAsync(FiltroDasContas filtro, CancellationToken ct = default);

    /// <summary>A categoria do último lançamento de quem (senão a padrão), a forma e a conta do último pagamento.</summary>
    Task<SugestaoDaConta> SugerirAsync(NaturezaDoTitulo natureza, Guid? quemId, CancellationToken ct = default);

    /// <summary>Financeiro.Lancar. Campos de erro: "quem", "valor", "vencimento", "categoria", "parcelas". Devolve o Id do título.</summary>
    Task<Resultado<Guid>> CriarAsync(ContaNova conta, CancellationToken ct = default);

    /// <summary>
    /// Financeiro.Pagar (a pagar) ou Financeiro.Receber (a receber). Baixa o SALDO da parcela hoje, com a forma e a conta sugeridas (ou as
    /// informadas). A chave impede o duplo clique. Devolve o Id do movimento (para o Desfazer).
    /// </summary>
    Task<Resultado<Guid>> PagarAsync(Guid parcelaId, Guid chave, Guid? contaId = null, Guid? formaId = null, CancellationToken ct = default);

    /// <summary>
    /// Desfaz o pagamento de 1 clique com um estorno ("Desfeito logo após o pagamento"). Só quem pagou, até
    /// <see cref="ServicoDasContasSimples.MinutosParaDesfazer"/> minutos depois; depois disso, o "Estornar" do detalhe (Financeiro.Estornar).
    /// </summary>
    Task<Resultado> DesfazerAsync(Guid movimentoId, CancellationToken ct = default);
}

/// <summary>
/// As contas a pagar e a receber simples (rodada v84). Só lê e chama as portas que já existem: o lançamento é o de
/// <see cref="IServicoDeTitulos"/> e a baixa a de <see cref="IServicoDeMovimentos"/> (mesmas regras: aprovação, mês fechado, caixa,
/// idempotência). O que é novo aqui: as abas, a sugestão de forma e conta e o desfazer do 1 clique.
/// </summary>
public sealed class ServicoDasContasSimples(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeTitulos titulos, IServicoDeMovimentos movimentos)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDasContasSimples
{
    public const int MinutosParaDesfazer = 15;
    public const string MotivoDoDesfazer = "Desfeito logo após o pagamento (1 clique).";

    private sealed record Linha(Guid ParcelaId, Guid TituloId, Guid ContraparteId, Guid CategoriaId, string Descricao, string? Documento, int Numero, int Parcelas,
        DateOnly Vencimento, decimal Valor, decimal ValorBaixado, DateOnly? UltimaBaixaEm);

    public async Task<ListaDasContas> ListarAsync(FiltroDasContas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirVer();
        var natureza = filtro.Natureza;
        // As parcelas pelo próprio título (no banco e na prévia em memória, onde a parcela não é um conjunto à parte). Os filtros vão no
        // título, ANTES da projeção: o EF não traduz um filtro sobre o record Linha (construtor), e a lista caía com "Falha ao carregar
        // as contas" ao escolher uma categoria (v107, defeito da produção de 03/12/2026; prova em ContasFiltradasNoBancoTests).
        var titulos = Dados.Ler<Titulo>().Where(t => t.Natureza == natureza && t.CanceladoEm == null);
        if (filtro.CategoriaId is { } categoria) titulos = titulos.Where(t => t.CategoriaId == categoria);
        var q = from t in titulos
                from p in t.Parcelas
                select new Linha(p.Id, t.Id, t.ContraparteId, t.CategoriaId, t.Descricao, t.Documento, p.Numero, t.Parcelas.Count, p.Vencimento, p.Valor, p.ValorBaixado, p.UltimaBaixaEm);
        var todas = await Dados.ListarAsync(q, ct).ConfigureAwait(false);

        var contrapartes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Select(c => new { c.Id, c.Nome, c.Documento }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var categorias = (await Dados.ListarAsync(Dados.Ler<Categoria>().Select(c => new { c.Id, c.Codigo, c.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => $"{c.Codigo} {c.Nome}");
        var hoje = Hoje;

        // Busca única: quem, descrição, documento (o número da nota fica no documento) ou o CNPJ/CPF.
        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var termo = filtro.Busca.Trim();
            var digitos = DocumentoFiscal.Limpar(termo);
            todas = todas.Where(l => Contem(contrapartes.GetValueOrDefault(l.ContraparteId)?.Nome, termo) || Contem(l.Descricao, termo) || Contem(l.Documento, termo)
                || (digitos.Length >= 4 && (contrapartes.GetValueOrDefault(l.ContraparteId)?.Documento?.Contains(digitos, StringComparison.Ordinal) ?? false))).ToList();
        }

        AbaDasContas AbaDe(Linha l) => l.ValorBaixado >= l.Valor ? AbaDasContas.Pagas : l.Vencimento < hoje ? AbaDasContas.Vencidas : AbaDasContas.AVencer;
        bool NoPeriodo(Linha l)
        {
            var data = AbaDe(l) == AbaDasContas.Pagas ? l.UltimaBaixaEm ?? l.Vencimento : l.Vencimento;
            return (filtro.De is null || data >= filtro.De) && (filtro.Ate is null || data <= filtro.Ate);
        }

        todas = todas.Where(NoPeriodo).ToList();
        var abas = new[] { AbaDasContas.AVencer, AbaDasContas.Vencidas, AbaDasContas.Pagas }
            .Select(a => (Aba: a, Linhas: todas.Where(l => AbaDe(l) == a).ToList()))
            .Select(x => new TotalDaAba(x.Aba, x.Linhas.Count, x.Aba == AbaDasContas.Pagas ? x.Linhas.Sum(l => l.Valor) : x.Linhas.Sum(l => l.Valor - l.ValorBaixado)))
            .ToList();

        var daAba = todas.Where(l => AbaDe(l) == filtro.Aba);
        daAba = filtro.Aba == AbaDasContas.Pagas
            ? daAba.OrderByDescending(l => l.UltimaBaixaEm).ThenBy(l => contrapartes.GetValueOrDefault(l.ContraparteId)?.Nome, StringComparer.Ordinal)
            : daAba.OrderBy(l => l.Vencimento).ThenBy(l => contrapartes.GetValueOrDefault(l.ContraparteId)?.Nome, StringComparer.Ordinal);
        var lista = daAba.ToList();
        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 1, 200);
        var pagina = lista.Skip((Math.Max(1, filtro.Pagina) - 1) * tamanho).Take(tamanho).ToList();

        // O que a linha precisa: nota anexada, o último pagamento (para o Desfazer) e as sugestões de forma e conta.
        var titulosDaPagina = pagina.Select(l => l.TituloId).Distinct().ToList();
        var comNota = (await Dados.ListarAsync(Dados.Ler<NotaFiscalImportada>().Where(n => titulosDaPagina.Contains(n.TituloId)).Select(n => n.TituloId), ct).ConfigureAwait(false))
            .ToHashSet();
        var parcelas = pagina.Select(l => l.ParcelaId).ToList();
        var ultimos = (await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.ParcelaId != null && parcelas.Contains(m.ParcelaId!.Value) && m.EstornoDeId == null && m.EstornadoPorId == null)
                .Select(m => new { ParcelaId = m.ParcelaId!.Value, m.Id, m.RegistradoEm, m.RegistradoPorId }), ct).ConfigureAwait(false))
            .GroupBy(m => m.ParcelaId).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.RegistradoEm).First());
        var sugestoes = new Dictionary<Guid, SugestaoDaConta>();
        var ativas = await ContasEFormasAtivasAsync(ct).ConfigureAwait(false);
        foreach (var cp in pagina.Select(l => l.ContraparteId).Distinct())
        {
            // Uma consulta por quem está na página (o último pagamento dele), pelo índice Movimentos(ContraparteId, RegistradoEm).
            sugestoes[cp] = await FormaEContaAsync(natureza, cp, ativas, ct).ConfigureAwait(false);
        }

        var eu = Usuario.Id;
        var agora = Agora;
        var linhas = pagina.Select(l =>
        {
            var s = sugestoes[l.ContraparteId];
            var ultimo = ultimos.GetValueOrDefault(l.ParcelaId);
            return new ContaNaLista(l.ParcelaId, l.TituloId, natureza, contrapartes.GetValueOrDefault(l.ContraparteId)?.Nome ?? "—", l.Descricao, l.Documento,
                categorias.GetValueOrDefault(l.CategoriaId) ?? "—", l.Numero, l.Parcelas, l.Vencimento, l.Vencimento.DayNumber - hoje.DayNumber, l.Valor, l.Valor - l.ValorBaixado,
                l.ValorBaixado >= l.Valor ? l.UltimaBaixaEm : null, ultimo?.Id, comNota.Contains(l.TituloId), s.FormaId, s.Forma, s.ContaId, s.Conta,
                ultimo is not null && eu is not null && ultimo.RegistradoPorId == eu && agora - ultimo.RegistradoEm <= TimeSpan.FromMinutes(MinutosParaDesfazer));
        }).ToList();
        return new ListaDasContas(abas, linhas, lista.Count);
    }

    private static bool Contem(string? texto, string termo) => texto is not null && texto.Contains(termo, StringComparison.OrdinalIgnoreCase);

    public async Task<SugestaoDaConta> SugerirAsync(NaturezaDoTitulo natureza, Guid? quemId, CancellationToken ct = default)
    {
        ExigirVer();
        var forma = quemId is { } q ? await FormaEContaAsync(natureza, q, ct).ConfigureAwait(false) : await FormaEContaAsync(natureza, null, ct).ConfigureAwait(false);
        var categoria = await SugestaoDeCategoria.DaContraparteAsync(Dados, natureza, quemId, ct).ConfigureAwait(false);
        return forma with { CategoriaId = categoria?.Id, Categoria = categoria?.Nome };
    }

    private sealed record ContaAtiva(Guid Id, string Nome, TipoDeContaFinanceira Tipo, DateTimeOffset CriadaEm);

    private sealed record FormaAtiva(Guid Id, string Nome, TipoDeFormaDePagamento Tipo);

    /// <summary>As contas e as formas ativas, lidas UMA vez por pedido (a lista sugere para cada linha da página: antes eram 3 consultas por linha).</summary>
    private async Task<(List<ContaAtiva> Contas, List<FormaAtiva> Formas)> ContasEFormasAtivasAsync(CancellationToken ct)
    {
        var contas = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Ativa).Select(c => new ContaAtiva(c.Id, c.Nome, c.Tipo, c.CriadaEm)), ct).ConfigureAwait(false);
        var formas = await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Ativa).Select(f => new FormaAtiva(f.Id, f.Nome, f.Tipo)), ct).ConfigureAwait(false);
        return (contas, formas);
    }

    /// <summary>A forma e a conta do último pagamento/recebimento de quem; senão a primeira conta bancária ativa e o PIX.</summary>
    private async Task<SugestaoDaConta> FormaEContaAsync(NaturezaDoTitulo natureza, Guid? contraparteId, CancellationToken ct) =>
        await FormaEContaAsync(natureza, contraparteId, await ContasEFormasAtivasAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    private async Task<SugestaoDaConta> FormaEContaAsync(NaturezaDoTitulo natureza, Guid? contraparteId, (List<ContaAtiva> Contas, List<FormaAtiva> Formas) ativas, CancellationToken ct)
    {
        var tipo = natureza == NaturezaDoTitulo.Pagar ? TipoDeMovimento.Pagamento : TipoDeMovimento.Recebimento;
        var (contas, formas) = ativas;
        Guid? contaId = null, formaId = null;
        if (contraparteId is { } cp)
        {
            var ultimo = await Dados.PrimeiroAsync(Dados.Ler<Movimento>().Where(m => m.ContraparteId == cp && m.Tipo == tipo && m.EstornadoPorId == null)
                .OrderByDescending(m => m.RegistradoEm).Select(m => new { m.ContaFinanceiraId, m.FormaDePagamentoId }), ct).ConfigureAwait(false);
            // A gaveta (caixa em espécie) não entra no 1 clique: a sugestão é sempre uma conta bancária.
            if (ultimo is not null && contas.Any(c => c.Id == ultimo.ContaFinanceiraId && c.Tipo != TipoDeContaFinanceira.CaixaFisico)) contaId = ultimo.ContaFinanceiraId;
            if (ultimo?.FormaDePagamentoId is { } f && formas.Any(x => x.Id == f)) formaId = f;
        }

        contaId ??= contas.Where(c => c.Tipo == TipoDeContaFinanceira.Banco).OrderBy(c => c.CriadaEm).Select(c => (Guid?)c.Id).FirstOrDefault();
        formaId ??= formas.Where(f => f.Tipo == TipoDeFormaDePagamento.Pix).Select(f => (Guid?)f.Id).FirstOrDefault();
        return new SugestaoDaConta(null, null, formaId, formas.FirstOrDefault(f => f.Id == formaId)?.Nome, contaId, contas.FirstOrDefault(c => c.Id == contaId)?.Nome);
    }

    public async Task<Resultado<Guid>> CriarAsync(ContaNova conta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conta);
        if (!Usuario.Pode(PermissoesDoFinanceiro.Lancar))
        {
            return Resultado.Falha<Guid>(FraseSemPermissao(PermissoesDoFinanceiro.Lancar), null, MotivoDaFalha.SemPermissao);
        }

        if (conta.QuemId == Guid.Empty)
        {
            return Resultado.Falha<Guid>(conta.Natureza == NaturezaDoTitulo.Pagar ? "Escolha a quem pagar (ou cadastre na hora)." : "Escolha de quem receber (ou cadastre na hora).", "quem");
        }

        if (conta.Valor <= 0 || !Dinheiro.TemDuasCasas(conta.Valor))
        {
            return Resultado.Falha<Guid>("Informe o valor (maior que zero, duas casas).", "valor");
        }

        if (conta.Parcelas is < 1 or > 48)
        {
            return Resultado.Falha<Guid>("De 1 a 48 parcelas.", "parcelas");
        }

        if (conta.Vencimento.Year < 2000)
        {
            return Resultado.Falha<Guid>("Informe o vencimento.", "vencimento");
        }

        var categoria = conta.CategoriaId ?? (await SugestaoDeCategoria.DaContraparteAsync(Dados, conta.Natureza, conta.QuemId, ct).ConfigureAwait(false))?.Id;
        if (categoria is null)
        {
            return Resultado.Falha<Guid>("Escolha a categoria.", "categoria");
        }

        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == conta.QuemId).Select(c => c.Nome), ct).ConfigureAwait(false);
        var simulacao = titulos.SimularParcelas(conta.Valor, conta.Parcelas, conta.Vencimento);
        var novo = new NovoTitulo(conta.Natureza, conta.QuemId, string.IsNullOrWhiteSpace(conta.Descricao) ? $"Conta de {nome ?? "—"}" : conta.Descricao.Trim(),
            string.IsNullOrWhiteSpace(conta.Documento) ? null : conta.Documento.Trim(), categoria.Value,
            conta.Competencia ?? new DateOnly(conta.Vencimento.Year, conta.Vencimento.Month, 1),
            simulacao.Parcelas.Select(p => new ParcelaInformada(p.Valor, p.VencimentoCombinado)).ToList(), ChaveDeIdempotencia: conta.ChaveDeIdempotencia);
        var r = await titulos.LancarAsync(novo, ct).ConfigureAwait(false);
        // O campo do formulário completo vira o do enxuto ("contraparte" é "quem").
        return r.Sucesso || r.Campo is not ("contraparte" or "parcelas") ? r : Resultado.Falha<Guid>(r.Mensagem ?? "Nada foi gravado.", r.Campo == "contraparte" ? "quem" : "parcelas", r.Motivo ?? MotivoDaFalha.Regra);
    }

    public async Task<Resultado<Guid>> PagarAsync(Guid parcelaId, Guid chave, Guid? contaId = null, Guid? formaId = null, CancellationToken ct = default)
    {
        var p = await Dados.PrimeiroAsync(
            from t in Dados.Ler<Titulo>()
            from parcela in t.Parcelas
            where parcela.Id == parcelaId
            select new { t.Natureza, t.ContraparteId, parcela.Valor, parcela.ValorBaixado }, ct).ConfigureAwait(false);
        if (p is null)
        {
            return Resultado.Falha<Guid>("Conta não encontrada: recarregue a lista.", null, MotivoDaFalha.NaoEncontrado);
        }

        var permissao = p.Natureza == NaturezaDoTitulo.Pagar ? PermissoesDoFinanceiro.Pagar : PermissoesDoFinanceiro.Receber;
        if (!Usuario.Pode(permissao))
        {
            return Resultado.Falha<Guid>(FraseSemPermissao(permissao), null, MotivoDaFalha.SemPermissao);
        }

        // Duplo clique: a mesma chave devolve o mesmo movimento (a baixa também recusa a chave repetida no banco).
        if (await Dados.PrimeiroAsync(Dados.Ler<Movimento>().Where(m => m.ChaveDeIdempotencia == chave && m.ParcelaId == parcelaId).Select(m => (Guid?)m.Id), ct).ConfigureAwait(false) is { } ja)
        {
            return Resultado.Ok(ja);
        }

        var saldo = p.Valor - p.ValorBaixado;
        if (saldo <= 0)
        {
            return Resultado.Falha<Guid>(p.Natureza == NaturezaDoTitulo.Pagar ? "Esta conta já está paga." : "Esta conta já foi recebida.", null);
        }

        var sugestao = await FormaEContaAsync(p.Natureza, p.ContraparteId, ct).ConfigureAwait(false);
        var conta = contaId ?? sugestao.ContaId;
        if (conta is null)
        {
            return Resultado.Falha<Guid>("Cadastre uma conta bancária em Configuração › Cadastros › Contas financeiras.", "conta");
        }

        return await movimentos.RegistrarBaixaAsync(new BaixaInformada(parcelaId, conta.Value, Hoje, saldo, FormaDePagamentoId: formaId ?? sugestao.FormaId,
            Observacao: "Pago em 1 clique na lista", ChaveDeIdempotencia: chave), ct).ConfigureAwait(false);
    }

    public Task<Resultado> DesfazerAsync(Guid movimentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Ver, async () =>
        {
            var m = await ObterAsync(Dados.Consultar<Movimento>().Where(x => x.Id == movimentoId), "Pagamento não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            if (m.TituloId is not { } tituloId || m.Tipo is not (TipoDeMovimento.Pagamento or TipoDeMovimento.Recebimento) || !m.Vivo)
            {
                throw new RegraVioladaException("Este pagamento não pode ser desfeito (já foi devolvido ou não é de uma conta).", (string?)null);
            }

            var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == tituloId), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            Exigir(titulo.Natureza == NaturezaDoTitulo.Pagar ? PermissoesDoFinanceiro.Pagar : PermissoesDoFinanceiro.Receber);
            if (m.RegistradoPorId != Usuario.Id || Agora - m.RegistradoEm > TimeSpan.FromMinutes(MinutosParaDesfazer))
            {
                throw new RegraVioladaException(
                    $"O Desfazer vale só para quem pagou, até {MinutosParaDesfazer} minutos depois. Para corrigir agora, use \"Estornar\" no detalhe da conta.", (string?)null);
            }

            var (_, sessao) = await PrepararMovimentoAsync(m.ContaFinanceiraId, Hoje, ct).ConfigureAwait(false);
            var estorno = titulo.EstornarBaixa(m, MotivoDoDesfazer, Hoje, sessao, Autor, Agora);
            Dados.Adicionar(estorno);
            Auditar("movimento.desfeito", nameof(Movimento), m.Id, $"Pagamento desfeito logo depois (1 clique): {titulo.Descricao}, {Moeda(Math.Abs(m.Valor))}", MotivoDoDesfazer);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}

/// <summary>A categoria sugerida, num lugar só (contas simples e importação de notas): a do último lançamento da mesma contraparte; senão
/// "Outras despesas" (a pagar) ou a receita do balcão (a receber); senão a primeira que aceita lançamento.</summary>
internal static class SugestaoDeCategoria
{
    public const string PadraoDeDespesa = "Outras despesas";

    public static async Task<(Guid Id, string Nome)?> DaContraparteAsync(IDadosDoFinanceiro dados, NaturezaDoTitulo natureza, Guid? contraparteId, CancellationToken ct)
    {
        var naturezaDaCategoria = natureza == NaturezaDoTitulo.Pagar ? NaturezaDaCategoria.Despesa : NaturezaDaCategoria.Receita;
        var categorias = await dados.ListarAsync(dados.Ler<Categoria>().Where(c => c.Ativa && c.AceitaLancamento && c.Natureza == naturezaDaCategoria)
            .Select(c => new { c.Id, c.Codigo, c.Nome }), ct).ConfigureAwait(false);
        (Guid, string)? De(Guid? id) => id is { } x && categorias.FirstOrDefault(c => c.Id == x) is { } c ? (c.Id, $"{c.Codigo} {c.Nome}") : null;
        if (contraparteId is { } cp)
        {
            var ultima = await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.ContraparteId == cp && t.Natureza == natureza && t.CanceladoEm == null)
                .OrderByDescending(t => t.CriadoEm).Select(t => (Guid?)t.CategoriaId), ct).ConfigureAwait(false);
            if (De(ultima) is { } daUltima) return daUltima;
        }

        if (natureza == NaturezaDoTitulo.Receber)
        {
            var receita = await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico).Select(c => c.CategoriaDaReceitaId), ct)
                .ConfigureAwait(false);
            if (De(receita) is { } doBalcao) return doBalcao;
        }

        var padrao = categorias.OrderBy(c => natureza == NaturezaDoTitulo.Pagar && c.Nome == PadraoDeDespesa ? 0 : 1).ThenBy(c => c.Codigo, StringComparer.Ordinal).FirstOrDefault();
        return padrao is null ? null : (padrao.Id, $"{padrao.Codigo} {padrao.Nome}");
    }
}
