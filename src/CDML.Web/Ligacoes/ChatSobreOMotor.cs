using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Moldura;

namespace CDML.Web.Ligacoes;

/// <summary>O chat da equipe sobre o serviço: tradução e, depois de gravar, o aviso em tempo real aos membros.</summary>
public sealed class ChatSobreOMotor(IServicoDoChat servico, CanalDoChat canal) : IChatNaTela
{
    public Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default) => servico.PessoasAsync(ct);

    public Task<IReadOnlyList<ConversaDoChat>> ConversasAsync(CancellationToken ct = default) => servico.ConversasAsync(ct);

    public Task<ConversaAberta?> AbrirAsync(Guid conversaId, CancellationToken ct = default) => servico.AbrirAsync(conversaId, ct);

    public async Task<ResultadoDaAcao> ConversaComAsync(Guid usuarioId, CancellationToken ct = default)
    {
        var r = await servico.ConversaComAsync(usuarioId, ct);
        var t = Traducao.Acao(r, "Conversa aberta.");
        return t.Ok ? ResultadoDaAcao.Feito(t.Mensagem, r.Valor) : t;
    }

    public async Task<ResultadoDaAcao> CriarGrupoAsync(string? nome, IReadOnlyList<Guid> membros, CancellationToken ct = default)
    {
        var r = await servico.CriarGrupoAsync(nome, membros, ct);
        var t = Traducao.Acao(r, "Grupo criado.");
        if (!t.Ok || r.Valor is not { } e) return t;
        canal.Publicar(e.ConversaId, e.Membros);
        return ResultadoDaAcao.Feito(t.Mensagem, e.ConversaId);
    }

    public async Task<ResultadoDaAcao> EnviarAsync(Guid conversaId, string? texto, CancellationToken ct = default)
    {
        var r = await servico.EnviarAsync(conversaId, texto, ct);
        var t = Traducao.Acao(r, "Enviada.");
        if (!t.Ok || r.Valor is not { } e) return t;
        canal.Publicar(e.ConversaId, e.Membros);
        return ResultadoDaAcao.Feito(t.Mensagem, e.MensagemId);
    }

    public Task<int> NaoLidasAsync(CancellationToken ct = default) => servico.NaoLidasAsync(ct);
}
