using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// v114 (defeito da produção, 05/12/2026): na junção, o convênio que fica pode não ser (ou deixar de ser) operadora ANS enquanto os
/// horários vinham "pelo convênio" (com guia). O sem ANS é guardado como PARTICULAR pela tabela dele (<see cref="ConvenioSemTiss"/>):
/// horário aberto que ficasse "pelo convênio" de um sem ANS travava no balcão e esperava uma guia que nunca sai. Aqui, num lugar só:
/// o que impede (as mesmas travas de "deixar de ser operadora ANS" na edição do convênio) e a passagem dos horários, com a conta.
/// </summary>
public sealed partial class ServicoDeConvenios
{
    /// <summary>
    /// Recusa antes de qualquer mudança: guia pela metade ou pendente num convênio que deixa de ser operadora, paciente que já chegou
    /// (ou está em atendimento, de qualquer dia) numa forma que a junção mudaria, e horário aberto já pago como particular que
    /// passaria a ir pela guia (a receita entraria duas vezes). O que tem saída na tela é dito na frase.
    /// </summary>
    private async Task ConferirAFormaDosHorariosAsync(Par par, bool ficaEhOperadoraAns, CancellationToken ct)
    {
        if (!ficaEhOperadoraAns)
        {
            var eramOperadoras = new[] { par.Sai, par.Fica }.Where(c => c.EhOperadoraAns).Select(c => c.Id).ToList();
            if (eramOperadoras.Count == 0) return;
            var guias = await Dados.ContarAsync(Dados.Ler<Guia>().Where(g => eramOperadoras.Contains(g.ConvenioId)
                && (g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta)), ct).ConfigureAwait(false);
            if (guias > 0)
            {
                throw new RegraVioladaException($"Não dá para juntar: {guias} guia(s) ainda não registrada(s) num convênio que deixa de ser operadora ANS. "
                    + "Termine ou cancele as guias no faturamento antes de juntar.", "ficaEhOperadoraAns");
            }

            var pendentes = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.ConvenioId != null && eramOperadoras.Contains(a.ConvenioId.Value)
                && a.Situacao == SituacaoDoAgendamento.Atendido && a.Guia == GuiaDoAtendimento.Pendente), ct).ConfigureAwait(false);
            if (pendentes > 0)
            {
                throw new RegraVioladaException($"Não dá para juntar: {pendentes} atendimento(s) com guia pendente num convênio que deixa de ser operadora ANS. "
                    + "Crie as guias em Convênios › Sem guia, ou corrija a forma do atendimento na Recepção do dia, antes de juntar.", "ficaEhOperadoraAns");
            }

            var emCurso = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.ConvenioId != null && eramOperadoras.Contains(a.ConvenioId.Value)
                && (a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento)), ct).ConfigureAwait(false);
            if (emCurso > 0)
            {
                throw new RegraVioladaException($"Não dá para juntar agora: {emCurso} paciente(s) já chegou(aram) ou está(ão) em atendimento por um convênio que deixa de ser "
                    + "operadora ANS. Espere o atendimento terminar, ou corrija o atendimento na Recepção do dia, e junte depois.", "ficaEhOperadoraAns");
            }

            return;
        }

        var semAns = new[] { par.Sai, par.Fica }.Where(c => !c.EhOperadoraAns).Select(c => c.Id).ToList();
        if (semAns.Count == 0) return;
        var pelaTabela = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.TabelaDoConvenioId != null && semAns.Contains(a.TabelaDoConvenioId.Value)
            && (a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento)), ct).ConfigureAwait(false);
        if (pelaTabela > 0)
        {
            throw new RegraVioladaException($"Não dá para juntar agora: {pelaTabela} paciente(s) já chegou(aram) ou está(ão) em atendimento como particular pela tabela de um "
                + "convênio que passa a operadora ANS. Espere o atendimento terminar e junte depois.", "ficaEhOperadoraAns");
        }

        // O aberto já pago como particular não vira "pelo convênio": a conta recebida ficaria e a guia cobraria de novo.
        var abertos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.TabelaDoConvenioId != null && semAns.Contains(a.TabelaDoConvenioId.Value)
            && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)).Select(a => a.Id), ct).ConfigureAwait(false);
        if (abertos.Count == 0) return;
        var chaves = abertos.Select(Recepcao.ServicoDoBalcao.ChaveDoAtendimento).ToList();
        var pagos = await Dados.ContarAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem) && t.CanceladoEm == null
            && t.Parcelas.Any(x => x.ValorBaixado != 0)), ct).ConfigureAwait(false);
        var recebidos = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => abertos.Contains(r.AgendamentoId) && r.EstornadoEm == null)
            .Select(r => r.AgendamentoId), ct).ConfigureAwait(false)).Distinct().Count();
        if (Math.Max(pagos, recebidos) is var jaPagos && jaPagos > 0)
        {
            throw new RegraVioladaException($"Não dá para juntar agora: {jaPagos} horário(s) marcado(s) já foi(ram) pago(s) como particular pela tabela de um convênio que passa a "
                + "operadora ANS. Devolva o recebimento no caixa, ou atenda o paciente, antes de juntar.", "ficaEhOperadoraAns");
        }
    }

    /// <summary>
    /// Os horários do que sai passam ao que fica; os ainda abertos (dos dois) ficam na forma do que fica. O que já aconteceu
    /// (atendido, falta, cancelado) guarda a forma do dia. Devolve os que mudaram de forma, para a conta ir junto depois.
    /// </summary>
    private async Task<List<Agendamento>> PassarOsHorariosAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct)
    {
        var horarios = await Dados.ListarAsync(Dados.Consultar<Agendamento>().Where(a => a.ConvenioId == sai || a.TabelaDoConvenioId == sai
            || ((a.ConvenioId == fica || a.TabelaDoConvenioId == fica)
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))), ct).ConfigureAwait(false);
        var naForma = new List<Agendamento>();
        foreach (var a in horarios.OrderBy(a => a.Data).ThenBy(a => a.Inicio))
        {
            var eraPelaGuia = a.ConvenioId is not null;
            a.JuntarConvenio(sai, fica, ficaEhOperadoraAns);
            if (eraPelaGuia != (a.ConvenioId is not null)) naForma.Add(a);
        }

        return naForma;
    }

    /// <summary>
    /// A conta do horário de hoje em diante que mudou de forma, pela regra de sempre (<see cref="ContaDoAgendamento.AlinharAsync"/>):
    /// virou particular, entra a conta prevista pelo preço da tabela; virou convênio, a prevista sem pagamento sai. Vem DEPOIS de a
    /// junção estar gravada (na mesma transação): o preço é lido do banco, e antes disso ainda estava no convênio que sai.
    /// De propósito: o horário de dia passado que ficou marcado muda de forma mas não ganha conta aqui (a conta prevista é de hoje
    /// em diante; quem o atender depois cobra no balcão).
    /// </summary>
    private async Task AlinharAsContasAsync(List<Agendamento> naForma, DateOnly hoje, CancellationToken ct)
    {
        foreach (var a in naForma.Where(a => a.Data >= hoje))
            await ContaDoAgendamento.AlinharAsync(Dados, a, Autor, Agora, hoje, (acao, entidade, id, resumo, motivo) => Auditar(acao, entidade, id, resumo, motivo), ct).ConfigureAwait(false);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }
}
