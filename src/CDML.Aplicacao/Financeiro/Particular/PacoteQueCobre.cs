using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>O pacote que cobre um atendimento: o nome e quantas sessões ainda restam (sem contar a deste atendimento).</summary>
/// <param name="ValidoAte">A validade do pacote (para o aviso de vencimento).</param>
/// <param name="AvisoComSessoes">Avisar quando restarem estas sessões ou menos (configuração do balcão; padrão 2).</param>
/// <param name="Hoje">O dia de quem olha (para o aviso de vencimento).</param>
public sealed record CoberturaDoPacote(Guid PacoteId, string Nome, int Usadas, int Sessoes, bool SessaoJaBaixada, DateOnly? ValidoAte = null,
    int AvisoComSessoes = PacoteDoPaciente.AvisoPadraoComSessoes, DateOnly? Hoje = null)
{
    public int Restantes => Math.Max(0, Sessoes - Usadas);

    /// <summary>A sessão desta vinda: a que já saiu, ou a próxima (dono, 25/11: "sessão 3 de 10").</summary>
    public int SessaoDaVinda => Math.Min(Sessoes, SessaoJaBaixada ? Usadas : Usadas + 1);

    /// <summary>Quantas sobram depois desta vinda.</summary>
    public int RestamDepois => Math.Max(0, Sessoes - SessaoDaVinda);

    public bool Acabando => ValidoAte is { } v ? PacoteDoPaciente.Aviso(RestamDepois, v, Hoje ?? v, AvisoComSessoes).Acabando : RestamDepois <= AvisoComSessoes;

    public bool Vencendo => ValidoAte is { } v && Hoje is { } h && PacoteDoPaciente.Aviso(RestamDepois, v, h, AvisoComSessoes).Vencendo;

    /// <summary>
    /// O que a recepção vê no lugar do valor, na chegada, na linha do dia e no cartão da agenda: "Pacote Fisioterapia · sessão 3 de 10",
    /// com "última sessão", "resta 1" ou "vence em dd/MM" quando o pacote está acabando ou vencendo.
    /// </summary>
    public string Frase => $"Pacote {Nome} · sessão {SessaoDaVinda} de {Sessoes}"
        + (RestamDepois == 0 ? " · última sessão" : Acabando ? (RestamDepois == 1 ? " · resta 1" : $" · restam {RestamDepois}") : string.Empty)
        + (Vencendo && ValidoAte is { } ate ? $" · vence em {ate:dd/MM}" : string.Empty);
}

/// <summary>
/// O saldo para marcar (dono, 25/11/2026: "Marcar as próximas sessões"): as sessões que restam no pacote menos os horários já
/// marcados que ele vai cobrir (do paciente, particular, de hoje em diante, ainda sem a sessão baixada e sem pagamento avulso).
/// </summary>
public sealed record SaldoParaMarcar(Guid PacoteId, string Nome, int Restantes, int JaMarcadas, DateOnly ValidoAte)
{
    /// <summary>Quantas sessões ainda não têm horário: o máximo que a série do pacote marca.</summary>
    public int SemHorario => Math.Max(0, Restantes - JaMarcadas);
}

