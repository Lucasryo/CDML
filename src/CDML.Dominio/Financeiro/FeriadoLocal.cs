namespace CDML.Dominio.Financeiro;

public enum AbrangenciaDoFeriado
{
    Municipal = 1,
    Estadual = 2
}

/// <summary>
/// Feriado municipal ou estadual cadastrado pela clínica (os nacionais são calculados pelo
/// calendário). Entra no cálculo de dia útil: vencimento nesse dia vai para o próximo dia útil.
/// Remover é permitido (cadastro errado); fica na trilha.
/// </summary>
public sealed class FeriadoLocal
{
    private FeriadoLocal()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public DateOnly Data { get; private set; }

    public string Nome { get; private set; }

    public AbrangenciaDoFeriado Abrangencia { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public static FeriadoLocal Criar(DateOnly data, string nome, AbrangenciaDoFeriado abrangencia, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraVioladaException("Dê um nome ao feriado (por exemplo, \"Aniversário da cidade\").", "nome");
        }

        if (nome.Trim().Length > 120)
        {
            throw new RegraVioladaException("O nome do feriado passa de 120 caracteres: abrevie.", "nome");
        }

        if (data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            throw new RegraVioladaException($"{data:dd/MM/yyyy} já cai num fim de semana: não precisa cadastrar.", "data");
        }

        return new FeriadoLocal { Id = Guid.NewGuid(), Data = data, Nome = nome.Trim(), Abrangencia = abrangencia, CriadoEm = agora, CriadoPorNome = autor.Nome };
    }
}
