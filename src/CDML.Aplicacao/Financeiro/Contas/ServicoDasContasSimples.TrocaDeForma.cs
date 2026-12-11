using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Contas;

/// <summary>O que a tela precisa para trocar a forma de um recebimento. Com <see cref="Recusa"/>, só a frase é mostrada.</summary>
public sealed record TrocaNaConta(decimal Valor, string Atual, string? Recusa, IReadOnlyList<FormaParaEscolher> Opcoes)
{
    /// <summary>A recusa em que a saída é devolver e receber de novo (outro dia ou caixa já fechado).</summary>
    public bool PedeDevolucao => Recusa == ServicoDasContasSimples.SoODeHoje;
}

/// <summary>
/// v118: "Trocar a forma" em Contas a receber. Só o recebimento de hoje, com o caixa do dia aberto, para qualquer perfil; fora disso o
/// caminho é devolver e receber de novo. O recebimento do balcão passa pelo mesmo serviço da Recepção (comprovante, conta e trilha);
/// o que foi recebido por esta lista muda só a forma (aqui o dinheiro entra sempre na mesma conta, seja qual for a forma).
/// </summary>
public sealed partial class ServicoDasContasSimples
{
    public const string AcaoDaForma = "movimento.forma-trocada";

    public const string SoODeHoje = "A forma só se troca no recebimento de hoje, com o caixa aberto. Para este, devolva o recebimento e receba de novo na forma certa.";

    public const string Dividido = "Este pagamento foi dividido em mais de uma forma: corrija em Entradas e saídas, em \"Corrigir a divisão\".";

