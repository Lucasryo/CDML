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
/// A regra, num lugar só (B55, rodada v13): o particular com pacote ATIVO que cobre o atendimento (mesmo tipo e procedimento,
/// com saldo e dentro da validade no dia do atendimento) não paga ao marcar nem na chegada; a sessão baixa no atendimento.
/// Sem saldo ou vencido, cobra normal. Usada pelo balcão (cobrança e a trava do Chamar/Iniciar), pela linha da recepção e pela
/// baixa da sessão. O pacote que vence primeiro é o que cobre.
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

        var resultado = new Dictionary<Guid, CoberturaDoPacote>();
        foreach (var a in particulares)
        {
            if (baixadas.FirstOrDefault(b => b.AgendamentoId == a.Id) is { } b)
            {
                resultado[a.Id] = new CoberturaDoPacote(b.Id, b.Nome, usadas.GetValueOrDefault(b.Id), b.Sessoes, true, b.ValidoAte, aviso, hoje);
                continue;
            }

            var dia = a.Data > hoje ? a.Data : hoje;
            var p = pacotes.FirstOrDefault(p => p.PacienteId == a.PacienteId && p.Cobre(a.Tipo, a.CodigoDoProcedimento)
                && p.Situacao(dia, usadas.GetValueOrDefault(p.Id)) == SituacaoDoPacote.Ativo);
            if (p is not null) resultado[a.Id] = new CoberturaDoPacote(p.Id, p.Nome, usadas.GetValueOrDefault(p.Id), p.Sessoes, false, p.ValidoAte, aviso, hoje);
        }

        return resultado;
    }

    /// <summary>A cobertura de um atendimento; nulo quando nenhum pacote cobre (convênio, sem pacote, esgotado ou vencido).</summary>
    public static async Task<CoberturaDoPacote?> DoAtendimentoAsync(IDadosDoFinanceiro dados, Agendamento a, DateOnly hoje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        return (await DosAtendimentosAsync(dados, [a], hoje, ct).ConfigureAwait(false)).GetValueOrDefault(a.Id);
    }
}
