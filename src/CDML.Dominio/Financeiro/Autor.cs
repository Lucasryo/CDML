namespace CDML.Dominio.Financeiro;

/// <summary>Quem fez o ato: o usuário do login (nunca o nome da máquina). Id nulo em tarefa automática.</summary>
public sealed record Autor(Guid? Id, string Nome)
{
    public static Autor Sistema { get; } = new(null, "Sistema (automático)");
}
