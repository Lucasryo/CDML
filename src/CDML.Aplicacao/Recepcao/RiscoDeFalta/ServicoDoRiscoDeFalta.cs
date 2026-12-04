using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recepcao.RiscoDeFalta;

/// <summary>Um horário em aberto do dia com a faixa do risco de falta e o porquê (vazio quando não há sinal).</summary>
public sealed record RiscoDoHorario(Guid AgendamentoId, Guid PacienteId, string Paciente, TimeOnly Inicio, string Profissional,
    SituacaoDoAgendamento Situacao, FaixaDoRiscoDeFalta Faixa, string PorQue, int Pontos);

/// <summary>Os horários em aberto de um dia, TODOS, na ordem do contato (risco alto primeiro). Recurso desligado: lista vazia.</summary>
public sealed record RiscosDeFaltaDoDia(DateOnly Data, bool Ligado, IReadOnlyList<RiscoDoHorario> Itens);

public interface IServicoDoRiscoDeFalta
{
    /// <summary>Os horários em aberto (agendados ou confirmados) do dia; sem data, amanhã. Mesma permissão da Rodada do dia.</summary>
    Task<RiscosDeFaltaDoDia> DoDiaAsync(DateOnly? data = null, CancellationToken ct = default);
}

/// <summary>
/// v111, "Confirmar primeiro": só LEITURA. Junta o histórico de cada paciente do dia numa consulta só e aplica a
/// <see cref="RegraDoRiscoDeFalta"/>. LGPD, art. 20: a lista devolve todos os horários em aberto, só reordenados; nada aqui
/// esconde, nega, cancela nem muda horário, e nada é gravado.
/// </summary>
public sealed class ServicoDoRiscoDeFalta(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IServicoDeRecursos? recursos = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoRiscoDeFalta
{
    /// <summary>Quanto do passado conta: falta ou vinda mais velha que isso não entra no risco.</summary>
    public const int MesesDoHistorico = 24;

    public async Task<RiscosDeFaltaDoDia> DoDiaAsync(DateOnly? data = null, CancellationToken ct = default)
    {
        ExigirLeitura(CDML.Aplicacao.Crm.PermissoesDoCrm.Ver);
        var dia = data ?? Hoje.AddDays(1);
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDoRiscoDeFalta.ConfirmarPrimeiro, ct).ConfigureAwait(false))
        {
            return new RiscosDeFaltaDoDia(dia, false, []);
        }

        var linhas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.Data == dia && !a.SemHorario
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { a.Id, a.PacienteId, a.Inicio, a.Situacao, a.CriadoEm, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, Profissional = p.Nome }, ct)
            .ConfigureAwait(false);
        if (linhas.Count == 0) return new RiscosDeFaltaDoDia(dia, true, []);

        // O histórico de todos os pacientes do dia, de uma vez (nada de uma consulta por paciente), só dos últimos 24 meses.
        var pacientes = linhas.Select(l => l.PacienteId).Distinct().ToList();
        var desde = dia.AddMonths(-MesesDoHistorico);
        var passado = await Dados.ListarAsync(
            Dados.Ler<Agendamento>().Where(a => pacientes.Contains(a.PacienteId) && a.Data < dia && a.Data >= desde
                    && (a.Situacao == SituacaoDoAgendamento.Faltou || a.Situacao == SituacaoDoAgendamento.Atendido
                        || a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento))
                .Select(a => new { a.PacienteId, a.Data, a.Inicio, a.Situacao }), ct).ConfigureAwait(false);
        var historico = passado.GroupBy(h => h.PacienteId).ToDictionary(g => g.Key,
            g => g.OrderByDescending(h => h.Data).ThenByDescending(h => h.Inicio).Select(h => h.Situacao).ToList());

        var fuso = Agora.Offset;
        var itens = linhas.Select(l =>
        {
            var vezes = historico.GetValueOrDefault(l.PacienteId) ?? [];
            var faltou = vezes.Count(s => s == SituacaoDoAgendamento.Faltou);
            var marcouEm = DateOnly.FromDateTime(l.CriadoEm.ToOffset(fuso).DateTime);
            var risco = RegraDoRiscoDeFalta.Avaliar(new SinaisDoRiscoDeFalta(vezes.Count - faltou, faltou, vezes, vezes.Count == 0,
                Math.Max(0, dia.DayNumber - marcouEm.DayNumber), l.Situacao == SituacaoDoAgendamento.Confirmado));
            return new RiscoDoHorario(l.Id, l.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Inicio, l.Profissional, l.Situacao,
                risco.Faixa, risco.PorQue, risco.Pontos);
        })
            .OrderByDescending(i => i.Faixa).ThenByDescending(i => i.Pontos).ThenBy(i => i.Inicio).ThenBy(i => i.Paciente, StringComparer.Create(PtBr, true))
            .ToList();
        return new RiscosDeFaltaDoDia(dia, true, itens);
    }
}
