using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Uma linha de entrada, saída ou estorno com o dia dela, o atendimento (quando há) e, no estorno, quem tinha lançado a entrada.</summary>
/// <param name="ForaDoBalcao">Entrada que não passou pelo balcão (contas a receber, convênio, outra receita): só o RDO a soma.</param>
/// <param name="OutraForma">A forma não é dinheiro, PIX nem cartão (transferência, boleto, sem forma): "Outras formas" no RDO.</param>
public sealed record EntradaOuSaida(DateOnly Data, LancamentoDoDia Lancamento, Guid? AgendamentoId, string? LancadaOriginalmentePor = null, bool ForaDoBalcao = false,
    bool OutraForma = false);

/// <summary>
/// As entradas e saídas do balcão num período, numa regra só para a tela "Entradas e saídas" e o RDO (caixa simples, 26/11/2026):
/// <list type="bullet">
/// <item>Entrada: o recebimento do balcão (uma linha por forma, pela data do recebimento) e a primeira parcela recebida na venda do
/// pacote. A entrada estornada continua na lista, com a situação.</item>
/// <item>Estorno: no dia do movimento do estorno (o "devolver tudo" do balcão ou o estorno da forma por Contas a receber), com quem
/// estornou e o motivo; abate o que entrou. A devolução de parte (v106) também, no dia dela e na forma em que o dinheiro saiu.</item>
/// <item>Saída: o "Lançar saída" (a estornada pelo financeiro fica com a situação e não soma).</item>
/// </list>
/// Sem permissão aqui: quem chama confere.
/// </summary>
public static class LeituraDasEntradasESaidas
{
    public const string ObservacaoDaVendaDePacote = "Recebido na venda";

    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateOnly DiaNaClinica(DateTimeOffset quando) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quando, FusoDaClinica).DateTime);

    public static async Task<List<EntradaOuSaida>> DoPeriodoAsync(IDadosDoFinanceiro dados, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var linhas = new List<EntradaOuSaida>();
        var formas = (await dados.ListarAsync(dados.Ler<FormaDePagamento>().Select(f => new { f.Id, f.Tipo }), ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Tipo);
        var contasEmDinheiro = (await dados.ListarAsync(dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico).Select(c => c.Id), ct)
            .ConfigureAwait(false)).ToHashSet();
        FormaNoBalcao FormaDo(Guid? formaId, Guid contaId) => formaId is { } f && formas.TryGetValue(f, out var tipo) ? DoTipo(tipo)
            : contasEmDinheiro.Contains(contaId) ? FormaNoBalcao.Dinheiro : FormaNoBalcao.Pix;

        // 1. Os estornos das formas do balcão no período, pelo MOVIMENTO do estorno (v106: a regra é o dinheiro): o "devolver tudo" do
        // balcão e o estorno de uma forma feito por Contas a receber (antes, este não aparecia aqui nem no RDO). E as devoluções de parte.
        var estornosDasFormas = await dados.ListarAsync(dados.Ler<Movimento>().Where(m => m.Tipo == TipoDeMovimento.Estorno && m.EstornoDeId != null && m.Data >= de && m.Data <= ate)
            .Select(m => new { m.Id, Original = m.EstornoDeId!.Value, m.Data, m.Valor, m.RegistradoEm, m.RegistradoPorNome, m.MotivoDoEstorno }), ct).ConfigureAwait(false);
        var originais = estornosDasFormas.Select(e => e.Original).ToList();
        var formasEstornadas = originais.Count == 0 ? [] : await dados.ListarAsync(dados.Ler<RecebimentoNoBalcao>()
            .SelectMany(r => r.Partes, (r, x) => new { RecebimentoId = r.Id, x.MovimentoId, x.Forma }).Where(x => originais.Contains(x.MovimentoId)), ct).ConfigureAwait(false);
        var devolucoes = await dados.ListarAsync(dados.Ler<DevolucaoNoBalcao>().Where(d => d.Data >= de && d.Data <= ate), ct).ConfigureAwait(false);

        // 2. Os recebimentos do balcão do período e os de outros dias com estorno ou devolução no período.
        var deOutrosDias = formasEstornadas.Select(x => x.RecebimentoId).Concat(devolucoes.Select(d => d.RecebimentoId)).Distinct().ToList();
        var recebimentos = await dados.ListarAsync(dados.Ler<RecebimentoNoBalcao>().Where(r => (r.Data >= de && r.Data <= ate) || deOutrosDias.Contains(r.Id)), ct)
            .ConfigureAwait(false);

        // 3. A primeira parcela da venda de pacote, as saídas e, para o estorno da venda, o movimento do estorno.
        var movimentos = await dados.ListarAsync(dados.Ler<Movimento>().Where(m => m.Data >= de && m.Data <= ate && m.EstornoDeId == null
            && (m.Tipo == TipoDeMovimento.SaidaDoBalcao || (m.Tipo == TipoDeMovimento.Recebimento && m.Observacao == ObservacaoDaVendaDePacote))), ct).ConfigureAwait(false);
        var estornosDaVenda = await dados.ListarAsync(
            from e in dados.Ler<Movimento>()
            join o in dados.Ler<Movimento>() on e.EstornoDeId equals o.Id
            where e.Tipo == TipoDeMovimento.Estorno && e.Data >= de && e.Data <= ate && o.Tipo == TipoDeMovimento.Recebimento && o.Observacao == ObservacaoDaVendaDePacote
            select new { Estorno = e, Original = o }, ct).ConfigureAwait(false);

        var pacientes = recebimentos.Select(r => r.PacienteId)
            .Concat(movimentos.Concat(estornosDaVenda.Select(x => x.Original)).Where(m => m.ContraparteId != null).Select(m => m.ContraparteId!.Value));
        var nomes = await NomesParaChamarAsync(dados, pacientes, ct).ConfigureAwait(false);
        var categoriaIds = movimentos.Where(m => m.CategoriaId != null).Select(m => m.CategoriaId!.Value).Distinct().ToList();
        var categorias = categoriaIds.Count == 0
            ? []
            : (await dados.ListarAsync(dados.Ler<Categoria>().Where(c => categoriaIds.Contains(c.Id)).Select(c => new { c.Id, c.Codigo, c.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(c => c.Id, c => $"{c.Codigo} {c.Nome}");

        // v117 (Qualidade, LQ1): o comprovante que já teve parte devolvida (em qualquer dia) não oferece "Trocar a forma" (o motor recusa).
        var doPeriodo = recebimentos.Where(r => r.Data >= de && r.Data <= ate).Select(r => r.Id).ToList();
        var comParteDevolvida = doPeriodo.Count == 0 ? [] : (await dados.ListarAsync(dados.Ler<DevolucaoNoBalcao>().Where(d => doPeriodo.Contains(d.RecebimentoId))
            .GroupBy(d => d.RecebimentoId).Where(g => g.Sum(d => d.Valor) > 0).Select(g => g.Key), ct).ConfigureAwait(false)).ToHashSet(); // v118: desfeita não conta
        foreach (var r in recebimentos.Where(r => r.Data >= de && r.Data <= ate))
        {
            var situacao = r.Estornado ? SituacaoDoLancamento.Estornado : r.EstornoPedido ? SituacaoDoLancamento.EstornoPedido : SituacaoDoLancamento.Valido;
            var paciente = nomes.GetValueOrDefault(r.PacienteId);
            var divididoEm = r.Partes.Count > 1 ? r.Partes.Select(x => new ValorNaForma(x.Forma, x.Valor)).ToList() : null;
            foreach (var p in r.Partes)
            {
                linhas.Add(new EntradaOuSaida(r.Data, new LancamentoDoDia(r.Id, TipoDoLancamentoDoDia.Entrada, r.RecebidoEm, r.Referente, paciente, p.Forma, p.Valor,
                    r.RecebidoPorNome, situacao, r.Id, null, r.NumeroFormatado) { TeveParteDevolvida = comParteDevolvida.Contains(r.Id), DivididoEm = divididoEm }, r.AgendamentoId));
            }
        }

        var porId = recebimentos.ToDictionary(r => r.Id);
        foreach (var x in formasEstornadas)
        {
            var r = porId[x.RecebimentoId];
            var e = estornosDasFormas.First(e => e.Original == x.MovimentoId);
            linhas.Add(new EntradaOuSaida(e.Data, new LancamentoDoDia(r.Id, TipoDoLancamentoDoDia.Estorno, e.RegistradoEm, $"Devolução do comprovante {r.NumeroFormatado}: {r.Referente}",
                nomes.GetValueOrDefault(r.PacienteId), x.Forma, Math.Abs(e.Valor), e.RegistradoPorNome, SituacaoDoLancamento.Valido, r.Id, null, r.NumeroFormatado,
                e.MotivoDoEstorno ?? r.MotivoDoEstorno), r.AgendamentoId, r.RecebidoPorNome));
        }

        var movimentosDasDevolucoes = devolucoes.Select(d => d.MovimentoId).ToList();
        var desfeitas = movimentosDasDevolucoes.Count == 0 ? [] : (await dados.ListarAsync(dados.Ler<Movimento>().Where(m => movimentosDasDevolucoes.Contains(m.Id) && m.EstornadoPorId != null)
            .Select(m => m.Id), ct).ConfigureAwait(false)).ToHashSet();
        foreach (var d in devolucoes)
        {
            var r = porId[d.RecebimentoId];
            // v118 (A9): o registro negativo é o desfazer: volta a entrar. A devolução desfeita continua na lista, marcada.
            var oQue = d.Valor < 0 ? "Devolução desfeita" : "Devolução de parte";
            linhas.Add(new EntradaOuSaida(d.Data, new LancamentoDoDia(d.Id, TipoDoLancamentoDoDia.Estorno, d.FeitaEm, $"{oQue} do comprovante {r.NumeroFormatado}: {r.Referente}",
                nomes.GetValueOrDefault(r.PacienteId), d.Forma, d.Valor, d.FeitaPorNome, SituacaoDoLancamento.Valido, r.Id, null, r.NumeroFormatado, d.Motivo)
                { DevolucaoDesfeita = desfeitas.Contains(d.MovimentoId), PodeDesfazerDevolucao = d.Valor > 0 && !desfeitas.Contains(d.MovimentoId) },
                r.AgendamentoId, r.RecebidoPorNome));
        }

        foreach (var m in movimentos)
        {
            var forma = FormaDo(m.FormaDePagamentoId, m.ContaFinanceiraId);
            var situacao = m.EstornadoPorId is null ? SituacaoDoLancamento.Valido : SituacaoDoLancamento.Estornado;
            linhas.Add(new EntradaOuSaida(m.Data, m.Tipo == TipoDeMovimento.SaidaDoBalcao
                ? new LancamentoDoDia(m.Id, TipoDoLancamentoDoDia.Saida, m.RegistradoEm, m.Descricao, null, forma, -m.Valor, m.RegistradoPorNome, situacao, null,
                    m.CategoriaId is { } c ? categorias.GetValueOrDefault(c) : null, null, m.Descricao, m.RegistradoPorId, m.EstornadoPorId is null ? null : m.MotivoDoEstorno)
                : new LancamentoDoDia(m.Id, TipoDoLancamentoDoDia.Entrada, m.RegistradoEm, m.Descricao, m.ContraparteId is { } pac ? nomes.GetValueOrDefault(pac) : null,
                    forma, m.Valor, m.RegistradoPorNome, situacao, null, null, null), null));
        }

        foreach (var x in estornosDaVenda)
        {
            var o = x.Original;
            linhas.Add(new EntradaOuSaida(x.Estorno.Data, new LancamentoDoDia(x.Estorno.Id, TipoDoLancamentoDoDia.Estorno, x.Estorno.RegistradoEm, x.Estorno.Descricao,
                o.ContraparteId is { } pac ? nomes.GetValueOrDefault(pac) : null, FormaDo(o.FormaDePagamentoId, o.ContaFinanceiraId), o.Valor, x.Estorno.RegistradoPorNome,
                SituacaoDoLancamento.Valido, null, null, null, x.Estorno.MotivoDoEstorno), null, o.RegistradoPorNome));
        }

        return linhas;
    }

    /// <summary>O que entrou (líquido de estornos) e o que saiu, numa forma ou em todas: a conta do rodapé da tela e do RDO.</summary>
    public static (decimal Entrou, decimal Saiu) Totais(IEnumerable<LancamentoDoDia> linhas)
    {
        var lista = linhas.ToList();
        var entrou = lista.Where(l => l.Tipo == TipoDoLancamentoDoDia.Entrada).Sum(l => l.Valor) - lista.Where(l => l.Tipo == TipoDoLancamentoDoDia.Estorno).Sum(l => l.Valor);
        var saiu = lista.Where(l => l.Tipo == TipoDoLancamentoDoDia.Saida && l.Situacao != SituacaoDoLancamento.Estornado).Sum(l => l.Valor);
        return (entrou, saiu);
    }

    private static FormaNoBalcao DoTipo(TipoDeFormaDePagamento tipo) => tipo switch
    {
        TipoDeFormaDePagamento.Dinheiro => FormaNoBalcao.Dinheiro,
        TipoDeFormaDePagamento.CartaoDeDebito => FormaNoBalcao.CartaoDeDebito,
        TipoDeFormaDePagamento.CartaoDeCredito => FormaNoBalcao.CartaoDeCredito,
        _ => FormaNoBalcao.Pix,
    };

    private static async Task<Dictionary<Guid, string>> NomesParaChamarAsync(IDadosDoFinanceiro dados, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        var civis = await dados.ListarAsync(dados.Ler<Contraparte>().Where(c => lista.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var sociais = (await dados.ListarAsync(dados.Ler<Paciente>().Where(p => lista.Contains(p.Id)).Select(p => new { p.Id, p.NomeSocial }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.NomeSocial);
        return civis.ToDictionary(c => c.Id, c => Paciente.NomeParaChamar(c.Nome, sociais.GetValueOrDefault(c.Id)));
    }
}
