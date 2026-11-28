namespace CDML.Web.Design;

/// <summary>
/// A situação de um dia no calendário do <see cref="CampoData"/> (v89, dono 28/11/2026: "os dias que o médico não atende,
/// riscados"). Quem sabe é a tela, pelo serviço da agenda; o componente só desenha. Livre: normal. Cheio: marcado e escolhível
/// (só encaixe; quem decide é a tela). Sem atendimento, feriado e bloqueado: riscados e não escolhíveis.
/// </summary>
public enum SituacaoDoDia
{
    Livre,
    Cheio,
    SemAtendimento,
    Feriado,
    Bloqueado,
}

/// <summary>Os textos e as marcas de cada situação, num lugar só (o dia, a legenda e o erro do campo dizem a mesma coisa).</summary>
public static class SituacoesDoDia
{
    /// <summary>Riscado e não escolhível (nem clicando, nem digitando).</summary>
    public static bool Fechado(SituacaoDoDia? s) => s is SituacaoDoDia.SemAtendimento or SituacaoDoDia.Feriado or SituacaoDoDia.Bloqueado;

    /// <summary>O valor de data-situacao (cheio, sem-atendimento, feriado, bloqueado); nulo no livre.</summary>
    public static string? Chave(SituacaoDoDia? s) => s switch
    {
        SituacaoDoDia.Cheio => "cheio",
        SituacaoDoDia.SemAtendimento => "sem-atendimento",
        SituacaoDoDia.Feriado => "feriado",
        SituacaoDoDia.Bloqueado => "bloqueado",
        _ => null,
    };

    /// <summary>O nome curto na legenda e no leitor de tela.</summary>
    public static string Nome(SituacaoDoDia s) => s switch
    {
        SituacaoDoDia.Cheio => "cheio, só encaixe",
        SituacaoDoDia.SemAtendimento => "sem atendimento",
        SituacaoDoDia.Feriado => "feriado",
        SituacaoDoDia.Bloqueado => "bloqueado",
        _ => "livre",
    };

    /// <summary>O erro do campo quando a data digitada cai num dia fechado (diz o que fazer).</summary>
    public static string Erro(SituacaoDoDia s) => s switch
    {
        SituacaoDoDia.Feriado => "Feriado. Escolha outro dia.",
        SituacaoDoDia.Bloqueado => "Dia bloqueado. Escolha outro dia.",
        _ => "Sem atendimento neste dia. Escolha outro dia.",
    };
}
