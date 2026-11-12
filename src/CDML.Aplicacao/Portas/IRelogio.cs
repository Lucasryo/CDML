namespace CDML.Aplicacao.Portas;

/// <summary>A hora da clínica. Nenhuma regra lê DateTime.Now direto: assim o teste controla o tempo.</summary>
public interface IRelogio
{
    DateTimeOffset Agora { get; }

    DateOnly Hoje { get; }
}
