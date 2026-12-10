using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>A divisão de um comprovante como está, o que cada forma permite e por que não se corrige (quando não).</summary>
public sealed record DivisaoDoRecebimento(
    Guid RecebimentoId, string Numero, decimal Total, IReadOnlyList<ValorNaForma> Partes, DateOnly Data, bool CaixaFechado,
    IReadOnlyList<FormaDisponivel> Formas, string? Impedimento);

/// <summary>O pedido: o que a pessoa VIU (se mudou no meio, recusa), o que é certo e o motivo.</summary>
public sealed record DivisaoCorrigida(Guid RecebimentoId, IReadOnlyList<ValorNaForma> Vista, IReadOnlyList<ValorNaForma> Certa, string? Motivo);

/// <summary>
/// v118 (dono): corrigir a divisão do pagamento, num salvamento só. Com o dia aberto, o mesmo valor em outra forma só muda o
/// lançamento de conta (como a troca de forma); valor que muda é anulado e refeito, marcado como ajuste. Com o caixa do dia já
/// fechado e dinheiro na correção, o fechamento não se mexe: tudo o que muda é anulado e refeito com a data de hoje (v114).
/// O total, o comprovante, o desconto e a conta do atendimento ficam. Recusa: sem motivo, total diferente, comprovante devolvido
/// (inteiro ou em parte), lançamento conciliado, mês fechado, forma desativada ou sem conta, e divisão que mudou no meio.
/// </summary>
public sealed partial class ServicoDoBalcao
{
    public async Task<DivisaoDoRecebimento?> DivisaoAsync(Guid recebimentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.CorrigirFormaDePagamento);
        var r = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(x => x.Id == recebimentoId), ct).ConfigureAwait(false);
        if (r is null) return null;
        var devolvido = await DevolvidoDoRecebimentoAsync(r.Id, ct).ConfigureAwait(false);
        var sessao = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == r.SessaoDeCaixaId), ct).ConfigureAwait(false);
        var desativadas = await FormasDesativadasAsync(ct).ConfigureAwait(false);
        var impedimento = await ForaDoAlcanceAsync(r, ct).ConfigureAwait(false) ? QuemCorrigeAForma.SoODeHoje
            : r.Estornado ? "Este comprovante foi devolvido inteiro: não há o que corrigir."
            : devolvido > 0m ? "Este comprovante já teve parte devolvida: a divisão não pode mais ser corrigida." : null;
        return new DivisaoDoRecebimento(r.Id, r.NumeroFormatado, r.Total, r.Partes.Select(p => new ValorNaForma(p.Forma, p.Valor)).ToList(), r.Data,
            sessao is { Aberta: false }, Enum.GetValues<FormaNoBalcao>().Select(f => Disponibilidade(f, desativadas)).ToList(), impedimento);
    }

    public Task<Resultado> CorrigirDivisaoAsync(DivisaoCorrigida pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.CorrigirFormaDePagamento, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            var motivo = (pedido.Motivo ?? string.Empty).Trim();
            if (motivo.Length == 0) throw new RegraVioladaException("Diga o motivo da correção.", "motivo");
            if (motivo.Length > RegrasDoBalcao.MotivoMaximo) throw new RegraVioladaException($"O motivo tem até {RegrasDoBalcao.MotivoMaximo} caracteres.", "motivo");
            // A sessão do dia nasce antes de qualquer leitura: criá-la grava e recomeça o rastreio.
            if (pedido.Vista.Concat(pedido.Certa).Any(x => x.Forma == FormaNoBalcao.Dinheiro)) await GarantirPadroesAsync(gaveta: true, ct).ConfigureAwait(false);
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == pedido.RecebimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct)
                .ConfigureAwait(false);
            if (await ForaDoAlcanceAsync(r, ct).ConfigureAwait(false)) throw new RegraVioladaException(QuemCorrigeAForma.SoODeHoje, "divisao");
            if (await DevolvidoDoRecebimentoAsync(r.Id, ct).ConfigureAwait(false) > 0m)
            {
                throw new RegraVioladaException("Este comprovante já teve parte devolvida: a divisão não pode mais ser corrigida.", "divisao");
            }

            var antes = r.Partes.Select(p => new ValorNaForma(p.Forma, p.Valor)).ToList();
            if (!antes.OrderBy(x => x.Forma).SequenceEqual(pedido.Vista.OrderBy(x => x.Forma)))
            {
                throw new RegraVioladaException("A divisão deste comprovante mudou enquanto a tela estava aberta: feche e abra de novo.", "divisao");
            }

            var plano = r.PlanejarDivisao(pedido.Certa);
            await AplicarDivisaoAsync(r, plano, motivo, antes, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private sealed record Destino(Guid ContaId, Guid Forma, Guid? SessaoId);

    private sealed record Nova(ParteDoRecebimento? Parte, FormaNoBalcao Forma, decimal Valor, decimal Desconto, Guid ParcelaId, Destino Destino);

    private async Task AplicarDivisaoAsync(RecebimentoNoBalcao r, CorrecaoDaDivisao plano, string motivo, List<ValorNaForma> antes, CancellationToken ct)
    {
        // Tudo se confere ANTES de mudar qualquer coisa: os lançamentos, o mês, o caixa e o destino de cada forma.
        var tocadas = plano.Mudam.Select(m => m.Parte).Concat(plano.Ajustam.Select(a => a.Parte)).Concat(plano.Saem).ToList();
        var ids = tocadas.Select(p => p.MovimentoId).ToList();
        var movimentos = (await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => ids.Contains(m.Id)), ct).ConfigureAwait(false)).ToDictionary(m => m.Id);
        if (movimentos.Count != ids.Count) throw new RegraVioladaException("O lançamento deste recebimento não foi encontrado.", "divisao");
        foreach (var m in movimentos.Values)
        {
            m.ConferirCorrecaoDeForma();
            await ConferirPeriodoAsync(m.Data, "divisao", ct).ConfigureAwait(false);
        }

        var comDinheiro = tocadas.Any(p => p.Forma == FormaNoBalcao.Dinheiro) || plano.Mudam.Any(m => m.Para == FormaNoBalcao.Dinheiro)
            || plano.Entram.Any(e => e.Forma == FormaNoBalcao.Dinheiro);
        SessaoDeCaixa? sessao = null;
        if (comDinheiro)
        {
            sessao = await ObterAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == r.SessaoDeCaixaId), "O dia deste recebimento não foi encontrado.", "divisao", ct).ConfigureAwait(false);
        }

        var fechado = sessao is { Aberta: false };
        var data = fechado ? Hoje : r.Data;
        await ConferirPeriodoAsync(data, "divisao", ct).ConfigureAwait(false);

        var desativadas = await FormasDesativadasAsync(ct).ConfigureAwait(false);
        var cadastradas = await FormasCadastradasAsync(ct).ConfigureAwait(false);
        var config = await LeiturasDaClinica.BalcaoAsync(Dados, ct).ConfigureAwait(false);
        SessaoDeCaixa? gaveta = null;
        if (comDinheiro)
        {
            gaveta = !fechado ? sessao! : await SessaoDoDiaAsync(ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("O caixa de hoje já foi fechado (ou a gaveta está desativada): corrija amanhã ou reabra o caixa de hoje.", "divisao");
        }

        // Para onde vai o dinheiro de uma forma. recebeMais: a forma passa a receber dinheiro (precisa estar ligada).
        async Task<Destino> DestinoDaAsync(FormaNoBalcao forma, bool recebeMais, Movimento? atual)
        {
            if (recebeMais && Disponibilidade(forma, desativadas) is { Disponivel: false } sem) throw new RegraVioladaException(sem.Motivo!, "divisao");
            if (!cadastradas.TryGetValue(TipoDaForma(forma), out var formaId))
            {
                throw new RegraVioladaException($"A forma {RegrasDoBalcao.Nome(forma)} não está cadastrada: cadastre em Configuração › Cadastros › Formas de pagamento.", "divisao");
            }

            var contaId = forma == FormaNoBalcao.Dinheiro ? gaveta!.ContaFinanceiraId
                : atual?.ContaFinanceiraId ?? (forma == FormaNoBalcao.Pix
                    ? config?.ContaDoPixId ?? throw new RegraVioladaException("A conta do PIX não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "divisao")
                    : config?.ContaDosCartoesId ?? throw new RegraVioladaException("A conta dos cartões não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "divisao"));
            var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(x => x.Id == contaId), "A conta da forma não foi encontrada.", "divisao", ct).ConfigureAwait(false);
            conta.ConferirMovimento(data);
            return new Destino(contaId, formaId, forma == FormaNoBalcao.Dinheiro ? gaveta!.Id : null);
        }

        var mover = new List<(Movimento Movimento, Destino Destino)>();
        var novas = new List<Nova>();
        var anular = new List<(Movimento Movimento, Guid? SessaoId)>();
        foreach (var (parte, para) in plano.Mudam)
        {
            var m = movimentos[parte.MovimentoId];
            var destino = await DestinoDaAsync(para, true, null).ConfigureAwait(false);
            if (!fechado)
            {
                mover.Add((m, destino));
                continue;
            }

            anular.Add((m, null));
            novas.Add(new Nova(parte, para, parte.Valor, m.Desconto, m.ParcelaId!.Value, destino));
        }

        // O desconto do que é anulado vai no primeiro lançamento novo: o total descontado da conta não muda.
        var desconto = plano.Ajustam.Select(a => a.Parte).Concat(plano.Saem).Sum(p => movimentos[p.MovimentoId].Desconto);
        foreach (var (parte, valor) in plano.Ajustam)
        {
            var m = movimentos[parte.MovimentoId];
            // A mesma forma fica na conta em que o dinheiro está; só a gaveta muda quando o dia já fechou.
            var destino = await DestinoDaAsync(parte.Forma, valor > parte.Valor, m).ConfigureAwait(false);
            anular.Add((m, null));
            novas.Add(new Nova(parte, parte.Forma, valor, desconto, m.ParcelaId!.Value, destino));
            desconto = 0m;
        }

        foreach (var parte in plano.Saem) anular.Add((movimentos[parte.MovimentoId], null));
        foreach (var entra in plano.Entram)
        {
            var destino = await DestinoDaAsync(entra.Forma, true, null).ConfigureAwait(false);
            novas.Add(new Nova(null, entra.Forma, entra.Valor, desconto, anular[0].Movimento.ParcelaId!.Value, destino));
            desconto = 0m;
        }

        // A anulação em dinheiro precisa de gaveta aberta: a do próprio dia, ou a de hoje quando aquele já fechou.
        for (var i = 0; i < anular.Count; i++)
        {
            var original = anular[i].Movimento;
            var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(x => x.Id == original.ContaFinanceiraId), "Conta do lançamento não encontrada.", "divisao", ct).ConfigureAwait(false);
            if (conta.Tipo != TipoDeContaFinanceira.CaixaFisico) conta.ConferirMovimento(data);
            else if (!fechado) anular[i] = (original, original.SessaoDeCaixaId);
            else anular[i] = (original, (await PrepararMovimentoAsync(conta.Id, Hoje, ct, "divisao").ConfigureAwait(false)).Item2);
        }

        var refeitos = new Dictionary<ParteDoRecebimento, Guid>();
        var entram = new List<(ValorNaForma, Guid)>();
        if (anular.Count > 0)
        {
            var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Id == r.TituloId), "Conta do recebimento não encontrada.", "divisao", ct).ConfigureAwait(false);
            var marca = fechado ? Movimento.ObservacaoDoAjusteDeForma : Movimento.ObservacaoDaCorrecaoDaDivisao;
            foreach (var (original, sessaoId) in anular)
            {
                var anulacao = titulo.EstornarBaixa(original, "Correção da divisão do pagamento: " + motivo, data, sessaoId, Autor, Agora);
                original.MarcarComoAjusteDeForma(marca);
                anulacao.MarcarComoAjusteDeForma(marca);
                Dados.Adicionar(anulacao);
            }

            foreach (var n in novas)
            {
                var novo = titulo.Baixar(new DadosDaBaixa(n.ParcelaId, n.Destino.ContaId, data, n.Valor + n.Desconto, 0m, 0m, n.Desconto, n.Destino.Forma, null,
                    n.Destino.SessaoId, null, marca), null, Autor, Agora);
                Dados.Adicionar(novo);
                if (n.Parte is { } parte) refeitos[parte] = novo.Id;
                else entram.Add((new ValorNaForma(n.Forma, n.Valor), novo.Id));
            }
        }

        foreach (var (movimento, destino) in mover) movimento.CorrigirFormaEConta(destino.ContaId, destino.Forma, destino.SessaoId);
        r.CorrigirDivisao(plano, refeitos, entram);

        static string Texto(IEnumerable<ValorNaForma> partes) =>
            string.Join(" + ", partes.OrderBy(p => p.Forma).Select(p => $"{RegrasDoBalcao.Nome(p.Forma)} {Moeda(p.Valor)}"));
        Auditar(AcaoDaDivisao, nameof(RecebimentoNoBalcao), r.Id,
            $"Comprovante {r.NumeroFormatado}: divisão corrigida, total {Moeda(r.Total)}. Antes: {Texto(antes)}. Depois: {Texto(r.Partes.Select(p => new ValorNaForma(p.Forma, p.Valor)))}"
            + (fechado ? $"; caixa de {r.Data:dd/MM/yyyy} já fechado: ajuste lançado em {Hoje:dd/MM/yyyy}" : string.Empty),
            motivo);
    }
}
