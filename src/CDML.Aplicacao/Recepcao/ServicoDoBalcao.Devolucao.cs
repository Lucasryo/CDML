using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v106 (dono, 02/12/2026: "estorno parcial para evitar ficar tendo que relançar e ajustar o valor total"): devolver PARTE de um
/// comprovante, na forma escolhida (a mesma ou outra: PIX recebido, devolução em dinheiro sai da gaveta). Num salvamento só: o
/// movimento de devolução na conta da forma, a baixa e o valor da conta do atendimento descem juntos (a conta fica quitada pelo que
/// ficou), o repasse percentual abate (a regra da v101), o registro que liga a devolução ao comprovante e a trilha. O comprovante
/// vale pelo resto; nada de estornar tudo e lançar de novo.
/// </summary>
public sealed partial class ServicoDoBalcao
{
    /// <summary>A origem do ajuste que desce o valor da conta do atendimento na devolução de parte.</summary>
    public const string OrigemDaDevolucaoParcial = "Devolução parcial";

    public async Task<DevolucaoPossivel?> DevolucaoPossivelAsync(Guid recebimentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.DevolverAoPaciente);
        var r = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(x => x.Id == recebimentoId), ct).ConfigureAwait(false);
        if (r is null) return null;
        var ja = await DevolvidoDoRecebimentoAsync(r.Id, ct).ConfigureAwait(false);
        var desativadas = await FormasDesativadasAsync(ct).ConfigureAwait(false);
        return new DevolucaoPossivel(r.Id, r.NumeroFormatado, r.Total, ja, r.Estornado ? 0m : r.Total - ja, r.Partes.Select(p => p.Forma).Distinct().ToList(),
            Enum.GetValues<FormaNoBalcao>().Select(f => Disponibilidade(f, desativadas)).ToList());
    }

    public Task<Resultado<decimal>> DevolverParteAsync(DevolucaoParcial d, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.DevolverAoPaciente, async () =>
        {
            ArgumentNullException.ThrowIfNull(d);
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == d.RecebimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct)
                .ConfigureAwait(false);
            var ja = await DevolvidoDoRecebimentoAsync(r.Id, ct).ConfigureAwait(false);

            // Duplo clique: a mesma chave não devolve duas vezes (devolve o que sobra, como se tivesse acabado de gravar).
            if (await Dados.ExisteAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => x.ChaveDeIdempotencia == d.ChaveDeIdempotencia), ct).ConfigureAwait(false))
            {
                return r.Total - ja;
            }

            DevolucaoNoBalcao.Conferir(r, ja, d.Valor, d.Motivo);
            await ConferirCartaoAsync(r, d.Forma, d.Valor, ct).ConfigureAwait(false);
            var disponivel = Disponibilidade(d.Forma, await FormasDesativadasAsync(ct).ConfigureAwait(false));
            if (!disponivel.Disponivel) throw new RegraVioladaException(disponivel.Motivo!, "forma");
            var config = await LeiturasDaClinica.BalcaoAsync(Dados, ct).ConfigureAwait(false);
            var contaId = d.Forma switch
            {
                FormaNoBalcao.Dinheiro => (await SessaoDoDiaAsync(ct).ConfigureAwait(false)
                    ?? throw new RegraVioladaException("A gaveta da recepção está desativada: reative em Configuração › Cadastros › Contas financeiras.", "forma")).ContaFinanceiraId,
                FormaNoBalcao.Pix => config?.ContaDoPixId ?? throw new RegraVioladaException("A conta do PIX não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "forma"),
                _ => config?.ContaDosCartoesId ?? throw new RegraVioladaException("A conta dos cartões não está definida: o financeiro define em Configuração › Primeira configuração › Pagamento e caixa.", "forma"),
            };

            var (_, sessao) = await PrepararMovimentoAsync(contaId, Hoje, ct, "forma").ConfigureAwait(false);
            await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
            var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == r.TituloId), "Conta do recebimento não encontrada.", null, ct).ConfigureAwait(false);
            var mesDaConta = titulo.Competencia;
            var fechado = await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == mesDaConta.Year && f.Mes == mesDaConta.Month && f.ReabertoEm == null), ct)
                .ConfigureAwait(false);
            var forma = (await FormasCadastradasAsync(ct).ConfigureAwait(false)).TryGetValue(TipoDaForma(d.Forma), out var f) ? f : (Guid?)null;
            var motivo = d.Motivo!.Trim();
            var (movimento, ajuste) = titulo.DevolverParteDaBaixa(contaId, d.Valor, forma, Hoje, fechado ? Titulo.PrimeiroDia(Hoje) : mesDaConta, sessao,
                OrigemDaDevolucaoParcial, r.AgendamentoId, motivo, Autor, Agora);
            var baixado = Math.Min(titulo.ADevolver ?? 0m, d.Valor);
            titulo.MarcarADevolver(Math.Max(0m, (titulo.ADevolver ?? 0m) - d.Valor));
            ServicoDasDevolucoesPendentes.GuardarBaixaSemSalvar(Dados, titulo, movimento.Id, baixado, Autor, Agora); // v118: para o desfazer voltar o "a devolver"
            var devolucao = DevolucaoNoBalcao.Registrar(r, ja, d.Forma, d.Valor, motivo, movimento.Id, d.ChaveDeIdempotencia, Hoje, Autor, Agora);
            Dados.Adicionar(movimento);
            Dados.Adicionar(ajuste);
            Dados.Adicionar(devolucao);

            // O repasse percentual é sobre o recebido menos o devolvido (a regra única da v101): a devolução fica ligada ao atendimento.
            if (await Dados.PrimeiroAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == r.AgendamentoId), ct).ConfigureAwait(false) is { } a)
            {
                await RepasseDaTroca.DevolverAsync(Dados, a, movimento.Id, d.Valor, Hoje, Autor, Agora, ct).ConfigureAwait(false);
            }

            // v117 (Q2): o pedido de devolução da recepção foi atendido por esta devolução; a trilha guarda quem pediu e por quê.
            var pedido = r.EstornoPedido ? $"; atende o pedido de devolução de {r.EstornoPedidoPorNome} ({r.MotivoDoPedidoDeEstorno})" : string.Empty;
            r.AtenderPedidoDeEstorno();
            var resta = r.Total - ja - d.Valor;
            Auditar("balcao.devolvido-parte", nameof(RecebimentoNoBalcao), r.Id,
                $"Comprovante {r.NumeroFormatado}: devolvido {Moeda(d.Valor)} em {RegrasDoBalcao.Nome(d.Forma)}; o comprovante vale agora {Moeda(resta)} e a conta do atendimento também desce {Moeda(d.Valor)}{pedido}",
                motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return resta;
        }, ct);

    /// <summary>
    /// v117 (Q7): no cartão, a maquininha só estorna o que passou NELA: devolver em crédito (ou débito) vai até o que entrou nessa
    /// forma no comprovante, menos o que já voltou nela. O resto volta em outra forma (dinheiro ou PIX).
    /// </summary>
    private async Task ConferirCartaoAsync(RecebimentoNoBalcao r, FormaNoBalcao forma, decimal valor, CancellationToken ct)
    {
        if (forma is not (FormaNoBalcao.CartaoDeCredito or FormaNoBalcao.CartaoDeDebito)) return;
        var entrou = r.Partes.Where(p => p.Forma == forma).Sum(p => p.Valor);
        var jaVoltou = (await Dados.ListarAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => x.RecebimentoId == r.Id && x.Forma == forma).Select(x => x.Valor), ct)
            .ConfigureAwait(false)).Sum();
        var cabe = entrou - jaVoltou;
        if (valor <= cabe) return;
        var nome = RegrasDoBalcao.Nome(forma).ToLowerInvariant();
        throw new RegraVioladaException(cabe <= 0
            ? $"Nada deste comprovante {(entrou == 0 ? "entrou" : "sobrou")} em {nome}: devolva em dinheiro ou PIX."
            : $"Em {nome} entrou {Moeda(entrou)}{(jaVoltou > 0 ? $" e já voltou {Moeda(jaVoltou)}" : string.Empty)}: devolva até {Moeda(cabe)} nele e o resto em dinheiro ou PIX.", "valor");
    }

    /// <summary>O que as devoluções de parte já tiraram do comprovante.</summary>
    private async Task<decimal> DevolvidoDoRecebimentoAsync(Guid recebimentoId, CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => x.RecebimentoId == recebimentoId).Select(x => x.Valor), ct).ConfigureAwait(false)).Sum();

    internal const string JaTeveParteDevolvida = "Este comprovante já teve parte devolvida: devolva o que sobra por \"Devolver parte\".";

    /// <summary>
    /// As devoluções de parte, forma a forma, dos recebimentos do turno feitas NO DIA do turno (o esperado no PIX e nos cartões
    /// desconta). A devolução de outro dia não muda o esperado de um turno já fechado; ela aparece em Entradas e saídas no dia dela.
    /// </summary>
    private async Task<Dictionary<FormaNoBalcao, decimal>> DevolvidoPorFormaAsync(List<Guid> recebimentos, DateOnly dia, CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => recebimentos.Contains(x.RecebimentoId) && x.Data == dia).Select(x => new { x.Forma, x.Valor }), ct)
            .ConfigureAwait(false)).GroupBy(x => x.Forma).ToDictionary(g => g.Key, g => g.Sum(x => x.Valor));

    private async Task<ComprovanteDoBalcao> ComDevolucoesAsync(ComprovanteDoBalcao c, CancellationToken ct)
    {
        var devolucoes = await Dados.ListarAsync(Dados.Ler<DevolucaoNoBalcao>().Where(x => x.RecebimentoId == c.RecebimentoId).OrderBy(x => x.FeitaEm), ct).ConfigureAwait(false);
        if (devolucoes.Count == 0) return c;
        // v118 (A9): a devolução desfeita (e o registro que a desfez) não vai para o comprovante do paciente; a trilha guarda as duas.
        var ids = devolucoes.Select(d => d.MovimentoId).ToList();
        var vivas = (await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => ids.Contains(m.Id) && m.EstornoDeId == null && m.EstornadoPorId == null).Select(m => m.Id), ct)
            .ConfigureAwait(false)).ToHashSet();
        devolucoes = devolucoes.Where(d => vivas.Contains(d.MovimentoId)).ToList();
        return devolucoes.Count == 0 ? c : c with
        {
            Devolucoes = devolucoes.Select(d => new DevolucaoNoComprovante(d.Data, d.Forma, d.Valor, d.Motivo, d.FeitaPorNome)).ToList(),
            LiquidoPorExtenso = Extenso.Reais(c.Total - devolucoes.Sum(d => d.Valor)),
        };
    }
}
