using System.Text.RegularExpressions;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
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
    bool PodeDesfazer,
    bool DePaciente = false,
    decimal Devolvido = 0m)
{
    /// <summary>TOP5 item 5 (v117): na conta paga ou recebida, a forma, a conta e quem registrou (o último pagamento vivo da parcela).</summary>
    /// <summary>O dia do último recebimento ou pagamento (a forma só se troca no de hoje).</summary>
    public DateOnly? DataDoUltimo { get; init; }

    public string? FormaPaga { get; init; }

    public string? ContaPaga { get; init; }

    public string? PagoPor { get; init; }
}

/// <summary>Uma forma de pagamento ativa: os botões de "Como pagou?" do receber em 1 clique.</summary>
public sealed record FormaParaEscolher(Guid Id, string Nome);

public sealed record FiltroDasContas(
    NaturezaDoTitulo Natureza,
    AbaDasContas Aba = AbaDasContas.AVencer,
    string? Busca = null,
    DateOnly? De = null,
    DateOnly? Ate = null,
    Guid? CategoriaId = null,
    int Pagina = 1,
    int TamanhoDaPagina = 50);

public sealed record ListaDasContas(IReadOnlyList<TotalDaAba> Abas, IReadOnlyList<ContaNaLista> Linhas, int TotalDeLinhas)
{
    /// <summary>TOP5 item 5 (v117): as formas ativas, para perguntar "Como pagou?" quando o receber não sabe a forma.</summary>
    public IReadOnlyList<FormaParaEscolher> Formas { get; init; } = [];
}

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

    /// <summary>Financeiro.Lancar. Nulo quando não há conta a pagar parecida; só avisa, nunca barra o lançamento.</summary>
    Task<ContaParecida?> ParecidaAsync(Guid quemId, decimal valor, DateOnly vencimento, CancellationToken ct = default);

    /// <summary>Financeiro.Lancar. Campos de erro: "quem", "valor", "vencimento", "categoria", "parcelas". Devolve o Id do título.</summary>
    Task<Resultado<Guid>> CriarAsync(ContaNova conta, CancellationToken ct = default);

    /// <summary>
    /// Financeiro.Pagar (a pagar) ou Financeiro.Receber (a receber). Baixa o SALDO da parcela hoje (ou o <c>valor</c> e a <c>data</c>
    /// informados: v118, M3 e M4), com a forma e a conta sugeridas (ou as informadas). A chave impede o duplo clique. Devolve o Id do movimento (para o Desfazer). TOP5 item 5 (v117): o RECEBER nunca
    /// adivinha a forma (regra do dono "nunca palpite"): sem forma informada, recusa no campo "forma" e a tela pergunta.
    /// </summary>
    Task<Resultado<Guid>> PagarAsync(Guid parcelaId, Guid chave, Guid? contaId = null, Guid? formaId = null,
        DateOnly? data = null, decimal? valor = null, CancellationToken ct = default);

    /// <summary>
    /// Desfaz o que acabou de ser pago ou recebido, com um estorno. No recebimento o motivo é obrigatório (v118, M4). Só quem registrou, até
    /// <see cref="ServicoDasContasSimples.MinutosParaDesfazer"/> minutos depois; depois disso, o "Estornar" do detalhe (Financeiro.Estornar).
    /// </summary>
    Task<Resultado> DesfazerAsync(Guid movimentoId, string? motivo = null, CancellationToken ct = default);

    /// <summary>Financeiro.CorrigirFormaDePagamento. As formas para onde o recebimento pode ir, ou a frase que diz por que não pode.</summary>
    Task<TrocaNaConta> FormasParaTrocarAsync(Guid movimentoId, CancellationToken ct = default);

    /// <summary>Financeiro.CorrigirFormaDePagamento. Só o recebimento de hoje; motivo obrigatório. Campos de erro: "forma", "motivo".</summary>
    Task<Resultado> TrocarFormaAsync(Guid movimentoId, Guid? formaId, string? motivo, CancellationToken ct = default);
}

