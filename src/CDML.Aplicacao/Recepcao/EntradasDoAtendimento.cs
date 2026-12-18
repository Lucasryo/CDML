using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v122 (R2-1): o dinheiro que entrou, ligado ao atendimento, numa leitura só para o RDO, os Indicadores do particular e a
/// Produção da Gestão. Antes, só o RDO somava o que foi recebido fora do balcão (a conta do atendimento baixada pelo Financeiro);
/// os outros somavam só o balcão e o mesmo profissional tinha dois "Recebido". Sem permissão aqui: quem chama confere.
/// </summary>
public static class EntradasDoAtendimento
{
    /// <summary>As entradas e os estornos do balcão e de fora do balcão no período, cada um com o atendimento, quando há.</summary>
    public static async Task<List<EntradaOuSaida>> DoPeriodoAsync(IDadosDoFinanceiro dados, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var linhas = await LeituraDasEntradasESaidas.DoPeriodoAsync(dados, de, ate, ct).ConfigureAwait(false);
        linhas.AddRange(await ForaDoBalcaoAsync(dados, de, ate, ct).ConfigureAwait(false));
        return linhas.Where(l => l.Lancamento.Tipo is TipoDoLancamentoDoDia.Entrada or TipoDoLancamentoDoDia.Estorno).ToList();
    }

    /// <summary>O valor com sinal: o estorno abate o que entrou (a conta do "Recebido" do RDO).</summary>
    public static decimal Sinal(EntradaOuSaida l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return l.Lancamento.Tipo == TipoDoLancamentoDoDia.Estorno ? -l.Lancamento.Valor : l.Lancamento.Valor;
    }

    /// <summary>
    /// As entradas que não passaram pelo balcão (Chefe, 26/11/2026: o Recebido do RDO é TODA entrada): a regra única do "Entrou"
    /// (<c>BaseDeLeitura.EntrouNoPeriodo</c>) menos o que já é do balcão (as partes dos recebimentos e a venda de pacote, e os
    /// estornos deles). O atendimento vem da conta do atendimento (chave "atendimento:"), quando houver.
    /// </summary>
    public static async Task<List<EntradaOuSaida>> ForaDoBalcaoAsync(IDadosDoFinanceiro dados, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var candidatos = await dados.ListarAsync(BaseDeLeitura.EntrouNoPeriodo(dados.Ler<Movimento>(), de, ate)
            .Select(m => new { m.Id, m.Data, m.Valor, m.Tipo, m.EstornoDeId, m.FormaDePagamentoId, m.TituloId, m.RegistradoEm, m.RegistradoPorNome, m.Descricao, m.Observacao, m.MotivoDoEstorno }),
            ct).ConfigureAwait(false);
        if (candidatos.Count == 0) return [];
        var referidos = candidatos.Select(m => m.Id).Concat(candidatos.Where(m => m.EstornoDeId != null).Select(m => m.EstornoDeId!.Value)).Distinct().ToList();
        var doBalcao = (await dados.ListarAsync(dados.Ler<RecebimentoNoBalcao>().SelectMany(r => r.Partes).Where(x => referidos.Contains(x.MovimentoId)).Select(x => x.MovimentoId), ct)
            .ConfigureAwait(false)).ToHashSet();
        doBalcao.UnionWith(await dados.ListarAsync(dados.Ler<Movimento>().Where(m => referidos.Contains(m.Id)
                && (m.Observacao == LeituraDasEntradasESaidas.ObservacaoDaVendaDePacote || (m.Observacao != null && m.Observacao.StartsWith(Movimento.PrefixoDoAjusteDeForma))))
            .Select(m => m.Id), ct).ConfigureAwait(false));
        // v106: a devolução de parte do comprovante é do balcão (a leitura das entradas e saídas já a abate, na forma em que saiu).
        doBalcao.UnionWith(await dados.ListarAsync(dados.Ler<DevolucaoNoBalcao>().Where(d => referidos.Contains(d.MovimentoId)).Select(d => d.MovimentoId), ct).ConfigureAwait(false));
        var fora = candidatos.Where(m => !doBalcao.Contains(m.Id) && !(m.EstornoDeId is { } o && doBalcao.Contains(o))).ToList();
        if (fora.Count == 0) return [];

        var formas = (await dados.ListarAsync(dados.Ler<CDML.Dominio.Cadastros.FormaDePagamento>().Select(f => new { f.Id, f.Tipo }), ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Tipo);
        var titulos = fora.Where(m => m.TituloId != null).Select(m => m.TituloId!.Value).Distinct().ToList();
        var chaves = (await dados.ListarAsync(dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id) && t.ChaveDeOrigem != null).Select(t => new { t.Id, t.ChaveDeOrigem }), ct)
            .ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.ChaveDeOrigem!);
        const string Prefixo = "atendimento:";
        Guid? AtendimentoDo(Guid? tituloId)
        {
            if (tituloId is not { } t || !chaves.TryGetValue(t, out var chave) || !chave.StartsWith(Prefixo, StringComparison.Ordinal)) return null;
            // A conta do extra ("atendimento:{id}:extra") também é do atendimento (v106: antes caía em "sem atendimento").
            var id = chave[Prefixo.Length..].Split(':')[0];
            return Guid.TryParseExact(id, "N", out var atendimento) ? atendimento : null;
        }

        return fora.Select(m =>
        {
            var tipo = m.FormaDePagamentoId is { } f && formas.TryGetValue(f, out var t) ? t : (CDML.Dominio.Cadastros.TipoDeFormaDePagamento?)null;
            FormaNoBalcao? forma = tipo switch
            {
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Dinheiro => FormaNoBalcao.Dinheiro,
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Pix => FormaNoBalcao.Pix,
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeDebito => FormaNoBalcao.CartaoDeDebito,
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeCredito => FormaNoBalcao.CartaoDeCredito,
                _ => null,
            };
            var estorno = m.Valor < 0;
            var lancamento = new LancamentoDoDia(m.Id, estorno ? TipoDoLancamentoDoDia.Estorno : TipoDoLancamentoDoDia.Entrada, m.RegistradoEm, m.Descricao, null,
                forma ?? FormaNoBalcao.Pix, Math.Abs(m.Valor), m.RegistradoPorNome, SituacaoDoLancamento.Valido, null, null, null, estorno ? m.MotivoDoEstorno : null);
            return new EntradaOuSaida(m.Data, lancamento, AtendimentoDo(m.TituloId), null, ForaDoBalcao: true, OutraForma: forma is null);
        }).ToList();
    }
}
