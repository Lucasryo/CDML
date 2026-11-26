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
    public const string ObservacaoDaVendaDePacote = LeituraDasEntradasESaidas.ObservacaoDaVendaDePacote;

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
        var linhas = (await LeituraDasEntradasESaidas.DoPeriodoAsync(Dados, dia, dia, ct).ConfigureAwait(false)).Select(l => l.Lancamento).ToList();
        var porForma = FormasDoDia.Select(f =>
        {
            var (e, s) = LeituraDasEntradasESaidas.Totais(linhas.Where(l => l.Forma == f));
            return new TotalPorForma(f, e, s);
        }).ToList();
        var (entrou, saiu) = LeituraDasEntradasESaidas.Totais(linhas);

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
        // A padrão primeiro: "Outras despesas"; sem ela no plano, a primeira "outras" (código terminado em .99).
        var padrao = lista.FirstOrDefault(c => c.Nome == NomeDaCategoriaPadraoDeSaida) ?? lista.FirstOrDefault(c => c.Codigo.EndsWith(".99", StringComparison.Ordinal));
        return padrao is null ? lista : [padrao, .. lista.Where(c => c.Id != padrao.Id)];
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
}