/// <summary>
/// As contas a pagar e a receber simples (rodada v84). Só lê e chama as portas que já existem: o lançamento é o de
/// <see cref="IServicoDeTitulos"/> e a baixa a de <see cref="IServicoDeMovimentos"/> (mesmas regras: aprovação, mês fechado, caixa,
/// idempotência). O que é novo aqui: as abas, a sugestão de forma e conta e o desfazer do 1 clique.
/// </summary>
public sealed partial class ServicoDasContasSimples(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeTitulos titulos, IServicoDeMovimentos movimentos,
    IServicoDoBalcao balcao)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDasContasSimples
{
    public const int MinutosParaDesfazer = 15;
    public const string MotivoDoDesfazer = "Desfeito logo após o pagamento.";

    /// <summary>
    /// Uma parcela com o que a lista filtra e ordena. Classe com propriedades (não record com construtor): o EF traduz filtro, ordem e
    /// agrupamento sobre ela, e a prévia em memória lê a mesma consulta.
    /// </summary>
    private sealed class Linha
    {
        public TipoDeContraparte? TipoDeQuem { get; init; }

        public Guid ParcelaId { get; init; }

        public Guid TituloId { get; init; }

        public Guid ContraparteId { get; init; }

        public Guid CategoriaId { get; init; }

        public string Descricao { get; init; } = string.Empty;

        public string? Documento { get; init; }

        public string? Quem { get; init; }

        public string? DocumentoDeQuem { get; init; }

        public int Numero { get; init; }

        public DateOnly Vencimento { get; init; }

        public decimal Valor { get; init; }

        public decimal ValorBaixado { get; init; }

        public DateOnly? UltimaBaixaEm { get; init; }
    }

    private sealed record TotalAgrupado(int Aba, int Quantidade, decimal Soma);

    public async Task<ListaDasContas> ListarAsync(FiltroDasContas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirVer();
        var natureza = filtro.Natureza;
        var hoje = Hoje;

        // Desempenho (docs/decisoes/banco-desempenho-e-indices.md): filtro, abas e página no banco. Antes a lista trazia todos os
        // títulos da natureza e todos os cadastros para a memória a cada clique (650 ms com 4 anos de dados). As regras são as mesmas:
        // a aba da parcela, o período pela data que a aba mostra, a busca única e a ordem (data, quem, e a parcela para desempatar).
        // Os filtros vão no título e na linha (classe com propriedades), nunca num record com construtor: o EF não traduz (v107).
        var titulos = Dados.Ler<Titulo>().Where(t => t.Natureza == natureza && t.CanceladoEm == null);
        if (filtro.CategoriaId is { } categoria) titulos = titulos.Where(t => t.CategoriaId == categoria);
        var q = from t in titulos
                from p in t.Parcelas
                join c in Dados.Ler<Contraparte>() on t.ContraparteId equals c.Id into cs
                from c in cs.DefaultIfEmpty()
                select new Linha
                {
                    ParcelaId = p.Id, TituloId = t.Id, ContraparteId = t.ContraparteId, CategoriaId = t.CategoriaId, Descricao = t.Descricao, Documento = t.Documento,
                    Quem = c == null ? null : c.Nome, DocumentoDeQuem = c == null ? null : c.Documento, Numero = p.Numero, Vencimento = p.Vencimento, Valor = p.Valor,
                    ValorBaixado = p.ValorBaixado, UltimaBaixaEm = p.UltimaBaixaEm, TipoDeQuem = c == null ? null : c.Tipo,
                };

        // v115 (dono, 06/12/2026): o paciente paga no ato do atendimento; conta de paciente vencida não existe. Em Contas a receber, a
        // parcela de paciente que ficou em aberto (a saída sem receber, o "a receber no dia" de ontem) segue em A vencer, sem o rótulo de
        // vencida: o dinheiro devido não some da lista. Vencidas é de convênio e de fornecedor.
        var pacienteNaoVence = natureza == NaturezaDoTitulo.Receber;

        // Busca única: quem, descrição, documento (o número da nota fica no documento) ou o CNPJ/CPF.
        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var termo = filtro.Busca.Trim();
            var digitos = DocumentoFiscal.Limpar(termo);
            // Com e sem acento, em qualquer caixa, sem depender da collation do banco: "joao" acha "João" (o PostgreSQL roda ~*, e a
            // expressão já traz as duas caixas de cada letra acentuada). % e _ do termo valem literalmente.
            var padrao = BuscaSemAcento.Padrao(termo);
            const RegexOptions SemCaixa = RegexOptions.IgnoreCase;
            q = digitos.Length >= 4
                ? q.Where(l => (l.Quem != null && Regex.IsMatch(l.Quem, padrao, SemCaixa)) || Regex.IsMatch(l.Descricao, padrao, SemCaixa)
                    || (l.Documento != null && Regex.IsMatch(l.Documento, padrao, SemCaixa)) || (l.DocumentoDeQuem != null && l.DocumentoDeQuem.Contains(digitos)))
                : q.Where(l => (l.Quem != null && Regex.IsMatch(l.Quem, padrao, SemCaixa)) || Regex.IsMatch(l.Descricao, padrao, SemCaixa)
                    || (l.Documento != null && Regex.IsMatch(l.Documento, padrao, SemCaixa)));
        }

        // O período olha a data que a aba mostra: o pagamento nas pagas (ou o vencimento, sem data de baixa), o vencimento nas outras.
        if (filtro.De is { } de) q = q.Where(l => (l.ValorBaixado >= l.Valor ? l.UltimaBaixaEm ?? l.Vencimento : l.Vencimento) >= de);
        if (filtro.Ate is { } ate) q = q.Where(l => (l.ValorBaixado >= l.Valor ? l.UltimaBaixaEm ?? l.Vencimento : l.Vencimento) <= ate);

        // Os números das três abas numa consulta só (agrupada pela aba). Nas pagas soma o valor; nas outras, o que falta.
        var agrupado = await Dados.ListarAsync(q
            .GroupBy(l => l.ValorBaixado >= l.Valor ? (int)AbaDasContas.Pagas : l.Vencimento < hoje && !(pacienteNaoVence && l.TipoDeQuem == TipoDeContraparte.Paciente) ? (int)AbaDasContas.Vencidas : (int)AbaDasContas.AVencer)
            .Select(g => new TotalAgrupado(g.Key, g.Count(), g.Sum(l => l.ValorBaixado >= l.Valor ? l.Valor : l.Valor - l.ValorBaixado))), ct).ConfigureAwait(false);
        var abas = new[] { AbaDasContas.AVencer, AbaDasContas.Vencidas, AbaDasContas.Pagas }
            .Select(a => agrupado.FirstOrDefault(x => x.Aba == (int)a) is { } t ? new TotalDaAba(a, t.Quantidade, t.Soma) : new TotalDaAba(a, 0, 0m))
            .ToList();

        var daAba = filtro.Aba switch
        {
            AbaDasContas.Pagas => q.Where(l => l.ValorBaixado >= l.Valor),
            AbaDasContas.Vencidas => q.Where(l => l.ValorBaixado < l.Valor && l.Vencimento < hoje && !(pacienteNaoVence && l.TipoDeQuem == TipoDeContraparte.Paciente)),
            _ => q.Where(l => l.ValorBaixado < l.Valor && (l.Vencimento >= hoje || (pacienteNaoVence && l.TipoDeQuem == TipoDeContraparte.Paciente))),
        };
        // Pagas: o pagamento mais recente primeiro (sem data de baixa, no fim); as outras: o vencimento mais próximo. Depois quem e a parcela.
        var ordenada = filtro.Aba == AbaDasContas.Pagas
            ? PorQuem(daAba.OrderBy(l => l.UltimaBaixaEm == null).ThenByDescending(l => l.UltimaBaixaEm))
            : PorQuem(daAba.OrderBy(l => l.Vencimento));
        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 1, 200);
        var pagina = await Dados.ListarAsync(ordenada.ThenBy(l => l.ParcelaId).Skip((Math.Max(1, filtro.Pagina) - 1) * tamanho).Take(tamanho), ct).ConfigureAwait(false);
        var totalDaAba = abas.First(a => a.Aba == filtro.Aba).Quantidade;
        if (pagina.Count == 0) return new ListaDasContas(abas, [], totalDaAba);

        // O que a linha precisa, só para a página: quantas parcelas o título tem, a categoria, a nota anexada, o último pagamento (para
        // o Desfazer) e as sugestões de forma e conta.
        var titulosDaPagina = pagina.Select(l => l.TituloId).Distinct().ToList();
        var parcelasDoTitulo = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulosDaPagina.Contains(t.Id)).Select(t => new { t.Id, Quantas = t.Parcelas.Count }), ct)
            .ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Quantas);
        var categoriasDaPagina = pagina.Select(l => l.CategoriaId).Distinct().ToList();
        var categorias = (await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => categoriasDaPagina.Contains(c.Id)).Select(c => new { c.Id, c.Codigo, c.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => $"{c.Codigo} {c.Nome}");
        var comNota = (await Dados.ListarAsync(Dados.Ler<NotaFiscalImportada>().Where(n => titulosDaPagina.Contains(n.TituloId)).Select(n => n.TituloId), ct).ConfigureAwait(false))
            .ToHashSet();
        var parcelas = pagina.Select(l => l.ParcelaId).ToList();
        // v116: o "último" é o PAGAMENTO ou RECEBIMENTO vivo da parcela. A devolução de parte também é um movimento da parcela (tipo
        // Estorno, sem EstornoDeId) e, sem este filtro, tomava o lugar do recebimento: o Recibo não montava e o Desfazer apontava para ela.
        var ultimos = (await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.ParcelaId != null && parcelas.Contains(m.ParcelaId!.Value) && m.EstornoDeId == null && m.EstornadoPorId == null
                    && (m.Tipo == TipoDeMovimento.Pagamento || m.Tipo == TipoDeMovimento.Recebimento))
                .Select(m => new { ParcelaId = m.ParcelaId!.Value, m.Id, m.Data, m.RegistradoEm, m.RegistradoPorId, m.RegistradoPorNome, m.FormaDePagamentoId, m.ContaFinanceiraId }), ct).ConfigureAwait(false))
            .GroupBy(m => m.ParcelaId).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.RegistradoEm).First());
        var devolvidos = (await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.ParcelaId != null && parcelas.Contains(m.ParcelaId!.Value) && m.Tipo == TipoDeMovimento.Estorno
                    && m.EstornoDeId == null && m.EstornadoPorId == null && m.Observacao == Movimento.ObservacaoDaDevolucaoParcial).Select(m => new { ParcelaId = m.ParcelaId!.Value, m.Valor }), ct).ConfigureAwait(false))
            .GroupBy(m => m.ParcelaId).ToDictionary(g => g.Key, g => -g.Sum(m => m.Valor));
        var sugestoes = await FormasEContasAsync(natureza, pagina.Select(l => l.ContraparteId).Distinct().ToList(), ct).ConfigureAwait(false);
        var (_, formasAtivas) = await ContasEFormasAtivasAsync(ct).ConfigureAwait(false);
        var formasDosPagos = ultimos.Values.Where(m => m.FormaDePagamentoId != null).Select(m => m.FormaDePagamentoId!.Value).Distinct().ToList();
        var nomesDasFormas = formasDosPagos.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Where(f => formasDosPagos.Contains(f.Id)).Select(f => new { f.Id, f.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Nome);
        var contasDosPagos = ultimos.Values.Select(m => m.ContaFinanceiraId).Distinct().ToList();
        var nomesDasContas = (await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => contasDosPagos.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);

        var eu = Usuario.Id;
        var agora = Agora;
        var linhas = pagina.Select(l =>
        {
            var s = sugestoes[l.ContraparteId];
            var ultimo = ultimos.GetValueOrDefault(l.ParcelaId);
            return new ContaNaLista(l.ParcelaId, l.TituloId, natureza, l.Quem ?? "—", l.Descricao, l.Documento,
                categorias.GetValueOrDefault(l.CategoriaId) ?? "—", l.Numero, parcelasDoTitulo.GetValueOrDefault(l.TituloId), l.Vencimento, l.Vencimento.DayNumber - hoje.DayNumber,
                l.Valor, l.Valor - l.ValorBaixado, l.ValorBaixado >= l.Valor ? l.UltimaBaixaEm : null, ultimo?.Id, comNota.Contains(l.TituloId), s.FormaId, s.Forma, s.ContaId,
                s.Conta, ultimo is not null && !devolvidos.ContainsKey(l.ParcelaId) && eu is not null && ultimo.RegistradoPorId == eu && agora - ultimo.RegistradoEm <= TimeSpan.FromMinutes(MinutosParaDesfazer),
                natureza == NaturezaDoTitulo.Receber && l.TipoDeQuem == TipoDeContraparte.Paciente, devolvidos.GetValueOrDefault(l.ParcelaId))
            {
                DataDoUltimo = ultimo?.Data, FormaPaga = ultimo?.FormaDePagamentoId is { } fp ? nomesDasFormas.GetValueOrDefault(fp) : null,
                ContaPaga = ultimo is null ? null : nomesDasContas.GetValueOrDefault(ultimo.ContaFinanceiraId),
                PagoPor = string.IsNullOrWhiteSpace(ultimo?.RegistradoPorNome) ? null : ultimo.RegistradoPorNome,
            };
        }).ToList();
        return new ListaDasContas(abas, linhas, totalDaAba) { Formas = formasAtivas.OrderBy(f => f.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).Select(f => new FormaParaEscolher(f.Id, f.Nome)).ToList() };
    }

    /// <summary>
    /// Desempate pelo nome de quem, na ordem ordinal (a de sempre desta lista). No banco vale a ordem da coluna (C.UTF-8 é a ordem
    /// ordinal; ver a decisão para outro idioma no banco); na prévia em memória, o comparador ordinal explícito (o padrão do .NET seria
    /// o da cultura).
    /// </summary>
    private static IOrderedQueryable<Linha> PorQuem(IOrderedQueryable<Linha> q) =>
        q.Provider is EnumerableQuery ? q.ThenBy(l => l.Quem, StringComparer.Ordinal) : q.ThenBy(l => l.Quem);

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
    private async Task<SugestaoDaConta> FormaEContaAsync(NaturezaDoTitulo natureza, Guid? contraparteId, CancellationToken ct)
    {
        if (contraparteId is not { } cp) return SemPalpiteNoReceber(natureza, Sugestao(null, await ContasEFormasAtivasAsync(ct).ConfigureAwait(false)));
        return (await FormasEContasAsync(natureza, [cp], ct).ConfigureAwait(false))[cp];
    }

    private sealed record UltimoPagamento(Guid ContraparteId, Guid ContaFinanceiraId, Guid? FormaDePagamentoId, DateTimeOffset RegistradoEm);

    /// <summary>
    /// A sugestão para cada pessoa de uma vez: as contas e formas ativas e os pagamentos não estornados delas, numa consulta só (pelo
    /// índice Movimentos(ContraparteId, RegistradoEm)); o último de cada uma decide. Antes era uma consulta por pessoa da página.
    /// </summary>
    private async Task<Dictionary<Guid, SugestaoDaConta>> FormasEContasAsync(NaturezaDoTitulo natureza, List<Guid> contrapartes, CancellationToken ct)
    {
        var ativas = await ContasEFormasAtivasAsync(ct).ConfigureAwait(false);
        var tipo = natureza == NaturezaDoTitulo.Pagar ? TipoDeMovimento.Pagamento : TipoDeMovimento.Recebimento;
        // Só o mais recente de cada pessoa sai do banco (uma linha por pessoa), e não o histórico inteiro de pagamentos dela.
        var pagamentos = await Dados.ListarAsync(Dados.Ler<Movimento>()
            .Where(m => m.ContraparteId != null && contrapartes.Contains(m.ContraparteId!.Value) && m.Tipo == tipo && m.EstornadoPorId == null)
            .GroupBy(m => m.ContraparteId!.Value)
            .Select(g => g.OrderByDescending(m => m.RegistradoEm).ThenByDescending(m => m.Id)
                .Select(m => new { ContraparteId = m.ContraparteId!.Value, m.ContaFinanceiraId, m.FormaDePagamentoId, m.RegistradoEm }).First()), ct).ConfigureAwait(false);
        var ultimos = pagamentos.ToDictionary(m => m.ContraparteId, m => (UltimoPagamento?)new UltimoPagamento(m.ContraparteId, m.ContaFinanceiraId, m.FormaDePagamentoId, m.RegistradoEm));
        return contrapartes.Distinct().ToDictionary(cp => cp, cp => SemPalpiteNoReceber(natureza, Sugestao(ultimos.GetValueOrDefault(cp), ativas)));
    }

    /// <summary>
    /// TOP5 item 5 (v117, D12): no receber, a forma do último recebimento (ou o PIX) era palpite e o 1 clique gravava com ela. Agora o
    /// receber não sugere forma: a tela pergunta "Como pagou?". A conta (onde entra) continua sugerida; o pagar continua como era.
    /// </summary>
    private static SugestaoDaConta SemPalpiteNoReceber(NaturezaDoTitulo natureza, SugestaoDaConta s) =>
        natureza == NaturezaDoTitulo.Receber ? s with { FormaId = null, Forma = null } : s;

    private static SugestaoDaConta Sugestao(UltimoPagamento? ultimo, (List<ContaAtiva> Contas, List<FormaAtiva> Formas) ativas)
    {
        var (contas, formas) = ativas;
        Guid? contaId = null, formaId = null;
        // A gaveta (caixa em espécie) não entra no 1 clique: a sugestão é sempre uma conta bancária.
        if (ultimo is not null && contas.Any(c => c.Id == ultimo.ContaFinanceiraId && c.Tipo != TipoDeContaFinanceira.CaixaFisico)) contaId = ultimo.ContaFinanceiraId;
        if (ultimo?.FormaDePagamentoId is { } f && formas.Any(x => x.Id == f)) formaId = f;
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

    public async Task<Resultado<Guid>> PagarAsync(Guid parcelaId, Guid chave, Guid? contaId = null, Guid? formaId = null,
        DateOnly? data = null, decimal? valor = null, CancellationToken ct = default)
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

        if (p.Natureza == NaturezaDoTitulo.Receber && formaId is null)
        {
            return Resultado.Falha<Guid>("Escolha como o paciente pagou (a forma): nada foi recebido.", "forma");
        }

        // v118 (M4): parte do valor pode ser recebida (o resto continua em aberto); mais que o saldo, nunca.
        var principal = valor ?? saldo;
        if (principal <= 0 || principal > saldo)
        {
            return Resultado.Falha<Guid>($"Digite um valor entre R$ 0,01 e {Moeda(saldo)}, o que falta nesta conta.", "valor");
        }

        var sugestao = await FormaEContaAsync(p.Natureza, p.ContraparteId, ct).ConfigureAwait(false);
        var conta = contaId ?? sugestao.ContaId;
        if (conta is null)
        {
            return Resultado.Falha<Guid>("Cadastre uma conta bancária em Configuração › Cadastros › Contas financeiras.", "conta");
        }

        return await movimentos.RegistrarBaixaAsync(new BaixaInformada(parcelaId, conta.Value, data ?? Hoje, principal, FormaDePagamentoId: formaId ?? sugestao.FormaId,
            Observacao: p.Natureza == NaturezaDoTitulo.Pagar ? "Pago pela lista de contas" : "Recebido pela lista de contas", ChaveDeIdempotencia: chave), ct).ConfigureAwait(false);
    }

    public Task<Resultado> DesfazerAsync(Guid movimentoId, string? motivo = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Ver, async () =>
        {
            var m = await ObterAsync(Dados.Consultar<Movimento>().Where(x => x.Id == movimentoId), "Pagamento não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            if (m.TituloId is not { } tituloId || m.Tipo is not (TipoDeMovimento.Pagamento or TipoDeMovimento.Recebimento) || !m.Vivo)
            {
                throw new RegraVioladaException("Este pagamento não pode ser desfeito (já foi devolvido ou não é de uma conta).", (string?)null);
            }

            // v116: depois de "Devolver parte" o 1 clique não desfaz o recebimento (a conta já desceu pela devolução): o caminho é explícito.
            if (m.ParcelaId is { } parcelaDoMovimento && await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(x => x.ParcelaId == parcelaDoMovimento && x.Tipo == TipoDeMovimento.Estorno
                    && x.EstornoDeId == null && x.EstornadoPorId == null && x.Observacao == Movimento.ObservacaoDaDevolucaoParcial), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Esta conta teve devolução de parte: o Desfazer não vale mais. Use \"Estornar\" no detalhe da conta.", (string?)null);
            }

            var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == tituloId), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            Exigir(titulo.Natureza == NaturezaDoTitulo.Pagar ? PermissoesDoFinanceiro.Pagar : PermissoesDoFinanceiro.Receber);
            if (m.RegistradoPorId != Usuario.Id || Agora - m.RegistradoEm > TimeSpan.FromMinutes(MinutosParaDesfazer))
            {
                throw new RegraVioladaException(
                    $"O Desfazer vale só para quem pagou, até {MinutosParaDesfazer} minutos depois. Para corrigir agora, use \"Estornar\" no detalhe da conta.", (string?)null);
            }

            // v118 (M4): desfazer um recebimento pede o porquê; o pagamento da clínica segue sem pergunta.
            if (titulo.Natureza == NaturezaDoTitulo.Receber && string.IsNullOrWhiteSpace(motivo))
            {
                throw new RegraVioladaException("Escreva por que o recebimento está sendo desfeito.", "motivo");
            }

            var porque = string.IsNullOrWhiteSpace(motivo) ? MotivoDoDesfazer : motivo.Trim();
            var (_, sessao) = await PrepararMovimentoAsync(m.ContaFinanceiraId, Hoje, ct).ConfigureAwait(false);
            var estorno = titulo.EstornarBaixa(m, porque, Hoje, sessao, Autor, Agora);
            Dados.Adicionar(estorno);
            Auditar("movimento.desfeito", nameof(Movimento), m.Id, $"{(titulo.Natureza == NaturezaDoTitulo.Pagar ? "Pagamento" : "Recebimento")} desfeito logo depois: {titulo.Descricao}, {Moeda(Math.Abs(m.Valor))}", porque);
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
