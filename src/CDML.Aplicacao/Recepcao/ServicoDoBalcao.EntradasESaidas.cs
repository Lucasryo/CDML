using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Entradas e saídas do dia (caixa simples, dono, 26/11/2026). As entradas são os recebimentos do balcão e da venda de pacote; as
/// saídas, o "Lançar saída". Os mesmos movimentos que o financeiro já lê (conta, categoria, quem lançou): nada de conferência de caixa.
/// </summary>
public sealed partial class ServicoDoBalcao : IServicoDasEntradasESaidas
{
    /// <summary>A observação da baixa da primeira parcela na venda de pacote (é ela que faz do movimento uma entrada do balcão).</summary>
    public const string ObservacaoDaVendaDePacote = "Recebido na venda";

    public const string NomeDaCategoriaPadraoDeSaida = "Outras despesas";

    private static readonly FormaNoBalcao[] FormasDoDia = [FormaNoBalcao.Dinheiro, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito];

    public async Task<DiaDasEntradasESaidas> DiaAsync(FiltroDoDia filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            ExigirLeitura(PermissoesDaRecepcao.ReceberNoBalcao);
        }

        var dia = filtro.Dia;
        var linhas = new List<LancamentoDoDia>();
        var formas = (await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Select(f => new { f.Id, f.Tipo }), ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Tipo);

