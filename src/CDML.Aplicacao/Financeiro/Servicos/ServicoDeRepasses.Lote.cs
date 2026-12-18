using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Fechar os repasses do mês em lote (docs/decisoes/repasses-em-lote.md). Nenhuma conta nova: a prévia lê o resumo da competência
/// (a mesma conta da lista) e o lote fecha cada profissional pelo MESMO fechamento do individual (<c>FecharUmAsync</c>). Cada
/// fechamento entra inteiro (linhas, conta a pagar e trilha num salvamento) ou não entra; o lote devolve o desfecho de cada um.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    /// <summary>A linha da trilha que liga um fechamento ao lote que o fez (gravada no mesmo salvamento do fechamento).</summary>
    internal const string AcaoDoFechamentoEmLote = "repasse.fechado.em.lote";

    /// <summary>O lote que está fechando: quantos foram confirmados e a marca da chave de idempotência, que vai no motivo da trilha.</summary>
    private sealed record LoteEmCurso(int Confirmados, string? Marca);

    /// <summary>"lote:{chave}": o que a trilha guarda para reconhecer o mesmo pedido repetido.</summary>
    internal static string MarcaDoLote(Guid chave) => $"lote:{chave:N}";

    /// <summary>O recurso "Fechar o mês em lote" desligado: a prévia mostra o impedimento e o lote recusa, sem gravar.</summary>
    public const string FraseLoteDesligado = "O fechamento em lote está desligado nesta clínica: feche um profissional por vez, ou peça ao gestor para ligar em Configuração › Recursos.";

    private Task<bool> LoteLigadoAsync(CancellationToken ct) =>
        CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoAsync(recursos, CDML.Dominio.Recursos.RecursosDoFinanceiro.RepassesEmLote, ct);

    public async Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default)
    {
        ExigirVer();
        if (!await LoteLigadoAsync(ct).ConfigureAwait(false)) return new PreviaDoLoteDeRepasse(ano, mes, FraseLoteDesligado, [], []);
        var resumo = await ResumirAsync(ano, mes, ct).ConfigureAwait(false);
        if (FechamentoDeRepasse.ImpedimentoDeData(ano, mes, Hoje) is { } cedo)
        {
            return new PreviaDoLoteDeRepasse(ano, mes, cedo, [], []);
        }

        var ids = resumo.Profissionais.Select(p => p.ProfissionalId).ToList();
        var desativados = await ComCadastroDesativadoAsync(ids, ct).ConfigureAwait(false);
        var temCategoria = await CategoriaDeRepassesAsync(ct).ConfigureAwait(false) is not null;
        // As regras de todos, uma leitura antes do laço: a conferência de cada um não lê de novo (revisão da v122).
        var alcances = await AlcancesAsync(null, ct).ConfigureAwait(false);
        var fechados = (await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.Ano == ano && f.Mes == mes && f.Dia == null && f.EstornadoEm == null)
            .Select(f => new { f.ProfissionalId, f.FechadoPorNome, f.FechadoEm }), ct).ConfigureAwait(false)).ToDictionary(f => f.ProfissionalId);

        var prontos = new List<RepasseProntoNoLote>();
        var deFora = new List<RepasseForaDoLote>();
        foreach (var p in resumo.Profissionais)
        {
            switch (p.Situacao)
            {
                case SituacaoDoRepasse.Fechado:
                    var quem = fechados.GetValueOrDefault(p.ProfissionalId);
                    deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Valor, MotivoDeFicarForaDoLote.JaFechado, quem is null
                        ? "Já fechado neste mês. A conta a pagar está em Contas a pagar."
                        : $"Já fechado por {quem.FechadoPorNome} em {DiaEmBrasilia.De(quem.FechadoEm):dd/MM/yyyy}. A conta a pagar está em Contas a pagar."));
                    break;
                case SituacaoDoRepasse.FechadoNoDia:
                    deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.FechadoNoDia, MotivoDeFicarForaDoLote.JaFechado,
                        "Tudo deste mês já foi fechado por dia. As contas a pagar estão em Contas a pagar."));
                    break;
                case SituacaoDoRepasse.SemValor:
                    deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Valor, MotivoDeFicarForaDoLote.SemValor, p.GuiasSemRegra > 0
                        ? $"Sem valor a fechar: {Plural.Contagem(p.GuiasSemRegra, "atendimento sem regra de repasse", "atendimentos sem regra de repasse")}. Defina o valor em Repasses › Valores do repasse."
                        : p.Valor < 0
                            // v115: o ajuste de uma troca (o repassado que sai) pode deixar o mês negativo: não há o que pagar, e o ajuste não passa sozinho para o mês seguinte.
                            ? $"O mês fica negativo ({Moeda(p.Valor)}: ajustes e abatimentos maiores que a produção): não há o que pagar. Confira em Repasses › Ajustes."
                            : "Sem valor a fechar neste mês."));
                    break;
                default:
                    if (desativados.TryGetValue(p.ProfissionalId, out var desativado))
                    {
                        deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Valor, MotivoDeFicarForaDoLote.CadastroDesativado, desativado));
                    }
                    else if (!temCategoria)
                    {
                        deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Valor, MotivoDeFicarForaDoLote.SemCategoria,
                            "O plano de contas não tem a categoria de repasses: abra o repasse na lista e escolha a categoria."));
                    }
                    else
                    {
                        // Issue #10: a mesma conferência do individual. O bloqueio tira do lote, com a frase; o aviso vai junto da linha.
                        var conferencia = await ConferirFechamentoAsync(p.ProfissionalId, ano, mes, alcances, ct).ConfigureAwait(false);
                        if (conferencia is { PodeFechar: false })
                        {
                            deFora.Add(new RepasseForaDoLote(p.ProfissionalId, p.Nome, p.Valor, MotivoDeFicarForaDoLote.Conferencia, conferencia.Bloqueios.First().Frase));
                        }
                        else
                        {
                            prontos.Add(new RepasseProntoNoLote(p.ProfissionalId, p.Nome, p.Valor, p.DoParticular, p.DoConvenio, p.Atendimentos)
                            {
                                Avisos = conferencia?.Avisos.Select(x => x.Frase).ToList() ?? [],
                            });
                        }
                    }

                    break;
            }
        }

        return new PreviaDoLoteDeRepasse(ano, mes, null, prontos, deFora.OrderBy(f => f.Motivo).ToList());
    }

    public Task<Resultado<ResultadoDoLoteDeRepasse>> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default) =>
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
            if (FechamentoDeRepasse.ImpedimentoDeData(pedido.Ano, pedido.Mes, Hoje) is { } cedo)
            {
                throw new RegraVioladaException(cedo, "mes");
            }

            ConferirVencimento(pedido.Vencimento);

            // O mesmo pedido repetido (duplo envio, a resposta que se perdeu): o que este lote já fechou volta como fechado, sem gravar de novo.
            var marca = pedido.ChaveDeIdempotencia is { } chave && chave != Guid.Empty ? MarcaDoLote(chave) : null;
            // A trilha é a maior tabela do banco: primeiro os fechamentos vigentes do mês destes profissionais, depois só as linhas deles
            // (EntidadeId tem índice), e não a trilha inteira por ação e motivo.
            HashSet<Guid> doMesmoLote = [];
            if (marca is not null)
            {
                var vigentesDoMes = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>()
                    .Where(f => f.Ano == pedido.Ano && f.Mes == pedido.Mes && f.Dia == null && f.EstornadoEm == null && confirmados.Contains(f.ProfissionalId)).Select(f => (Guid?)f.Id), ct)
                    .ConfigureAwait(false);
                if (vigentesDoMes.Count > 0)
                {
                    doMesmoLote = (await Dados.ListarAsync(Dados.Ler<RegistroDeAuditoria>()
                        .Where(r => vigentesDoMes.Contains(r.EntidadeId) && r.Acao == AcaoDoFechamentoEmLote && r.Motivo == marca)
                        .Select(r => r.EntidadeId!.Value), ct).ConfigureAwait(false)).ToHashSet();
                }
            }
            var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => confirmados.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(p => p.Id, p => p.Nome);
            var lote = new LoteEmCurso(confirmados.Count, marca);
            var limite = (await ConfiguracaoAsync(ct).ConfigureAwait(false)).LimiteDeAprovacao;
            var itens = new List<RepasseNoLote>();
            foreach (var id in confirmados)
            {
                var nome = nomes.GetValueOrDefault(id, "Profissional");
                var vigente = await Dados.PrimeiroAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == id && f.Ano == pedido.Ano && f.Mes == pedido.Mes && f.Dia == null && f.EstornadoEm == null)
                    .Select(f => new { f.Id, f.Total, f.FechadoPorNome, f.FechadoEm }), ct).ConfigureAwait(false);
                if (vigente is not null)
                {
                    itens.Add(doMesmoLote.Contains(vigente.Id)
                        ? new RepasseNoLote(id, nome, DesfechoNoLote.Fechado, vigente.Total, vigente.Id, FraseDeFechado(vigente.Total, limite))
                        : new RepasseNoLote(id, nome, DesfechoNoLote.JaFechado, vigente.Total, vigente.Id,
                            $"Já estava fechado por {vigente.FechadoPorNome} em {DiaEmBrasilia.De(vigente.FechadoEm):dd/MM/yyyy}: este lote não mexeu nele."));
                    continue;
                }

                // Fecha só o valor que a pessoa confirmou: sem o valor da prévia, recusa (padrão seguro); o recálculo confere de novo abaixo.
                if (pedido.ValoresDaPrevia is null || !pedido.ValoresDaPrevia.TryGetValue(id, out var daPrevia))
                {
                    itens.Add(new RepasseNoLote(id, nome, DesfechoNoLote.Recusado, 0m, null, PedidoDeFechamentoEmLote.FraseValorMudou));
                    continue;
                }

                // Cada um pelo fechamento do individual, com as mesmas recusas; a recusa de um não desfaz nem segura os outros.
                var um = await ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses,
                    () => FecharUmAsync(new PedidoDeFechamentoDeRepasse(id, pedido.Ano, pedido.Mes, pedido.Vencimento), lote, ct, daPrevia), ct).ConfigureAwait(false);
                itens.Add(um.Sucesso
                    ? new RepasseNoLote(id, nome, DesfechoNoLote.Fechado, um.Valor.Total, um.Valor.FechamentoId, FraseDeFechado(um.Valor.Total, limite))
                    : new RepasseNoLote(id, nome, DesfechoNoLote.Recusado, 0m, null, um.Mensagem ?? "Não foi fechado."));
            }

            return new ResultadoDoLoteDeRepasse(pedido.Ano, pedido.Mes, itens);
        }, ct);

    /// <summary>Acima do limite de aprovação a conta nasce esperando quem aprova: a frase diz, para ninguém a procurar como liberada.</summary>
    private static string FraseDeFechado(decimal total, decimal? limite) =>
        $"Fechado: conta a pagar de {Moeda(total)} gerada{(limite is { } teto && total > teto ? " e aguarda aprovação" : string.Empty)}.";
}
