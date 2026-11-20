using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>O pacote que cobre um atendimento: o nome e quantas sessões ainda restam (sem contar a deste atendimento).</summary>
public sealed record CoberturaDoPacote(Guid PacoteId, string Nome, int Usadas, int Sessoes, bool SessaoJaBaixada)
{
    public int Restantes => Math.Max(0, Sessoes - Usadas);

    /// <summary>"Pacote Fisioterapia · 4 sessões restantes": o que a recepção vê no lugar do valor.</summary>
    public string Frase => $"Pacote {Nome} · {Plural.Contagem(Restantes, "sessão restante", "sessões restantes")}";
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
            select new { c.AgendamentoId, p.Id, p.Nome, p.Sessoes }, ct).ConfigureAwait(false);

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
                resultado[a.Id] = new CoberturaDoPacote(b.Id, b.Nome, usadas.GetValueOrDefault(b.Id), b.Sessoes, true);
                continue;
            }

            var dia = a.Data > hoje ? a.Data : hoje;
            var p = pacotes.FirstOrDefault(p => p.PacienteId == a.PacienteId && p.Cobre(a.Tipo, a.CodigoDoProcedimento)
                && p.Situacao(dia, usadas.GetValueOrDefault(p.Id)) == SituacaoDoPacote.Ativo);
            if (p is not null) resultado[a.Id] = new CoberturaDoPacote(p.Id, p.Nome, usadas.GetValueOrDefault(p.Id), p.Sessoes, false);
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
