namespace CDML.Dominio.Recursos;

/// <summary>
/// v111 ("O que há de novo"): a pessoa já viu as novidades de uma versão. Uma linha por pessoa e versão (o índice único segura o
/// duplo clique e duas abas); nunca muda nem se apaga. Não guarda o que foi lido, só que o aviso já foi mostrado.
/// </summary>
public sealed class NovidadeVista
{
    public const int VersaoMaxima = 20;

    private NovidadeVista()
    {
        Versao = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid UsuarioId { get; private set; }

    /// <summary>A rodada do catálogo de recursos ("v111").</summary>
    public string Versao { get; private set; }

    public DateTimeOffset VistoEm { get; private set; }

    public static NovidadeVista Marcar(Guid usuarioId, string versao, DateTimeOffset agora)
    {
        if (usuarioId == Guid.Empty) throw new ArgumentException("A novidade vista é de uma pessoa.", nameof(usuarioId));
        if (!VersaoValida(versao)) throw new ArgumentException("Versão inválida.", nameof(versao));
        return new NovidadeVista { Id = Guid.NewGuid(), UsuarioId = usuarioId, Versao = versao.Trim(), VistoEm = agora };
    }

    public static bool VersaoValida(string? versao) => !string.IsNullOrWhiteSpace(versao) && versao.Trim().Length <= VersaoMaxima;
}
