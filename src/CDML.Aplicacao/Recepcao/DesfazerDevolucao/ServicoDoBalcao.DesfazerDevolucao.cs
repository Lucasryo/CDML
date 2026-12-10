using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v118 (Qualidade, A9): a devolução de parte feita errada (valor ou forma) se desfaz. Nada se apaga: entra, hoje e na mesma conta, o
/// lançamento contrário; o comprovante, a conta do atendimento, o "a devolver" e o repasse voltam ao que eram. Dia com caixa fechado
/// não muda (o contrário é de hoje) e mês fechado não se reescreve (a mesma regra da troca de forma).
/// </summary>
public sealed partial class ServicoDoBalcao
{
    public Task<Resultado<decimal>> DesfazerDevolucaoAsync(Guid devolucaoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.DevolverAoPaciente, async () =>
        {
            var d = await ObterAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => x.Id == devolucaoId), "Devolução não encontrada: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == d.RecebimentoId), "Recebimento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            var ja = await DevolvidoDoRecebimentoAsync(r.Id, ct).ConfigureAwait(false);

            // A chave do desfazer é a própria devolução: duplo clique (ou duas telas) desfaz uma vez só, e o banco garante.
            if (await Dados.ExisteAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => x.ChaveDeIdempotencia == devolucaoId), ct).ConfigureAwait(false))
            {
                return r.Total - ja;
            }

            var saida = await ObterAsync(Dados.Consultar<Movimento>().Where(x => x.Id == d.MovimentoId), "Lançamento da devolução não encontrado.", null, ct)
                .ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<Titulo>().Where(t => t.Id == r.TituloId && t.CanceladoEm != null), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("A conta deste atendimento foi cancelada: a devolução não se desfaz mais.", "motivo");
            }

            var (_, sessao) = await PrepararMovimentoAsync(saida.ContaFinanceiraId, Hoje, ct, "motivo").ConfigureAwait(false);
            await ConferirPeriodoAsync(Hoje, "motivo", ct).ConfigureAwait(false);
            var volta = saida.DesfazerDevolucaoDeParte(motivo, Hoje, sessao, Autor, Agora);
            Dados.Adicionar(volta);
            Dados.Adicionar(DevolucaoNoBalcao.Desfazer(d, volta.Id, motivo!, Hoje, Autor, Agora));
            await ServicoDasDevolucoesPendentes.VoltarDaSaidaSemSalvarAsync(Dados, volta, Hoje, Autor, Agora, ct).ConfigureAwait(false);
            await DesfazerAbateDaDevolucaoAsync(saida.Id, ct).ConfigureAwait(false);

            var resta = r.Total - ja + d.Valor;
            Auditar("balcao.devolucao-desfeita", nameof(RecebimentoNoBalcao), r.Id,
                $"Comprovante {r.NumeroFormatado}: desfeita a devolução de {Moeda(d.Valor)} em {RegrasDoBalcao.Nome(d.Forma)} feita em {d.Data:dd/MM/yyyy} por {d.FeitaPorNome} ({d.Motivo}); o comprovante vale agora {Moeda(resta)}",
                motivo!.Trim());
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return resta;
        }, ct);
}
