using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recepcao.Apoio;

/// <summary>O dia e o turno em que o paciente mais comparece, para a linha de apoio do Agendar. Só leitura.</summary>
public interface IServicoDoMelhorHorario
{
    /// <summary>
    /// Nulo quando não há o que dizer (histórico curto), para quem não vê a recepção ou com o recurso desligado. A regra é
    /// <see cref="RegraDoMelhorHorario"/>, sobre os horários passados do próprio paciente.
    /// </summary>
    Task<PreferenciaDeHorario?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);
}

/// <inheritdoc cref="IServicoDoMelhorHorario"/>
public sealed class ServicoDoMelhorHorario(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDoMelhorHorario
{
    /// <summary>O histórico que conta: os últimos dois anos, até este tanto de horários.</summary>
    public const int AnosParaTras = 2;

    public const int MaximoDeHorarios = 300;

    public async Task<PreferenciaDeHorario?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver)) return null;
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaRecepcaoAgora.MelhorHorario, ct).ConfigureAwait(false)) return null;
        var hoje = Hoje;
        var desde = hoje.AddYears(-AnosParaTras);
        var passados = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => a.PacienteId == pacienteId && a.Data < hoje && a.Data >= desde
                && (a.Situacao == SituacaoDoAgendamento.Atendido || a.Situacao == SituacaoDoAgendamento.Faltou))
            .OrderByDescending(a => a.Data).Select(a => new { a.Data, a.Inicio, a.Situacao }).Take(MaximoDeHorarios), ct).ConfigureAwait(false);
        return RegraDoMelhorHorario.Calcular(passados.Select(a => new HorarioPassado(a.Data, a.Inicio, a.Situacao == SituacaoDoAgendamento.Atendido)));
    }
}
