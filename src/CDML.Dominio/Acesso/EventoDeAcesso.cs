namespace CDML.Dominio.Acesso;

/// <summary>
/// Uma linha da trilha de acesso: entradas, recusas, bloqueios e toda alteração de usuário ou
/// permissão. Só se acrescenta (no PostgreSQL, um gatilho recusa alterar e apagar). Grava no
/// mesmo salvamento do ato: não existe ato sem a linha.
/// </summary>
public sealed class EventoDeAcesso
{
    private EventoDeAcesso() { }

    public EventoDeAcesso(DateTimeOffset quando, TipoDeEventoDeAcesso tipo, Guid? usuarioId, string email, Guid? autorId, string detalhe, string? origem)
    {
        Quando = quando;
        Tipo = tipo;
        UsuarioId = usuarioId;
        Email = email.Length > 200 ? email[..200] : email;
        AutorId = autorId;
        Detalhe = detalhe;
        Origem = origem;
    }

    public long Id { get; private set; }

    public DateTimeOffset Quando { get; private set; }

    public TipoDeEventoDeAcesso Tipo { get; private set; }

    /// <summary>De quem é a conta (nulo quando o e-mail digitado não existe).</summary>
    public Guid? UsuarioId { get; private set; }

    /// <summary>O e-mail como chegou (para ver tentativas em conta inexistente).</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Quem fez: a própria pessoa na entrada; o gestor numa alteração de acesso; nulo no comando de implantação.</summary>
    public Guid? AutorId { get; private set; }

    public string Detalhe { get; private set; } = string.Empty;

    /// <summary>Endereço de rede de quem pediu, quando há (dado pessoal: finalidade é segurança da conta).</summary>
    public string? Origem { get; private set; }
}

public enum TipoDeEventoDeAcesso
{
    SenhaRecusada = 1,
    ContaBloqueada = 2,
    EntradaDeContaBloqueada = 3,
    CodigoRecusado = 4,
    Entrou = 5,
    EntrouComCodigoDeRecuperacao = 6,
    EntrouEmComputadorConfiavel = 7,
    Saiu = 8,
    SaiuDeTodasAsSessoes = 9,
    SenhaTrocada = 10,
    SegundoFatorCadastrado = 11,
    SegundoFatorZerado = 12,
    UsuarioCriado = 13,
    AcessosAlterados = 14,
    UsuarioDesativado = 15,
    UsuarioReativado = 16,
    Desbloqueado = 17,
    CodigoDeRecuperacaoEmitido = 18,
    RedefinicaoPedida = 19,
    SenhaRedefinida = 20,
    SenhaProvisoriaDefinida = 21,
    PrimeiroGestorCriado = 22,
    PerfilAlterado = 23,
    PermissoesNovasIncorporadas = 24,
    EntradaDeContaInativa = 25
}
