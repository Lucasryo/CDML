namespace CDML.Dominio.Financeiro;

/// <summary>
/// Uma regra de negócio recusou a operação. A mensagem é a frase que a pessoa lê na tela, em
/// português de clínica, dizendo o que fazer; <see cref="Campo"/> indica junto de qual campo mostrar.
/// </summary>
public class RegraVioladaException : Exception
{
    public RegraVioladaException()
    {
    }

    public RegraVioladaException(string message)
        : base(message)
    {
    }

    public RegraVioladaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public RegraVioladaException(string message, string? campo)
        : base(message)
    {
        Campo = campo;
    }

    public string? Campo { get; }
}

/// <summary>A data cai num mês fechado. Separada para a tela poder oferecer "lançar como ajuste".</summary>
public sealed class PeriodoFechadoException : RegraVioladaException
{
    public PeriodoFechadoException()
    {
    }

    public PeriodoFechadoException(string message)
        : base(message)
    {
    }

    public PeriodoFechadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public PeriodoFechadoException(string message, string? campo)
        : base(message, campo)
    {
    }
}
