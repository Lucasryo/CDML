using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// A conta aberta que a linha paga (para não lançar a mesma despesa duas vezes) e o desfazer, numa tela só,
/// do que a própria conferência lançou.
/// </summary>
public sealed partial class ServicoDeConciliacao
{
    private const string AcaoLancada = "conciliacao.lancada";
    private const string AcaoConfirmada = "conciliacao.confirmada";
    private const int ContasPorLinha = 3;

    public Task<Resultado> DesfazerOLancamentoAsync(Guid linhaId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            Exigir(PermissoesDoFinanceiro.Estornar);
            if (string.IsNullOrWhiteSpace(motivo))
            {
                throw new RegraVioladaException("Diga o motivo: ele fica na trilha.", "motivo");
            }

            var linha = await ObterAsync(Dados.Consultar<LinhaDoExtrato>().Where(l => l.Id == linhaId), "Linha do extrato não encontrada.", null, ct).ConfigureAwait(false);
            var nascidas = await NascidasDasLinhasAsync([linhaId], ct).ConfigureAwait(false);
            if (linha.Situacao != SituacaoDaLinhaDoExtrato.Conciliada || !nascidas.ContainsKey(linhaId))
            {
                throw new RegraVioladaException("Nada foi lançado por esta linha: use Desfazer para soltar o par.", "linha");
            }

            var movimento = (await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => m.LinhaDoExtratoId == linhaId), ct).ConfigureAwait(false)).Single();
            movimento.DesfazerConciliacao();
            linha.Reabrir();

            // Na data do próprio lançamento: o saldo do dia volta ao que era (mês fechado recusa, com a frase).
            await movimentos.PrepararEstornoAsync(movimento, motivo, movimento.Data, ct).ConfigureAwait(false);
            if (movimento.TituloId is { } tituloId)
            {
                var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == tituloId), "Conta do movimento não encontrada.", null, ct).ConfigureAwait(false);
                if (titulo.Origem == OrigemDoTitulo.Conciliacao)
                {
                    titulo.Cancelar(motivo, Autor, Agora);
                    Auditar("titulo.cancelado", nameof(Titulo), titulo.Id, $"Conta cancelada ao desfazer o lançamento do extrato: {titulo.Descricao}, {Moeda(titulo.ValorTotal)}", motivo);
                }
            }

            Auditar("conciliacao.desfeita", nameof(LinhaDoExtrato), linha.Id, $"Lançamento do extrato desfeito: {linha.Descricao}, {Moeda(linha.Valor)} em {linha.Data:dd/MM/yyyy}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>Das linhas conferidas, as que a própria conferência lançou (a última resolução na trilha foi "lançada").</summary>
    private async Task<Dictionary<Guid, LancadoPelaLinha>> NascidasDasLinhasAsync(IReadOnlyList<Guid> linhaIds, CancellationToken ct)
    {
        if (linhaIds.Count == 0)
        {
            return [];
        }

        var trilha = await Dados.ListarAsync(
            Dados.Ler<RegistroDeAuditoria>()
                .Where(r => (r.Acao == AcaoLancada || r.Acao == AcaoConfirmada) && r.EntidadeId != null && linhaIds.Contains(r.EntidadeId.Value))
                .Select(r => new { Linha = r.EntidadeId!.Value, r.Acao, r.Momento }),
            ct).ConfigureAwait(false);
        var lancadas = trilha.GroupBy(r => r.Linha).Where(g => g.OrderByDescending(r => r.Momento).First().Acao == AcaoLancada).Select(g => (Guid?)g.Key).ToList();
        var movimentosDasLinhas = await Dados.ListarAsync(
            Dados.Ler<Movimento>().Where(m => lancadas.Contains(m.LinhaDoExtratoId))
                .Select(m => new
                {
                    Linha = m.LinhaDoExtratoId!.Value,
                    m.Descricao,
                    m.TransferenciaId,
                    m.TituloId,
                    Titulo = Dados.Ler<Titulo>().Where(t => t.Id == m.TituloId).Select(t => t.Descricao).FirstOrDefault(),
                    Origem = Dados.Ler<Titulo>().Where(t => t.Id == m.TituloId).Select(t => (OrigemDoTitulo?)t.Origem).FirstOrDefault(),
                }),
            ct).ConfigureAwait(false);
        return movimentosDasLinhas.GroupBy(m => m.Linha).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g =>
        {
            var m = g.First();
            var criou = m.TransferenciaId is not null ? OQueALinhaCriou.Transferencia
                : m.TituloId is null ? OQueALinhaCriou.Tarifa
                : m.Origem == OrigemDoTitulo.Conciliacao ? OQueALinhaCriou.Lancamento : OQueALinhaCriou.BaixaDeConta;
            return new LancadoPelaLinha(criou, m.Titulo ?? m.Descricao);
        });
    }

    /// <summary>Contas em aberto com o saldo igual ao valor da linha e vencimento perto da data dela. Uma leitura para todas as linhas.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<ContaAbertaDaLinha>>> ContasAbertasDasLinhasAsync(IReadOnlyList<LinhaDoExtrato> linhas, int tolerancia, CancellationToken ct)
    {
        if (linhas.Count == 0)
        {
            return [];
        }

        var valores = linhas.Select(l => Math.Abs(l.Valor)).Distinct().ToList();
        var de = linhas.Min(l => l.Data).AddDays(-tolerancia);
        var ate = linhas.Max(l => l.Data).AddDays(tolerancia);
        var abertas = await Dados.ListarAsync(
            Dados.Ler<Titulo>().Where(t => t.CanceladoEm == null)
                .SelectMany(
                    t => t.Parcelas.Where(p => p.RecusadaEm == null && valores.Contains(p.Valor - p.ValorBaixado)
                        && ((p.Vencimento >= de && p.Vencimento <= ate) || (p.VencimentoOriginal >= de && p.VencimentoOriginal <= ate))),
                    (t, p) => new
                    {
                        ParcelaId = p.Id,
                        t.Natureza,
                        t.Descricao,
                        Contraparte = Dados.Ler<Contraparte>().Where(c => c.Id == t.ContraparteId).Select(c => c.Nome).FirstOrDefault(),
                        p.Vencimento,
                        p.VencimentoOriginal,
                        Saldo = p.Valor - p.ValorBaixado,
                    }),
            ct).ConfigureAwait(false);

        var resultado = new Dictionary<Guid, IReadOnlyList<ContaAbertaDaLinha>>();
        foreach (var l in linhas)
        {
            var natureza = l.Valor > 0 ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar;
            var daLinha = abertas.Where(c => c.Natureza == natureza && c.Saldo == Math.Abs(l.Valor))
                .Select(c => (Conta: c, Dias: Math.Min(Math.Abs(c.Vencimento.DayNumber - l.Data.DayNumber), Math.Abs(c.VencimentoOriginal.DayNumber - l.Data.DayNumber))))
                .Where(x => x.Dias <= tolerancia)
                .OrderBy(x => x.Dias).ThenBy(x => x.Conta.Descricao, StringComparer.Ordinal)
                .Take(ContasPorLinha)
                .Select(x => new ContaAbertaDaLinha(x.Conta.ParcelaId, x.Conta.Descricao, x.Conta.Contraparte, x.Conta.Vencimento))
                .ToList();
            if (daLinha.Count > 0)
            {
                resultado[l.Id] = daLinha;
            }
        }

        return resultado;
    }
}
