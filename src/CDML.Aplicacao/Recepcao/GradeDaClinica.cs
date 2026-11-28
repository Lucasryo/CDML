using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v91 (dono, a pedido da cliente): a grade de horários dos profissionais saiu de vez. A "grade" de TODO profissional é o horário
/// da clínica (Configuração › Horário da clínica): os livres, a procura do próximo horário, o "fora do horário" e a situação do dia
/// leem daqui, num lugar só. A tabela da grade fica no banco, sem uso para os horários (ela ainda guarda o usuário ligado, a sala e
/// o "por ordem de chegada"). A duração vem do tipo de atendimento; sem tipo, a duração padrão da clínica.
/// </summary>
public static class GradeDaClinica
{
    /// <summary>O horário da clínica e a duração padrão (o padrão de segunda a sábado, 07–19, 30 min, enquanto ela não configurou).</summary>
    public static async Task<PreferenciasDaRecepcao> HorarioAsync(IDadosDoFinanceiro dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return await dados.PrimeiroAsync(dados.Ler<PreferenciasDaRecepcao>().Where(p => p.Id == PreferenciasDaRecepcao.Unica), ct).ConfigureAwait(false)
            ?? PreferenciasDaRecepcao.Padrao();
    }

    /// <summary>A agenda de um profissional, pelo horário da clínica.</summary>
    public static async Task<AgendaDoProfissional> DoProfissionalAsync(IDadosDoFinanceiro dados, Guid profissionalId, CancellationToken ct = default) =>
        (await HorarioAsync(dados, ct).ConfigureAwait(false)).AgendaDaClinica(profissionalId);

    /// <summary>As agendas de vários profissionais, todas pelo horário da clínica (todo profissional pedido tem a sua).</summary>
    public static async Task<Dictionary<Guid, AgendaDoProfissional>> DosProfissionaisAsync(IDadosDoFinanceiro dados, IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var horario = await HorarioAsync(dados, ct).ConfigureAwait(false);
        return ids.Distinct().ToDictionary(id => id, horario.AgendaDaClinica);
    }
}
