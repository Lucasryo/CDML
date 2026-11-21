using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Equipe;

/// <summary>Conversa entre duas pessoas da equipe, ou grupo com nome.</summary>
public enum TipoDeConversa
{
    Privada = 1,
    Grupo = 2,
}

/// <summary>
/// Uma conversa do chat da equipe (dono, 21/11/2026: o chat no lugar dos Recados). Privada (duas pessoas) ou grupo (nome e
/// membros). Chat INTERNO da equipe: nada de paciente aqui (não há campo de paciente, e a tela diz isso). Nada se apaga.
/// </summary>
public sealed class Conversa
{
    public const int NomeMaximo = 80;

    private Conversa()
    {
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public TipoDeConversa Tipo { get; private set; }

    /// <summary>O nome do grupo; nulo na conversa privada (o título é o nome da outra pessoa).</summary>
    public string? Nome { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public Guid? CriadaPorId { get; private set; }

    public string CriadaPorNome { get; private set; }

    /// <summary>A hora da última mensagem (ou da criação): ordena a lista de conversas.</summary>
    public DateTimeOffset UltimaEm { get; private set; }

    public static Conversa Privada(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new Conversa { Id = Guid.NewGuid(), Tipo = TipoDeConversa.Privada, CriadaEm = agora, UltimaEm = agora, CriadaPorId = autor.Id, CriadaPorNome = autor.Nome };
    }

    public static Conversa Grupo(string? nome, int outrosMembros, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var n = nome?.Trim();
        if (string.IsNullOrEmpty(n)) throw new RegraVioladaException("Dê um nome ao grupo (por exemplo: Recepção da manhã).", "nome");
        if (n.Length > NomeMaximo) throw new RegraVioladaException($"O nome do grupo passa de {NomeMaximo} caracteres: encurte.", "nome");
        if (outrosMembros < 1) throw new RegraVioladaException("Escolha pelo menos uma pessoa para o grupo.", "membros");
        return new Conversa { Id = Guid.NewGuid(), Tipo = TipoDeConversa.Grupo, Nome = n, CriadaEm = agora, UltimaEm = agora, CriadaPorId = autor.Id, CriadaPorNome = autor.Nome };
    }

    public void Tocar(DateTimeOffset em)
    {
        if (em > UltimaEm) UltimaEm = em;
    }
}

/// <summary>Quem está na conversa e até quando leu (o "lido" e as não lidas saem daqui).</summary>
public sealed class MembroDaConversa
{
    private MembroDaConversa()
    {
        Nome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ConversaId { get; private set; }

    public Guid UsuarioId { get; private set; }

    /// <summary>O nome no momento em que entrou (o histórico não muda se a pessoa sair do sistema).</summary>
    public string Nome { get; private set; }

    public DateTimeOffset EntrouEm { get; private set; }

    /// <summary>Até quando leu; nulo: nunca abriu a conversa.</summary>
    public DateTimeOffset? LidaAte { get; private set; }

    public static MembroDaConversa Entrar(Guid conversaId, Guid usuarioId, string nome, DateTimeOffset agora) =>
        new() { Id = Guid.NewGuid(), ConversaId = conversaId, UsuarioId = usuarioId, Nome = nome.Trim(), EntrouEm = agora };

    public void LerAte(DateTimeOffset ate)
    {
        if (LidaAte is null || ate > LidaAte) LidaAte = ate;
    }
}

/// <summary>Uma mensagem do chat. Não se edita nem se apaga (o que foi dito fica, como nos recados).</summary>
public sealed class MensagemDoChat
{
    public const int TextoMaximo = 2000;

    private MensagemDoChat()
    {
        AutorNome = string.Empty;
        Texto = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ConversaId { get; private set; }

    public Guid? AutorId { get; private set; }

    public string AutorNome { get; private set; }

    public string Texto { get; private set; }

    public DateTimeOffset EnviadaEm { get; private set; }

    public static MensagemDoChat Enviar(Guid conversaId, string? texto, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t)) throw new RegraVioladaException("Escreva a mensagem.", "texto");
        if (t.Length > TextoMaximo) throw new RegraVioladaException($"A mensagem passa de {TextoMaximo} caracteres: divida em duas.", "texto");
        return new MensagemDoChat { Id = Guid.NewGuid(), ConversaId = conversaId, AutorId = autor.Id, AutorNome = autor.Nome, Texto = t, EnviadaEm = agora };
    }
}