    public async Task<TrocaNaConta> FormasParaTrocarAsync(Guid movimentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.CorrigirFormaDePagamento);
        return (await AvaliarAsync(movimentoId, ct).ConfigureAwait(false)).Troca;
    }

    public async Task<Resultado> TrocarFormaAsync(Guid movimentoId, Guid? formaId, string? motivo, CancellationToken ct = default)
    {
        const string Permissao = PermissoesDoFinanceiro.CorrigirFormaDePagamento;
        if (!Usuario.Pode(Permissao)) return Resultado.Falha(FraseSemPermissao(Permissao), null, MotivoDaFalha.SemPermissao);
        var (troca, recebimento) = await AvaliarAsync(movimentoId, ct).ConfigureAwait(false);
        if (troca.Recusa is { } recusa) return Resultado.Falha(recusa, null);
        if (formaId is null || troca.Opcoes.All(o => o.Id != formaId)) return Resultado.Falha("Escolha a forma certa.", "forma");
        var porque = (motivo ?? string.Empty).Trim();
        if (porque.Length == 0) return Resultado.Falha("Diga o motivo da troca.", "motivo");
        if (porque.Length > 300) return Resultado.Falha("O motivo passa de 300 letras: resuma.", "motivo");

        var nova = await Dados.PrimeiroAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Id == formaId), ct).ConfigureAwait(false);
        if (recebimento is { } r)
        {
            return await balcao.TrocarFormaAsync(new TrocaDeForma(r.Id, r.Partes[0].Forma, NoBalcao(nova!.Tipo)!.Value, porque), ct).ConfigureAwait(false);
        }

        return await ExecutarAsync(Permissao, async () =>
        {
            var m = await ObterAsync(Dados.Consultar<Movimento>().Where(x => x.Id == movimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            // De novo, no lançamento que vai ser gravado: entre a tela e o clique ele pode ter sido devolvido ou o caixa, fechado.
            if (!m.Vivo) throw new RegraVioladaException("Este recebimento já foi devolvido: recarregue a lista.", "forma");
            if (m.Data != Hoje || (m.SessaoDeCaixaId is { } sessao
                && await Dados.ExisteAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == sessao && s.FechadaEm != null), ct).ConfigureAwait(false)))
            {
                throw new RegraVioladaException(SoODeHoje, "forma");
            }

            await ConferirPeriodoAsync(m.Data, "forma", ct).ConfigureAwait(false);
            m.CorrigirFormaEConta(m.ContaFinanceiraId, nova!.Id, m.SessaoDeCaixaId);
            Auditar(AcaoDaForma, nameof(Movimento), m.Id, $"Contas a receber: forma de pagamento trocada de {troca.Atual} para {nova.Nome} ({Moeda(troca.Valor)}), sem devolver nem receber de novo", porque);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Só lê: o que pode ser trocado e, quando é do balcão, o comprovante.</summary>
    private async Task<(TrocaNaConta Troca, RecebimentoNoBalcao? Recebimento)> AvaliarAsync(Guid movimentoId, CancellationToken ct)
    {
        static (TrocaNaConta, RecebimentoNoBalcao?) Nao(string frase, decimal valor = 0m, string atual = "—") => (new TrocaNaConta(valor, atual, frase, []), null);

        var m = await Dados.PrimeiroAsync(Dados.Ler<Movimento>().Where(x => x.Id == movimentoId), ct).ConfigureAwait(false);
        if (m is null || m.Tipo != TipoDeMovimento.Recebimento || !m.Vivo) return Nao("Este recebimento já foi devolvido: recarregue a lista.");

        var (_, ativas) = await ContasEFormasAtivasAsync(ct).ConfigureAwait(false);
        var atual = m.FormaDePagamentoId is { } id
            ? await Dados.PrimeiroAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Id == id).Select(f => f.Nome), ct).ConfigureAwait(false) ?? "Não informada"
            : "Não informada";
        var valor = Math.Abs(m.Valor);
        if (m.Data != Hoje) return Nao(SoODeHoje, valor, atual);

        var r = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(x => x.Partes.Any(p => p.MovimentoId == movimentoId)), ct).ConfigureAwait(false);
        if ((r?.SessaoDeCaixaId ?? m.SessaoDeCaixaId) is { } sessaoId
            && await Dados.ExisteAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == sessaoId && s.FechadaEm != null), ct).ConfigureAwait(false))
        {
            return Nao(SoODeHoje, valor, atual);
        }

        if (r is { Partes.Count: > 1 }) return Nao(Dividido, valor, atual);
        if (m.ParcelaId is { } parcela && await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(x => x.ParcelaId == parcela && x.Tipo == TipoDeMovimento.Estorno
                && x.EstornoDeId == null && x.EstornadoPorId == null && x.Observacao == Movimento.ObservacaoDaDevolucaoParcial), ct).ConfigureAwait(false))
        {
            return Nao("Esta conta já teve parte devolvida: a forma não pode mais ser trocada.", valor, atual);
        }

        try { m.ConferirCorrecaoDeForma(); }
        catch (RegraVioladaException e) { return Nao(e.Message, valor, atual); }

        // No balcão há quatro formas, uma por tipo. Recebido pela lista numa gaveta, só a devolução tira o dinheiro de lá.
        IEnumerable<FormaAtiva> opcoes = ativas.Where(f => f.Id != m.FormaDePagamentoId);
        if (r is not null) opcoes = opcoes.Where(f => NoBalcao(f.Tipo) is { } b && b != r.Partes[0].Forma).DistinctBy(f => f.Tipo);
        else if (m.SessaoDeCaixaId is not null) opcoes = opcoes.Where(f => f.Tipo == TipoDeFormaDePagamento.Dinheiro);
        var lista = opcoes.OrderBy(f => f.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
            .Select(f => new FormaParaEscolher(f.Id, f.Nome)).ToList();
        return lista.Count == 0 ? Nao(SoODeHoje, valor, atual) : (new TrocaNaConta(valor, atual, null, lista), r);
    }

    private static FormaNoBalcao? NoBalcao(TipoDeFormaDePagamento tipo) => tipo switch
    {
        TipoDeFormaDePagamento.Dinheiro => FormaNoBalcao.Dinheiro,
        TipoDeFormaDePagamento.Pix => FormaNoBalcao.Pix,
        TipoDeFormaDePagamento.CartaoDeDebito => FormaNoBalcao.CartaoDeDebito,
        TipoDeFormaDePagamento.CartaoDeCredito => FormaNoBalcao.CartaoDeCredito,
        _ => null,
    };
}
