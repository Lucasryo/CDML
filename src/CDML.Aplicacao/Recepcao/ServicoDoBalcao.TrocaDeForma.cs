using CDML.Aplicacao.Financeiro.Dados;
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
/// (inteiro ou em parte), comprovante dividido que já tem a forma de destino, lançamento conciliado com o extrato, mês fechado e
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
            // A sessão do dia nasce antes de qualquer leitura: criá-la grava e recomeça o rastreio.
            if (t.De == FormaNoBalcao.Dinheiro || t.Para == FormaNoBalcao.Dinheiro) await GarantirPadroesAsync(gaveta: true, ct).ConfigureAwait(false);
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == t.RecebimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct)
                .ConfigureAwait(false);
            if (await ForaDoAlcanceAsync(r, ct).ConfigureAwait(false)) throw new RegraVioladaException(QuemCorrigeAForma.SoODeHoje, "forma");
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

            // v114 (dono): com o caixa do dia já fechado e dinheiro na troca, o fechamento não se mexe: o lançamento antigo é anulado e
            // outro entra, os dois com a data de hoje (a gaveta de hoje recebe a diferença). Conciliado e mês fechado seguem recusando.
            SessaoDeCaixa? sessao = null;
            if (t.De == FormaNoBalcao.Dinheiro || t.Para == FormaNoBalcao.Dinheiro)
            {
                sessao = await ObterAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == r.SessaoDeCaixaId), "O dia deste recebimento não foi encontrado.", "forma", ct).ConfigureAwait(false);
            }

            var fechado = sessao is { Aberta: false };
            if (fechado)
            {
                await ConferirPeriodoAsync(Hoje, "forma", ct).ConfigureAwait(false);
            }

            // A conta da forma nova: no dinheiro, a gaveta do dia em que o recebimento foi feito (o comprovante é daquele dia).
            Guid contaId;
            Guid? sessaoId = null;
            if (t.Para == FormaNoBalcao.Dinheiro)
            {
                var gaveta = !fechado ? sessao! : await SessaoDoDiaAsync(ct).ConfigureAwait(false)
                    ?? throw new RegraVioladaException("O caixa de hoje já foi fechado (ou a gaveta está desativada): faça a troca amanhã ou reabra o caixa de hoje.", "forma");
                (contaId, sessaoId) = (gaveta.ContaFinanceiraId, gaveta.Id);
            }
            else
            {
                var config = await LeiturasDaClinica.BalcaoAsync(Dados, ct).ConfigureAwait(false);
                contaId = t.Para == FormaNoBalcao.Pix
                    ? config?.ContaDoPixId ?? throw new RegraVioladaException("A conta do PIX não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "forma")
                    : config?.ContaDosCartoesId ?? throw new RegraVioladaException("A conta dos cartões não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "forma");
            }

            // A conta de destino aceita o lançamento naquela data (ativa, e não antes do saldo inicial), e a forma tem cadastro.
            var conta = await ObterAsync(Dados.Ler<CDML.Dominio.Cadastros.ContaFinanceira>().Where(x => x.Id == contaId), "A conta da forma nova não foi encontrada.", "forma", ct).ConfigureAwait(false);
            conta.ConferirMovimento(fechado ? Hoje : movimento.Data);
            if (!(await FormasCadastradasAsync(ct).ConfigureAwait(false)).TryGetValue(TipoDaForma(t.Para), out var forma))
            {
                throw new RegraVioladaException($"A forma {RegrasDoBalcao.Nome(t.Para)} não está cadastrada: cadastre em Configuração › Cadastros › Formas de pagamento.", "forma");
            }

            r.TrocarForma(t.De, t.Para);
            if (fechado)
            {
                await LancarOAjusteDeFormaAsync(r, parte, movimento, contaId, forma, sessaoId, motivo, ct).ConfigureAwait(false);
            }
            else
            {
                movimento.CorrigirFormaEConta(contaId, forma, sessaoId);
            }

            Auditar(AcaoDaTroca, nameof(RecebimentoNoBalcao), r.Id,
                $"Comprovante {r.NumeroFormatado}: forma de pagamento trocada de {RegrasDoBalcao.Nome(t.De)} para {RegrasDoBalcao.Nome(t.Para)} ({Moeda(parte.Valor)}), sem devolver nem receber de novo" + (fechado ? $"; caixa de {r.Data:dd/MM/yyyy} já fechado: ajuste lançado em {Hoje:dd/MM/yyyy}" : string.Empty),
                motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task LancarOAjusteDeFormaAsync(RecebimentoNoBalcao r, ParteDoRecebimento parte, Movimento original, Guid contaId, Guid forma, Guid? sessaoId,
        string motivo, CancellationToken ct)
    {
        var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Id == r.TituloId), "Conta do recebimento não encontrada.", "forma", ct).ConfigureAwait(false);
        Guid? sessaoDaAnulacao = null;
        var antiga = await ObterAsync(Dados.Ler<CDML.Dominio.Cadastros.ContaFinanceira>().Where(x => x.Id == original.ContaFinanceiraId), "Conta do lançamento não encontrada.", "forma", ct)
            .ConfigureAwait(false);
        if (antiga.Tipo == CDML.Dominio.Cadastros.TipoDeContaFinanceira.CaixaFisico)
        {
            (_, sessaoDaAnulacao) = await PrepararMovimentoAsync(antiga.Id, Hoje, ct, "forma").ConfigureAwait(false);
        }
        else
        {
            antiga.ConferirMovimento(Hoje);
        }

        var anulacao = titulo.EstornarBaixa(original, "Troca da forma de pagamento: " + motivo, Hoje, sessaoDaAnulacao, Autor, Agora);
        var novo = titulo.Baixar(new DadosDaBaixa(original.ParcelaId!.Value, contaId, Hoje, original.ValorPrincipal, original.Juros, original.Multa, original.Desconto,
            forma, null, sessaoId, null, Movimento.ObservacaoDoAjusteDeForma), null, Autor, Agora);
        original.MarcarComoAjusteDeForma();
        anulacao.MarcarComoAjusteDeForma();
        Dados.Adicionar(anulacao);
        Dados.Adicionar(novo);
        r.PassarParaOLancamento(parte, novo.Id);
    }
}
