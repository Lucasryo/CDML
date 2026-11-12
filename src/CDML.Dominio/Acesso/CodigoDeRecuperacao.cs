namespace CDML.Dominio.Acesso;

/// <summary>
/// Código de uso único para entrar sem o aplicativo autenticador. Dez nascem no cadastro do
/// segundo fator; o gestor pode emitir um avulso (vence em 24 h). Só o hash fica no banco.
/// </summary>
public sealed class CodigoDeRecuperacao
{
    private CodigoDeRecuperacao() { }

    public CodigoDeRecuperacao(Guid usuarioId, string hash, DateTimeOffset criadoEm, DateTimeOffset? venceEm, bool emitidoPeloGestor)
    {
        Id = Guid.NewGuid();
        UsuarioId = usuarioId;
        Hash = hash;
        CriadoEm = criadoEm;
        VenceEm = venceEm;
        EmitidoPeloGestor = emitidoPeloGestor;
    }

    public Guid Id { get; private set; }

    public Guid UsuarioId { get; private set; }

    public string Hash { get; private set; } = string.Empty;

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? VenceEm { get; private set; }

    public DateTimeOffset? UsadoEm { get; private set; }

    public bool EmitidoPeloGestor { get; private set; }

    public bool Vale(DateTimeOffset agora) => UsadoEm is null && (VenceEm is null || VenceEm > agora);

    public void Usar(DateTimeOffset agora) => UsadoEm = agora;

    /// <summary>Um código que não vale mais (o segundo fator foi recadastrado).</summary>
    public void Invalidar(DateTimeOffset agora) => UsadoEm ??= agora;
}
