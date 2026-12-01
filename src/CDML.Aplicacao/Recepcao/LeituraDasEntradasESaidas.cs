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
/// <item>Estorno: no dia em que o financeiro estornou (horário de Brasília), com quem estornou e o motivo; abate o que entrou.</item>
/// <item>Saída: o "Lançar saída" (a estornada pelo financeiro fica com a situação e não soma).</item>
/// </list>
/// Sem permissão aqui: quem chama confere.
/// </summary>
public static class LeituraDasEntradasESaidas
{
    public const string ObservacaoDaVendaDePacote = "Recebido na venda";

    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateOnly DiaNaClinica(DateTimeOffset quando) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quando, FusoDaClinica).DateTime);

    private static DateTimeOffset InicioDoDia(DateOnly dia)
    {
        var meiaNoite = dia.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(meiaNoite, FusoDaClinica.GetUtcOffset(meiaNoite));
    }

    public static async Task<List<EntradaOuSaida>> DoPeriodoAsync(IDadosDoFinanceiro dados, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var linhas = new List<EntradaOuSaida>();
        var formas = (await dados.ListarAsync(dados.Ler<FormaDePagamento>().Select(f => new { f.Id, f.Tipo }), ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Tipo);
        var contasEmDinheiro = (await dados.ListarAsync(dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico).Select(c => c.Id), ct)
            .ConfigureAwait(false)).ToHashSet();
        FormaNoBalcao FormaDo(Guid? formaId, Guid contaId) => formaId is { } f && formas.TryGetValue(f, out var tipo) ? DoTipo(tipo)
            : contasEmDinheiro.Contains(contaId) ? FormaNoBalcao.Dinheiro : FormaNoBalcao.Pix;

        // 1. Os recebimentos do balcão do período e os estornados no período (de qualquer dia).
        var desde = InicioDoDia(de);
        var antesDe = InicioDoDia(ate.AddDays(1));
        var recebimentos = await dados.ListarAsync(dados.Ler<RecebimentoNoBalcao>()
            .Where(r => (r.Data >= de && r.Data <= ate) || (r.EstornadoEm != null && r.EstornadoEm >= desde && r.EstornadoEm < antesDe)), ct).ConfigureAwait(false);

        // 2. A primeira parcela da venda de pacote, as saídas e, para o estorno da venda, o movimento do estorno.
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

        foreach (var r in recebimentos)
        {
            var situacao = r.Estornado ? SituacaoDoLancamento.Estornado : r.EstornoPedido ? SituacaoDoLancamento.EstornoPedido : SituacaoDoLancamento.Valido;
            var paciente = nomes.GetValueOrDefault(r.PacienteId);
            foreach (var p in r.Partes)
            {
                if (r.Data >= de && r.Data <= ate)
                {
                    linhas.Add(new EntradaOuSaida(r.Data, new LancamentoDoDia(r.Id, TipoDoLancamentoDoDia.Entrada, r.RecebidoEm, r.Referente, paciente, p.Forma, p.Valor,
                        r.RecebidoPorNome, situacao, r.Id, null, r.NumeroFormatado), r.AgendamentoId));
                }

                if (r.EstornadoEm is { } em && DiaNaClinica(em) is var dia && dia >= de && dia <= ate)
                {
                    linhas.Add(new EntradaOuSaida(dia, new LancamentoDoDia(r.Id, TipoDoLancamentoDoDia.Estorno, em, $"Devolução do comprovante {r.NumeroFormatado}: {r.Referente}",
                        paciente, p.Forma, p.Valor, r.EstornadoPorNome ?? "Financeiro", SituacaoDoLancamento.Valido, r.Id, null, r.NumeroFormatado, r.MotivoDoEstorno),
                        r.AgendamentoId, r.RecebidoPorNome));
                }
            }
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
