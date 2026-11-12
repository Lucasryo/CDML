namespace CDML.Aplicacao.Portas;

/// <summary>Um feriado: nacional (calculado), ou cadastrado pela clínica para o município.</summary>
public sealed record Feriado(DateOnly Data, string Nome, bool Nacional);

/// <summary>
/// Dias úteis para vencimento e previsão. Feriados nacionais são calculados (inclusive os móveis,
/// pela Páscoa) e não dependem de internet; feriados municipais e estaduais são cadastro da clínica.
/// </summary>
public interface ICalendarioDeDiasUteis
{
    bool EhDiaUtil(DateOnly data);

    /// <summary>A própria data, se útil; senão o próximo dia útil.</summary>
    DateOnly ProximoDiaUtil(DateOnly data);

    DateOnly SomarDiasUteis(DateOnly data, int dias);

    IReadOnlyList<Feriado> FeriadosDoAno(int ano);
}
