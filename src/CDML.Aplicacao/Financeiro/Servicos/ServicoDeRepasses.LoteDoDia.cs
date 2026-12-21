using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Fechar o repasse do dia em lote (item 18 de docs/decisoes/financeiro-repasses.md): o mesmo lote do mês (ServicoDeRepasses.Lote.cs),
/// por dia. A prévia lê o resumo do dia (a mesma conta da lista) e o lote fecha cada profissional pelo MESMO fechamento do dia
/// individual (<c>FecharDiaUmAsync</c>), com o mesmo recurso ligado, a mesma conferência do valor da prévia e a mesma chave de
/// idempotência na trilha. Diferente do mês, o dia pode ter mais de um fechamento: o que entrou depois do primeiro fecha de novo.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    public async Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        ExigirVer();
        if (!await LoteLigadoAsync(ct).ConfigureAwait(false)) return new PreviaDoLoteDeRepasse(dia.Year, dia.Month, FraseLoteDesligado, [], []) { Dia = dia };
        if (FechamentoDeRepasse.ImpedimentoDoDia(dia, Hoje) is { } cedo)
        {
            return new PreviaDoLoteDeRepasse(dia.Year, dia.Month, cedo, [], []) { Dia = dia };
        }

        var resumo = await ResumirDiaAsync(dia, ct).ConfigureAwait(false);
        var ids = resumo.Profissionais.Select(p => p.ProfissionalId).ToList();
        var desativados = await ComCadastroDesativadoAsync(ids, ct).ConfigureAwait(false);
        var temCategoria = await CategoriaDeRepassesAsync(ct).ConfigureAwait(false) is not null;
        // As regras de todos, uma leitura antes do laço: a conferência de cada um não lê de novo (revisão da v122).
        var alcances = await AlcancesAsync(null, ct).ConfigureAwait(false);

        var prontos = new List<RepasseProntoNoLote>();
        var deFora = new List<RepasseForaDoLote>();
        foreach (var p in resumo.Profissionais)
        {
            switch (p.Situacao)
            {
                case SituacaoDoRepasse.Fechado:
                    deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Fechado, MotivoDeFicarForaDoLote.JaFechado,
                        "Já fechado neste dia, e nada novo entrou depois. A conta a pagar está em Contas a pagar."));
                    break;
                case SituacaoDoRepasse.SemValor:
                    deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.AFechar, MotivoDeFicarForaDoLote.SemValor, p.AFechar < 0
                        ? $"O dia fica negativo ({Moeda(p.AFechar)}: estorno de recebimento maior que o atendido): não há o que pagar. Entra no fechamento do mês."
                        // v123 (R3-17): o motivo de cada um, a mesma frase da tabela do Dia (a pessoa já está em Repasses).
                        : p.Motivo is { Length: > 0 } motivo ? $"Sem valor a fechar neste dia: {motivo}." : "Sem valor a fechar neste dia."));
                    break;
                default:
                    if (desativados.TryGetValue(p.ProfissionalId, out var desativado))
                    {
                        deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.AFechar, MotivoDeFicarForaDoLote.CadastroDesativado, desativado));
                    }
                    else if (!temCategoria)
                    {
                        deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.AFechar, MotivoDeFicarForaDoLote.SemCategoria,
                            "O plano de contas não tem a categoria de repasses: abra o repasse na lista e escolha a categoria."));
                    }
                    else
                    {
                        // Issue #10: a mesma conferência do individual. O bloqueio tira do lote, com a frase; o aviso vai junto da linha.
                        var conferencia = await ConferirFechamentoDoDiaAsync(p.ProfissionalId, dia, alcances, ct).ConfigureAwait(false);
                        if (conferencia is { PodeFechar: false })
                        {
                            deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.AFechar, MotivoDeFicarForaDoLote.Conferencia, conferencia.Bloqueios.First().Frase));
                        }
                        else
                        {
                            prontos.Add(new RepasseProntoNoLote(p.ProfissionalId, p.Nome, p.AFechar, p.AFechar, 0m, p.Atendimentos)
                            {
                                Avisos = conferencia?.Avisos.Select(x => x.Frase).ToList() ?? [],
                            });
                        }
                    }

                    break;
            }
        }

        return new PreviaDoLoteDeRepasse(dia.Year, dia.Month, null, prontos, deFora.OrderBy(f => f.Motivo).ToList()) { Dia = dia };
    }

    public Task<Resultado<ResultadoDoLoteDeRepasse>> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            if (!await LoteLigadoAsync(ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseLoteDesligado, (string?)null);
            var confirmados = (pedido.Profissionais ?? []).Distinct().ToList();
            if (confirmados.Count == 0)
            {
                throw new RegraVioladaException("Nenhum repasse confirmado para fechar: abra a prévia de novo.", "profissionais");
            }

            // O que vale para o lote inteiro recusa tudo antes de gravar qualquer um: um erro, uma frase, junto do campo.
            var dia = pedido.Dia;
            if (FechamentoDeRepasse.ImpedimentoDoDia(dia, Hoje) is { } cedo)
            {
                throw new RegraVioladaException(cedo, "dia");
            }

            ConferirVencimento(pedido.Vencimento);

            // O mesmo pedido repetido (duplo envio, a resposta que se perdeu): o que este lote já fechou volta como fechado, sem gravar
            // de novo. Uma leitura dos fechamentos do dia destes profissionais e, só deles, as linhas da trilha com a marca do lote.
            var marca = pedido.ChaveDeIdempotencia is { } chave && chave != Guid.Empty ? MarcaDoLote(chave) : null;
            Dictionary<Guid, (Guid Id, decimal Total)> doMesmoLote = [];
            if (marca is not null)
            {
                var vigentesDoDia = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>()
                    .Where(f => f.Dia == dia && f.EstornadoEm == null && confirmados.Contains(f.ProfissionalId)).Select(f => new { f.Id, f.ProfissionalId, f.Total }), ct)
                    .ConfigureAwait(false);
                var ids = vigentesDoDia.Select(f => (Guid?)f.Id).ToList();
                var marcados = ids.Count == 0
                    ? []
                    : (await Dados.ListarAsync(Dados.Ler<RegistroDeAuditoria>().Where(r => ids.Contains(r.EntidadeId) && r.Acao == AcaoDoFechamentoEmLote && r.Motivo == marca)
                        .Select(r => r.EntidadeId!.Value), ct).ConfigureAwait(false)).ToHashSet();
                doMesmoLote = vigentesDoDia.Where(f => marcados.Contains(f.Id)).GroupBy(f => f.ProfissionalId).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Total));
            }

            var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => confirmados.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(p => p.Id, p => p.Nome);
            var lote = new LoteEmCurso(confirmados.Count, marca);
            var limite = (await ConfiguracaoAsync(ct).ConfigureAwait(false)).LimiteDeAprovacao;
            var itens = new List<RepasseNoLote>();
            foreach (var id in confirmados)
            {
                var nome = nomes.GetValueOrDefault(id, "Profissional");
                if (doMesmoLote.TryGetValue(id, out var feito))
                {
                    itens.Add(new RepasseNoLote(id, nome, DesfechoNoLote.Fechado, feito.Total, feito.Id, FraseDeFechado(feito.Total, limite)));
                    continue;
                }

                // Fecha só o valor que a pessoa confirmou: sem o valor da prévia, recusa (padrão seguro); o recálculo confere de novo.
                if (pedido.ValoresDaPrevia is null || !pedido.ValoresDaPrevia.TryGetValue(id, out var daPrevia))
                {
                    itens.Add(new RepasseNoLote(id, nome, DesfechoNoLote.Recusado, 0m, null, PedidoDeFechamentoEmLote.FraseValorMudou));
                    continue;
                }

                // Cada um pelo fechamento do dia individual, com as mesmas recusas; a recusa de um não desfaz nem segura os outros.
                var um = await ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses,
                    () => FecharDiaUmAsync(new PedidoDeFechamentoDoDia(id, dia, pedido.Vencimento), lote, ct, daPrevia), ct).ConfigureAwait(false);
                itens.Add(um.Sucesso
                    ? new RepasseNoLote(id, nome, DesfechoNoLote.Fechado, um.Valor.Total, um.Valor.FechamentoId, FraseDeFechado(um.Valor.Total, limite))
                    : new RepasseNoLote(id, nome, um.Mensagem == FraseTudoFechadoNoDia ? DesfechoNoLote.JaFechado : DesfechoNoLote.Recusado, 0m, null, um.Mensagem ?? "Não foi fechado."));
            }

            return new ResultadoDoLoteDeRepasse(dia.Year, dia.Month, itens) { Dia = dia };
        }, ct);
}