        // 1. Os recebimentos do balcão: uma linha por forma.
        var recebimentos = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.Data == dia), ct).ConfigureAwait(false);
        var nomes = await NomesParaChamarAsync(recebimentos.Select(r => r.PacienteId), ct).ConfigureAwait(false);
        foreach (var r in recebimentos)
        {
            var situacao = r.Estornado ? SituacaoDoLancamento.Estornado : r.EstornoPedido ? SituacaoDoLancamento.EstornoPedido : SituacaoDoLancamento.Valido;
            foreach (var p in r.Partes)
            {
                linhas.Add(new LancamentoDoDia(r.Id, TipoDoLancamentoDoDia.Entrada, r.RecebidoEm, r.Referente, nomes.GetValueOrDefault(r.PacienteId), p.Forma, p.Valor,
                    r.RecebidoPorNome, situacao, r.Id, null, r.NumeroFormatado));
            }
        }

        // 2. A primeira parcela recebida na venda do pacote (sem comprovante do balcão) e 3. as saídas.
        var movimentos = await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.Data == dia && m.EstornoDeId == null
            && (m.Tipo == TipoDeMovimento.SaidaDoBalcao || (m.Tipo == TipoDeMovimento.Recebimento && m.Observacao == ObservacaoDaVendaDePacote))), ct).ConfigureAwait(false);
        var contasEmDinheiro = (await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico).Select(c => c.Id), ct)
            .ConfigureAwait(false)).ToHashSet();
        var categoriaIds = movimentos.Where(m => m.CategoriaId != null).Select(m => m.CategoriaId!.Value).Distinct().ToList();
        var categorias = categoriaIds.Count == 0
            ? []
            : (await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => categoriaIds.Contains(c.Id)).Select(c => new { c.Id, c.Codigo, c.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(c => c.Id, c => $"{c.Codigo} {c.Nome}");
        var daVenda = await NomesParaChamarAsync(movimentos.Where(m => m.ContraparteId != null).Select(m => m.ContraparteId!.Value), ct).ConfigureAwait(false);
        foreach (var m in movimentos)
        {
            var forma = m.FormaDePagamentoId is { } f && formas.TryGetValue(f, out var tipo) ? DoTipo(tipo)
                : contasEmDinheiro.Contains(m.ContaFinanceiraId) ? FormaNoBalcao.Dinheiro : FormaNoBalcao.Pix;
            var situacao = m.EstornadoPorId is null ? SituacaoDoLancamento.Valido : SituacaoDoLancamento.Estornado;
            linhas.Add(m.Tipo == TipoDeMovimento.SaidaDoBalcao
                ? new LancamentoDoDia(m.Id, TipoDoLancamentoDoDia.Saida, m.RegistradoEm, m.Descricao, null, forma, -m.Valor, m.RegistradoPorNome, situacao, null,
                    m.CategoriaId is { } c ? categorias.GetValueOrDefault(c) : null, null)
                : new LancamentoDoDia(m.Id, TipoDoLancamentoDoDia.Entrada, m.RegistradoEm, m.Descricao, m.ContraparteId is { } pac ? daVenda.GetValueOrDefault(pac) : null,
                    forma, m.Valor, m.RegistradoPorNome, situacao, null, null, null));
        }

        var validas = linhas.Where(l => l.Situacao != SituacaoDoLancamento.Estornado).ToList();
        var porForma = FormasDoDia.Select(f => new TotalPorForma(f,
            validas.Where(l => l.Forma == f && l.Tipo == TipoDoLancamentoDoDia.Entrada).Sum(l => l.Valor),
            validas.Where(l => l.Forma == f && l.Tipo == TipoDoLancamentoDoDia.Saida).Sum(l => l.Valor))).ToList();
        var entrou = porForma.Sum(f => f.Entrou);
        var saiu = porForma.Sum(f => f.Saiu);

        var sessao = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.OperadorId == null && s.DataDeAbertura == dia).OrderByDescending(s => s.AbertaEm), ct)
            .ConfigureAwait(false);
        var fechado = sessao is { FechadaEm: not null } || (sessao is null && dia < Hoje);

        var filtradas = linhas
            .Where(l => filtro.QuemLancou is null || string.Equals(l.LancadoPor, filtro.QuemLancou, StringComparison.Ordinal))
            .Where(l => filtro.Forma is null || l.Forma == filtro.Forma)
            .OrderByDescending(l => l.Em).ThenBy(l => l.Forma).ToList();
        var quem = linhas.Select(l => l.LancadoPor).Distinct(StringComparer.Ordinal).Order(StringComparer.Create(PtBr, true)).ToList();
        return new DiaDasEntradasESaidas(dia, entrou, saiu, entrou - saiu, porForma, filtradas, quem, fechado, sessao?.FechadaEm);
    }

    public async Task<IReadOnlyList<CategoriaDeSaida>> CategoriasDeSaidaAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            ExigirLeitura(PermissoesDaRecepcao.ReceberNoBalcao);
        }

        var lista = await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => c.Natureza == NaturezaDaCategoria.Despesa && c.AceitaLancamento && c.Ativa)
            .OrderBy(c => c.Codigo).Select(c => new CategoriaDeSaida(c.Id, c.Codigo, c.Nome)), ct).ConfigureAwait(false);
        return [.. lista.Where(c => c.Nome == NomeDaCategoriaPadraoDeSaida), .. lista.Where(c => c.Nome != NomeDaCategoriaPadraoDeSaida)];
    }

    public Task<Resultado<Guid>> LancarSaidaAsync(SaidaInformada saida, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            ArgumentNullException.ThrowIfNull(saida);
            if (saida.ChaveDeIdempotencia is { } chave
                && await Dados.PrimeiroAsync(Dados.Ler<Movimento>().Where(m => m.ChaveDeIdempotencia == chave && m.Tipo == TipoDeMovimento.SaidaDoBalcao).Select(m => (Guid?)m.Id), ct)
                    .ConfigureAwait(false) is { } jaLancada)
            {
                return jaLancada; // duplo clique: a mesma saída, sem lançar duas vezes
            }

            if (!Enum.IsDefined(saida.Forma))
            {
                throw new RegraVioladaException("Escolha a forma: dinheiro, PIX, débito ou crédito.", "forma");
            }

            if (saida.CategoriaId == Guid.Empty)
            {
                throw new RegraVioladaException("Escolha a categoria da despesa (na dúvida, Outras despesas).", "categoria");
            }

            var categoria = await ObterAsync(Dados.Ler<Categoria>().Where(c => c.Id == saida.CategoriaId), "Categoria não encontrada: escolha de novo.", "categoria", ct)
                .ConfigureAwait(false);
            if (categoria.Natureza != NaturezaDaCategoria.Despesa || !categoria.AceitaLancamento || !categoria.Ativa)
            {
                throw new RegraVioladaException("Escolha uma categoria de despesa ativa (na dúvida, Outras despesas).", "categoria");
            }

            // A regra do domínio antes de criar qualquer padrão (valor e motivo): nada nasce por uma saída recusada.
            _ = Movimento.DeSaidaDoBalcao(Guid.NewGuid(), Hoje, saida.Valor, saida.Motivo, categoria.Id, null, null, Autor, Agora, null);

            var emDinheiro = saida.Forma == FormaNoBalcao.Dinheiro;
            await GarantirPadroesAsync(gaveta: emDinheiro, ct).ConfigureAwait(false);
            var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
            Guid contaId;
            if (emDinheiro)
            {
                var sessaoDoDia = await SessaoDoDiaAsync(ct).ConfigureAwait(false)
                    ?? throw new RegraVioladaException("A gaveta da recepção está desativada: reative em Configuração › Cadastros › Contas financeiras.", "forma");
                contaId = sessaoDoDia.ContaFinanceiraId;
            }
            else
            {
                contaId = (saida.Forma == FormaNoBalcao.Pix ? config?.ContaDoPixId : config?.ContaDosCartoesId)
                    ?? throw new RegraVioladaException("Defina a conta do PIX e dos cartões em Configuração › Primeira configuração › Pagamento.", "forma");
            }

            var formasCadastradas = await FormasCadastradasAsync(ct).ConfigureAwait(false);
            var (conta, sessaoId) = await PrepararMovimentoAsync(contaId, Hoje, ct, "forma").ConfigureAwait(false);
            var movimento = Movimento.DeSaidaDoBalcao(conta.Id, Hoje, saida.Valor, saida.Motivo, categoria.Id,
                formasCadastradas.TryGetValue(TipoDaForma(saida.Forma), out var formaId) ? formaId : null, sessaoId, Autor, Agora, saida.ChaveDeIdempotencia);
            Dados.Adicionar(movimento);
            Auditar("balcao.saida", nameof(Movimento), movimento.Id,
                $"Saída lançada no balcão: {Moeda(saida.Valor)} em {RegrasDoBalcao.Nome(saida.Forma)} da conta {conta.Nome}, categoria {categoria.Codigo} {categoria.Nome}",
                movimento.Descricao);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return movimento.Id;
        }, ct);

    private static FormaNoBalcao DoTipo(TipoDeFormaDePagamento tipo) => tipo switch
    {
        TipoDeFormaDePagamento.Dinheiro => FormaNoBalcao.Dinheiro,
        TipoDeFormaDePagamento.CartaoDeDebito => FormaNoBalcao.CartaoDeDebito,
        TipoDeFormaDePagamento.CartaoDeCredito => FormaNoBalcao.CartaoDeCredito,
        _ => FormaNoBalcao.Pix,
    };

    private async Task<Dictionary<Guid, string>> NomesParaChamarAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        var civis = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => lista.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var sociais = (await Dados.ListarAsync(Dados.Ler<Paciente>().Where(p => lista.Contains(p.Id)).Select(p => new { p.Id, p.NomeSocial }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.NomeSocial);
        return civis.ToDictionary(c => c.Id, c => Paciente.NomeParaChamar(c.Nome, sociais.GetValueOrDefault(c.Id)));
    }
}