/// <summary>
/// A regra, num lugar só (B55, rodada v13): o particular com pacote ATIVO que cobre o atendimento (mesmo tipo e procedimento,
/// com saldo e dentro da validade no dia do atendimento) não paga ao marcar nem na chegada; a sessão baixa no atendimento.
/// Sem saldo ou vencido, cobra normal. Usada pelo balcão (cobrança e a trava do Chamar/Iniciar), pela linha da recepção e pela
/// baixa da sessão. O pacote que vence primeiro é o que cobre. A consulta já paga avulsa no balcão não é coberta (01/12/2026).
/// </summary>
public static class PacoteQueCobre
{
    /// <summary>A cobertura de cada atendimento particular (os que não têm pacote ficam de fora do dicionário).</summary>
    public static async Task<IReadOnlyDictionary<Guid, CoberturaDoPacote>> DosAtendimentosAsync(IDadosDoFinanceiro dados, IReadOnlyCollection<Agendamento> atendimentos,
        DateOnly hoje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(atendimentos);
        var particulares = atendimentos.Where(a => a.ConvenioId is null).ToList();
        if (particulares.Count == 0) return new Dictionary<Guid, CoberturaDoPacote>();

        // 1. A sessão já baixada para o atendimento (não devolvida) cobre, qualquer que seja o saldo agora.
        var ids = particulares.Select(a => a.Id).ToList();
        var baixadas = await dados.ListarAsync(
            from c in dados.Ler<ConsumoDePacote>()
            join p in dados.Ler<PacoteDoPaciente>() on c.PacoteId equals p.Id
            where ids.Contains(c.AgendamentoId) && c.DevolvidoEm == null
            select new { c.AgendamentoId, p.Id, p.Nome, p.Sessoes, p.ValidoAte }, ct).ConfigureAwait(false);

        var aviso = await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico).Select(c => c.AvisoDoPacoteComSessoes), ct)
            .ConfigureAwait(false) ?? PacoteDoPaciente.AvisoPadraoComSessoes;
        // 2. Os pacotes dos pacientes, com as sessões já usadas de cada um.
        var pacientes = particulares.Select(a => a.PacienteId).Distinct().ToList();
        var pacotes = await dados.ListarAsync(dados.Ler<PacoteDoPaciente>().Where(p => pacientes.Contains(p.PacienteId) && p.CanceladoEm == null)
            .OrderBy(p => p.ValidoAte).ThenBy(p => p.VendidoEm), ct).ConfigureAwait(false);
        var idsDosPacotes = pacotes.Select(p => p.Id).ToList();
        var usadas = idsDosPacotes.Count == 0 ? new Dictionary<Guid, int>() : (await dados.ListarAsync(dados.Ler<ConsumoDePacote>()
            .Where(c => idsDosPacotes.Contains(c.PacoteId) && c.DevolvidoEm == null).Select(c => c.PacoteId), ct).ConfigureAwait(false))
            .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());

        // 3. Os já pagos avulso no balcão (D2, teste de uso de 01/12/2026): o pacote não os cobre sem a pessoa escolher.
        var pagosAvulso = (await dados.ListarAsync(dados.Ler<RecebimentoNoBalcao>().Where(r => ids.Contains(r.AgendamentoId) && r.EstornadoEm == null)
            .Select(r => r.AgendamentoId), ct).ConfigureAwait(false)).ToHashSet();

        var resultado = new Dictionary<Guid, CoberturaDoPacote>();
        foreach (var a in particulares)
        {
            // v114: "Não usar o pacote neste atendimento".
            if (a.SemPacote) continue;
            if (baixadas.FirstOrDefault(b => b.AgendamentoId == a.Id) is { } b)
            {
                resultado[a.Id] = new CoberturaDoPacote(b.Id, b.Nome, usadas.GetValueOrDefault(b.Id), b.Sessoes, true, b.ValidoAte, aviso, hoje);
                continue;
            }

            if (pagosAvulso.Contains(a.Id)) continue;

            var dia = a.Data > hoje ? a.Data : hoje;
            var p = pacotes.FirstOrDefault(p => p.PacienteId == a.PacienteId && p.Cobre(a.Tipo, a.CodigoDoProcedimento)
                && p.Situacao(dia, usadas.GetValueOrDefault(p.Id)) == SituacaoDoPacote.Ativo);
            if (p is not null) resultado[a.Id] = new CoberturaDoPacote(p.Id, p.Nome, usadas.GetValueOrDefault(p.Id), p.Sessoes, false, p.ValidoAte, aviso, hoje);
        }

        return resultado;
    }

    /// <summary>
    /// O saldo para marcar do pacote que cobre o tipo e o procedimento: o mesmo pacote que a regra acima escolhe (ativo, o que vence
    /// primeiro). Nulo quando nenhum pacote ativo cobre.
    /// </summary>
    /// <param name="todos">
    /// Fluxo "Vender pacote + marcar as sessões" (26/11/2026): soma o saldo de TODOS os pacotes ativos que cobrem (o que acabou de ser
    /// vendido e o antigo, se ainda tem sessão), até a validade mais longe; o nome é o do pacote mais novo.
    /// </param>
    public static async Task<SaldoParaMarcar?> ParaMarcarAsync(IDadosDoFinanceiro dados, Guid pacienteId, TipoDeAgendamento tipo, string? codigo, DateOnly hoje,
        CancellationToken ct, bool todos = false)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var pacotes = await dados.ListarAsync(dados.Ler<PacoteDoPaciente>().Where(p => p.PacienteId == pacienteId && p.CanceladoEm == null)
            .OrderBy(p => p.ValidoAte).ThenBy(p => p.VendidoEm), ct).ConfigureAwait(false);
        var ids = pacotes.Select(p => p.Id).ToList();
        if (ids.Count == 0) return null;
        var usadas = (await dados.ListarAsync(dados.Ler<ConsumoDePacote>().Where(c => ids.Contains(c.PacoteId) && c.DevolvidoEm == null).Select(c => c.PacoteId), ct)
            .ConfigureAwait(false)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var ativos = pacotes.Where(p => p.Cobre(tipo, codigo) && p.Situacao(hoje, usadas.GetValueOrDefault(p.Id)) == SituacaoDoPacote.Ativo).ToList();
        var p = ativos.FirstOrDefault();
        if (p is null) return null;
        if (todos && ativos.Count > 1)
        {
            var ate = ativos.Max(x => x.ValidoAte);
            var abertosDeTodos = await dados.ListarAsync(dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.ConvenioId == null && !a.SemPacote && a.Data >= hoje && a.Data <= ate
                    && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado
                        || a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento)
                    && !dados.Ler<ConsumoDePacote>().Any(c => c.AgendamentoId == a.Id && c.DevolvidoEm == null)
                && !dados.Ler<RecebimentoNoBalcao>().Any(r => r.AgendamentoId == a.Id && r.EstornadoEm == null))
                .Select(a => new { a.Tipo, a.CodigoDoProcedimento }), ct).ConfigureAwait(false);
            var novo = ativos.MaxBy(x => x.VendidoEm)!;
            return new SaldoParaMarcar(novo.Id, novo.Nome, ativos.Sum(x => x.Sessoes - usadas.GetValueOrDefault(x.Id)),
                abertosDeTodos.Count(a => novo.Cobre(a.Tipo, a.CodigoDoProcedimento)), ate);
        }

        // Os horários por acontecer que este pacote vai cobrir (a sessão sai no atendimento): de hoje em diante, abertos, sem sessão baixada.
        var abertos = await dados.ListarAsync(dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.ConvenioId == null && !a.SemPacote && a.Data >= hoje
                && a.Data <= p.ValidoAte
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado
                    || a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento)
                && !dados.Ler<ConsumoDePacote>().Any(c => c.AgendamentoId == a.Id && c.DevolvidoEm == null)
                && !dados.Ler<RecebimentoNoBalcao>().Any(r => r.AgendamentoId == a.Id && r.EstornadoEm == null))
            .Select(a => new { a.Tipo, a.CodigoDoProcedimento }), ct).ConfigureAwait(false);
        var marcadas = abertos.Count(a => p.Cobre(a.Tipo, a.CodigoDoProcedimento));
        return new SaldoParaMarcar(p.Id, p.Nome, p.Sessoes - usadas.GetValueOrDefault(p.Id), marcadas, p.ValidoAte);
    }

    /// <summary>A cobertura de um atendimento; nulo quando nenhum pacote cobre (convênio, sem pacote, esgotado ou vencido).</summary>
    public static async Task<CoberturaDoPacote?> DoAtendimentoAsync(IDadosDoFinanceiro dados, Agendamento a, DateOnly hoje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        return (await DosAtendimentosAsync(dados, [a], hoje, ct).ConfigureAwait(false)).GetValueOrDefault(a.Id);
    }
}
