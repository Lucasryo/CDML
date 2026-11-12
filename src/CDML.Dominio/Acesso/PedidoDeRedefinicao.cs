namespace CDML.Dominio.Acesso;

/// <summary>"Esqueci a senha" por e-mail: um endereço de uso único, que vence em 30 minutos. Só o hash do token fica no banco.</summary>
public sealed class PedidoDeRedefinicao
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(30);

    private PedidoDeRedefinicao() { }

    public PedidoDeRedefinicao(Guid usuarioId, string hashDoToken, DateTimeOffset agora)
    {
        Id = Guid.NewGuid();
        UsuarioId = usuarioId;
        HashDoToken = hashDoToken;
        CriadoEm = agora;
        VenceEm = agora + Validade;
    }

    public Guid Id { get; private set; }

    public Guid UsuarioId { get; private set; }

    public string HashDoToken { get; private set; } = string.Empty;

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset VenceEm { get; private set; }

    public DateTimeOffset? UsadoEm { get; private set; }

    public bool Vale(DateTimeOffset agora) => UsadoEm is null && VenceEm > agora;

    public void Usar(DateTimeOffset agora) => UsadoEm = agora;
}
