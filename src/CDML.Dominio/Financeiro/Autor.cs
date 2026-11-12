namespace CDML.Dominio.Financeiro;

/// <summary>Quem fez o ato: o usuário do login (nunca o nome da máquina). Id nulo em tarefa automática.</summary>
public sealed record Autor(Guid? Id, string Nome)
{
    public static Autor Sistema { get; } = new(null, "Sistema (automático)");
}

/// <summary>
/// O dia de um instante no horário de Brasília. O banco guarda instante em UTC (23h de Brasília já
/// é o dia seguinte em UTC): toda regra que tira um DIA de um instante passa por aqui.
/// </summary>
public static class DiaEmBrasilia
{
    /// <summary>Brasília não tem horário de verão desde 2019: deslocamento fixo de −3 horas.</summary>
    public static readonly TimeSpan Deslocamento = TimeSpan.FromHours(-3);

    public static DateOnly De(DateTimeOffset instante) => DateOnly.FromDateTime(instante.ToOffset(Deslocamento).DateTime);
}
