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

/// <summary>Um erro junto de um campo: o nome do campo (camelCase, como o comando) e a frase que a pessoa lê.</summary>
public sealed record ErroDeCampo(string Campo, string Frase);

/// <summary>
/// Várias regras de campo recusaram o mesmo formulário. A tela mostra todas de uma vez, cada uma junto do seu campo, em vez
/// de uma por clique. A primeira vira <see cref="Exception.Message"/> e <see cref="RegraVioladaException.Campo"/>, para quem só lê uma.
/// </summary>
public sealed class RegrasVioladasException : RegraVioladaException
{
    public RegrasVioladasException()
    {
    }

    public RegrasVioladasException(string message)
        : base(message)
    {
    }

    public RegrasVioladasException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public RegrasVioladasException(IReadOnlyList<ErroDeCampo> erros)
        : base(Primeiro(erros).Frase, Primeiro(erros).Campo)
    {
        Erros = erros;
    }

    public IReadOnlyList<ErroDeCampo> Erros { get; } = [];

    private static ErroDeCampo Primeiro(IReadOnlyList<ErroDeCampo> erros)
    {
        ArgumentNullException.ThrowIfNull(erros);
        return erros.Count > 0 ? erros[0] : throw new ArgumentException("Informe ao menos um erro.", nameof(erros));
    }
}
