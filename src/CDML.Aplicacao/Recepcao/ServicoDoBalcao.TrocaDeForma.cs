using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>A troca pedida: o comprovante, a forma lançada, a forma certa e o motivo (obrigatório).</summary>
public sealed record TrocaDeForma(Guid RecebimentoId, FormaNoBalcao De, FormaNoBalcao Para, string? Motivo);

/// <summary>
/// v112 (dono: ação sem volta do financeiro, item 1): a forma de pagamento foi lançada errada (PIX que era cartão, dinheiro que
/// era PIX). Antes, só devolvendo o comprovante inteiro e recebendo de novo. Agora troca-se a forma: num salvamento só, a parte do
/// comprovante muda de forma, o lançamento dela passa para a conta da forma nova (a gaveta do dia do recebimento, a conta do PIX ou
/// a dos cartões) e a trilha guarda quem, quando, de qual forma para qual e o motivo. O valor, o comprovante, a conta do
/// atendimento e o repasse não mudam (o repasse não depende da forma). Recusa: sem motivo, a mesma forma, comprovante devolvido
/// (inteiro ou em parte), dinheiro de caixa já fechado, comprovante dividido que já tem a forma de destino, lançamento conciliado com o extrato, mês fechado e
/// forma desativada. Para o cartão de crédito, a troca grava 1 parcela.
/// </summary>
public sealed partial class ServicoDoBalcao
{
    public Task<Resultado> TrocarFormaAsync(TrocaDeForma t, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.CorrigirFormaDePagamento, async () =>
        {
            ArgumentNullException.ThrowIfNull(t);
            var motivo = (t.Motivo ?? string.Empty).Trim();
            if (motivo.Length == 0) throw new RegraVioladaException("Diga o motivo da troca.", "motivo");
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == t.RecebimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct)
                .ConfigureAwait(false);
            if (await DevolvidoDoRecebimentoAsync(r.Id, ct).ConfigureAwait(false) > 0m)
            {
                throw new RegraVioladaException("Este comprovante já teve parte devolvida: a forma não pode mais ser trocada.", "forma");
            }

            // Tudo se confere ANTES de mudar qualquer coisa (revisão da Qualidade): o comprovante, o lançamento e o mês.
            var parte = r.ParteParaTrocarForma(t.De, t.Para);
            var movimento = await ObterAsync(Dados.Consultar<Movimento>().Where(m => m.Id == parte.MovimentoId), "O lançamento deste recebimento não foi encontrado.", "forma", ct)
                .ConfigureAwait(false);
            movimento.ConferirCorrecaoDeForma();
            await ConferirPeriodoAsync(movimento.Data, "forma", ct).ConfigureAwait(false);
            var disponivel = Disponibilidade(t.Para, await FormasDesativadasAsync(ct).ConfigureAwait(false));
            if (!disponivel.Disponivel) throw new RegraVioladaException(disponivel.Motivo!, "forma");

            // O dinheiro de um caixa já fechado não se corrige por aqui (decisão do Chefe): o esperado e o contado daquele
            // fechamento não seriam refeitos. Entre PIX e cartões, a troca continua liberada.
            SessaoDeCaixa? sessao = null;
            if (t.De == FormaNoBalcao.Dinheiro || t.Para == FormaNoBalcao.Dinheiro)
            {
                sessao = await ObterAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == r.SessaoDeCaixaId), "O dia deste recebimento não foi encontrado.", "forma", ct).ConfigureAwait(false);
                if (!sessao.Aberta) throw new RegraVioladaException("O caixa desse dia já foi fechado. Para corrigir, devolva e receba de novo.", "forma");
            }

            // A conta da forma nova: no dinheiro, a gaveta do dia em que o recebimento foi feito (o comprovante é daquele dia).
            Guid contaId;
            Guid? sessaoId = null;
            if (t.Para == FormaNoBalcao.Dinheiro)
            {
                (contaId, sessaoId) = (sessao!.ContaFinanceiraId, sessao.Id);
            }
            else
            {
                var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
                contaId = t.Para == FormaNoBalcao.Pix
                    ? config?.ContaDoPixId ?? throw new RegraVioladaException("A conta do PIX não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "forma")
                    : config?.ContaDosCartoesId ?? throw new RegraVioladaException("A conta dos cartões não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "forma");
            }

            // A conta de destino aceita o lançamento naquela data (ativa, e não antes do saldo inicial), e a forma tem cadastro.
            var conta = await ObterAsync(Dados.Ler<CDML.Dominio.Cadastros.ContaFinanceira>().Where(x => x.Id == contaId), "A conta da forma nova não foi encontrada.", "forma", ct).ConfigureAwait(false);
            conta.ConferirMovimento(movimento.Data);
            if (!(await FormasCadastradasAsync(ct).ConfigureAwait(false)).TryGetValue(TipoDaForma(t.Para), out var forma))
            {
                throw new RegraVioladaException($"A forma {RegrasDoBalcao.Nome(t.Para)} não está cadastrada: cadastre em Configuração › Cadastros › Formas de pagamento.", "forma");
            }

            r.TrocarForma(t.De, t.Para);
            movimento.CorrigirFormaEConta(contaId, forma, sessaoId);

            Auditar("balcao.forma-trocada", nameof(RecebimentoNoBalcao), r.Id,
                $"Comprovante {r.NumeroFormatado}: forma de pagamento trocada de {RegrasDoBalcao.Nome(t.De)} para {RegrasDoBalcao.Nome(t.Para)} ({Moeda(parte.Valor)}), sem devolver nem receber de novo",
                motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
