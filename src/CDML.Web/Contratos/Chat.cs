using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Contratos;

// O chat da equipe como a tela lê (dono, 21/11/2026: no lugar dos Recados). As regras são as do ServicoDoChat; aqui só tradução.

public interface IChatNaTela
{
    Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ConversaDoChat>> ConversasAsync(CancellationToken ct = default);

    Task<ConversaAberta?> AbrirAsync(Guid conversaId, CancellationToken ct = default);

    /// <summary>Ok: Id = a conversa privada com a pessoa (a de antes ou uma nova).</summary>
    Task<ResultadoDaAcao> ConversaComAsync(Guid usuarioId, CancellationToken ct = default);

    /// <summary>Ok: Id = o grupo novo. Campos: Nome, Membros.</summary>
    Task<ResultadoDaAcao> CriarGrupoAsync(string? nome, IReadOnlyList<Guid> membros, CancellationToken ct = default);

    /// <summary>Ok: Id = a mensagem. Campo: Texto. Avisa na hora quem está na conversa.</summary>
    Task<ResultadoDaAcao> EnviarAsync(Guid conversaId, string? texto, CancellationToken ct = default);

    Task<int> NaoLidasAsync(CancellationToken ct = default);
}
