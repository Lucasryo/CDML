using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Recepcao.Faltas;

/// <summary>Uma falta do paciente, como a recepção vê: dia, hora e com quem era.</summary>
public sealed record FaltaNaTela(DateOnly Data, TimeOnly Hora, string Profissional);

/// <summary>
/// O histórico de faltas de um paciente (recepção v8). <see cref="Faltoso"/> sai da regra da clínica (N faltas em M meses) e
/// pede "confirme antes"; <see cref="Ultimas"/> traz as faltas mais recentes, da mais nova para a mais antiga.
/// </summary>
public sealed record FaltasDoPaciente(Guid PacienteId, int Total, int NaJanela, bool Faltoso, IReadOnlyList<FaltaNaTela> Ultimas, int Minimo, int Meses)
{
    public static FaltasDoPaciente Nenhuma(Guid pacienteId, int minimo, int meses) => new(pacienteId, 0, 0, false, [], minimo, meses);
}

/// <summary>A regra do faltoso como a tela mostra e altera.</summary>
public sealed record RegraDoFaltosoNaTela(int Minimo, int Meses, DateTimeOffset? AlteradaEm, string? AlteradaPor);

/// <summary>As faltas do paciente e a regra do faltoso. Leitura: Recepcao.Ver; alterar a regra: Recepcao.ConfigurarAgenda.</summary>
public interface IServicoDasFaltas
{
    Task<FaltasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Para a fila do dia: uma leitura para vários pacientes.</summary>
    Task<IReadOnlyDictionary<Guid, FaltasDoPaciente>> DosPacientesAsync(IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default);

    Task<RegraDoFaltosoNaTela> RegraAsync(CancellationToken ct = default);

    Task<Resultado> DefinirRegraAsync(int minimo, int meses, CancellationToken ct = default);
}
